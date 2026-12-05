using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Foundation.Metadata;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;

namespace JourCensored.Video;

/// <summary>
/// Oyunu yakalar, kareleri ekran kartında <c>delay_ms + video_offset_ms</c> bekletir ve
/// "Yayın Görüntüsü" penceresine çizer. TikTok LIVE Studio bu pencereyi
/// "Pencere yakalama" ile alır. Kareler işlemciye hiç kopyalanmaz.
/// </summary>
public sealed class DelayedVideo : IDisposable
{
    public const string WindowTitle = "Yayın Görüntüsü";

    /// <summary>
    /// Görüntü ölçekleme shader'ı (CI'da --shader-selftest ile derlenip denetlenir). YALNIZ ASCII:
    /// derleyiciye uzunluk karakter sayısıyla gidiyor; Türkçe harf (2 bayt) kaynağın sonunu keser.
    /// </summary>
    internal const string ShaderSource = @"
Texture2D tex : register(t0);
SamplerState smp : register(s0);
struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
VSOut VS(uint id : SV_VertexID) {
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2);
    o.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    o.uv = uv;
    return o;
}
float4 PS(VSOut i) : SV_Target { return float4(tex.Sample(smp, i.uv).rgb, 1); }";

    private readonly AppConfig _cfg;
    private readonly Action<string> _log;
    private readonly object _gpu = new(); // anlık bağlam (immediate context) iki iş parçacığından kullanılır

    private ID3D11Device? _device;
    private ID3D11DeviceContext? _ctx;
    private ID3D11VertexShader? _vs;
    private ID3D11PixelShader? _ps;
    private ID3D11SamplerState? _sampler;
    private ID3D11Texture2D[] _slots = Array.Empty<ID3D11Texture2D>();
    private ID3D11RenderTargetView[] _slotRtvs = Array.Empty<ID3D11RenderTargetView>();
    private ID3D11Texture2D? _staging;
    private ID3D11ShaderResourceView? _stagingSrv;
    private int _stagingW, _stagingH;

    private GraphicsCaptureItem? _item;
    private string _currentTarget = "";
    // Donma bekçisi: kaynak açıkken 2 sn kare gelmezse yakalama yeniden kurulur.
    private readonly object _captureLock = new();
    private long _lastFrameTicks;
    private StallBackoff _backoff = new(); // yalnız çizim iş parçacığı; kaynak değişince yenilenir
    private volatile bool _newSource;
    private IntPtr _srcHwnd; // pencere kaynağıysa penceresi, ekransa 0
    private IntPtr _gameHwnd; // tam ekran yedeği: oyunun ekranı yakalanıyorken oyun penceresi, yoksa 0
    private string? _srcDevice; // ekran kaynağıysa monitör adı (\\.\DISPLAY1)
    private long _lastModeCheck;
    private int _restarting;
    private int _restarts;
    private long _lastStallLog;
    private IntPtr _frameWaitable;
    private const int PoolBuffers = 3; // 2 tampon oyun hızlıyken kare kaçırabiliyor
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private Windows.Graphics.SizeInt32 _poolSize;

    private VideoWindow? _window;
    private IDXGISwapChain1? _swap;
    private Thread? _renderThread;
    private volatile bool _running;
    private FrameSchedule? _schedule;
    private int _width, _height;
    private long _sourceClosedAt = -1;
    private int _framesThisSecond;
    private long _fpsWindowStart;
    private Windows.Graphics.DirectX.Direct3D11.IDirect3DDevice? _winrtDevice;
    private readonly Func<double>? _audioDelayMs;

    /// <summary>Görüntü kalıcı olarak durduğunda (ör. ekran kartı sürücüsü sıfırlandı).</summary>
    public event Action<string>? Failed;

    public bool Running => _running;
    /// <summary>Son bir saniyede halkaya alınan kare sayısı.</summary>
    public double CapturedFps { get; private set; }

    /// <summary>Yayın Görüntüsü penceresine saniyede çizilen kare (Live Studio'nun alabileceği en fazla).</summary>
    public double RenderFps { get; private set; }

    /// <summary>Yayın Görüntüsü penceresi örtülü (Windows çizmiyor); vsync yerine zamanlayıcıyla çizilir.</summary>
    public bool Occluded { get; private set; }

    /// <summary>
    /// Yakalanan oyun penceresi odakta değil (ör. öbür monitördeki Live Studio'ya tıklandı). Çoğu oyun
    /// odak kaybedince kendi fps'ini 20–30'a sınırlar; yayına giden fps de düşer.
    /// </summary>
    public bool SourceUnfocused
    {
        get
        {
            var src = _gameHwnd != IntPtr.Zero ? _gameHwnd : _srcHwnd;
            return src != IntPtr.Zero && GetForegroundWindow() != src;
        }
    }

    /// <summary>Yayın Görüntüsü penceresinin bulunduğu monitörün yenileme hızı (Windows ayarından; yoksa kare istatistiğinden; bilinmiyorsa 0).</summary>
    public double MonitorHz => _displayHz > 0 ? _displayHz : _vsync.MonitorHz;

    /// <summary>
    /// FreeSync/G-Sync (değişken yenileme): ölçülen yenileme ayardaki Hz'den %10'dan fazla sapıyor.
    /// O zaman yenileme sayımı güvenilmez; "kaçan kare" sayısı yanlış alarm olur.
    /// </summary>
    public bool VariableRefresh => _displayHz > 0 && _vsync.MonitorHz > 0 && Math.Abs(_vsync.MonitorHz - _displayHz) > _displayHz * 0.1;
    private volatile int _displayHz;
    private IntPtr _hwnd;
    private long _vram; // ekran kartı belleği (bayt; bilinmiyorsa 0)

    /// <summary>Saniyede kaçan yenileme: monitör yeni kare bekledi ama çizim yetişmedi (ekran kartı meşgul).</summary>
    public double MissedPerSecond => VariableRefresh ? 0 : _vsync.MissedPerSecond;

    private readonly VsyncCounter _vsync = new();

    /// <summary>Görüntüyü işleyen ekran kartının adı.</summary>
    public string AdapterName { get; private set; } = "";

    /// <param name="audioDelayMs">
    /// Sesin o anki gerçek gecikmesi. Ses tamponu saat kaymasını düzeltirken gecikme
    /// <c>delay_ms</c> ile <c>delay_ms + drift_tolerance_ms</c> arasında oynar; görüntü bunu izler.
    /// </param>
    public DelayedVideo(AppConfig cfg, Action<string> log, Func<double>? audioDelayMs = null)
    {
        _cfg = cfg;
        _log = log;
        _audioDelayMs = audioDelayMs;
    }

    /// <summary>Arayüz iş parçacığından çağrılmalı (pencere oluşturur).</summary>
    public void Start()
    {
        if (!GraphicsCaptureSession.IsSupported())
            throw new InvalidOperationException("Bu Windows sürümü ekran yakalamayı desteklemiyor (Windows 10 2004 veya üstü gerekli).");
        Source? src = null;
        try
        {
            src = Prepare(_cfg.CaptureTarget);
            (_device, _ctx) = D3D.CreateDevice();
            // Yakalama ve çizim iki ayrı iş parçacığında; Present de bağlamı kullanır.
            using (var mt = _device.QueryInterface<ID3D11Multithread>()) mt.SetMultithreadProtected(true);
            long vram = _vram = DescribeAdapterAndRaisePriority();
            CreatePipeline();

            (_width, _height) = TargetSize(_cfg.VideoResolution, src.Width, src.Height);
            int maxDelay = _cfg.DelayMs + _cfg.DriftToleranceMs; // ses gecikmesi bu kadar uzayabilir
            int capacity = FrameSchedule.Capacity(_cfg.Fps, maxDelay);
            _schedule = new FrameSchedule(capacity, _cfg.Fps, Stopwatch.Frequency);
            CreateSlots(capacity);
            double mb = FrameSchedule.VramBytes(_width, _height, _cfg.Fps, maxDelay) / 1048576.0;
            _log($"Görüntü: {src.Name} → {_width}x{_height}, {_cfg.Fps} fps, {capacity} kare (~{mb:0} MB ekran kartı belleği)");
            if (VideoBudget.CheckVram(FrameSchedule.VramBytes(_width, _height, _cfg.Fps, maxDelay), vram) is string warn)
                _log("UYARI: " + warn);

            _window = new VideoWindow(_width, _height, _cfg.VideoWindowX, _cfg.VideoWindowY, _log);
            _window.Show();
            if (_cfg.VideoWindowHidden) _window.SetHidden(true);
            _hwnd = _window.Handle; // çizim iş parçacığı Handle özelliğine dokunmasın
            CreateSwapChain(_hwnd);

            _running = true;
            _winrtDevice = D3D.ToWinRT(_device!);
            StartCapture(src);
            _currentTarget = _cfg.CaptureTarget;
            _renderThread = new Thread(RenderLoop) { IsBackground = true, Name = "video-render", Priority = ThreadPriority.AboveNormal };
            _renderThread.Start();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// <summary>
    /// Kullanılan ekran kartını kayda yazar ve görüntü cihazına en yüksek GPU önceliğini ister
    /// (oyun ve Whisper kartı doyurunca görüntü bekleyip donmasın). Kartın belleğini (bayt) döndürür.
    /// </summary>
    private long DescribeAdapterAndRaisePriority()
    {
        try
        {
            using var dxgi = _device!.QueryInterface<IDXGIDevice>();
            try { dxgi.GPUThreadPriority = 7; } catch { /* yönetici izni gerektirebilir; önemli değil */ }
            using var adapter0 = dxgi.GetAdapter();
            using var adapter = adapter0.QueryInterface<IDXGIAdapter1>();
            // Kütüphanenin Description/Description1 dönüşümü bu kullanıcıda "overflow" hatası verdi
            // (kart adı ve belleği okunamayınca bellek uyarısı da çıkmıyordu): doğrudan Windows'tan oku.
            var (name, vendorId, vram) = ReadAdapterDesc(adapter.NativePointer);
            string vendor = vendorId switch { 0x10DE => "NVIDIA", 0x1002 => "AMD", 0x8086 => "Intel", _ => $"0x{vendorId:X4}" };
            AdapterName = name;
            _log($"Görüntü ekran kartı: {name} ({vendor}, {vram / 1048576} MB)");
            return vram;
        }
        catch (Exception e)
        {
            _log($"UYARI: Ekran kartı bilgisi okunamadı: {e.Message}");
            CrashGuard.Write("  ayrıntı: " + e); // yığın izi yalnız dosyaya
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Fn(IntPtr self, out DxgiAdapterDesc1 desc);

    /// <summary>IDXGIAdapter1::GetDesc1 (sanal tablo 10. sıra) doğrudan çağrılır.</summary>
    internal static (string Name, uint VendorId, long Vram) ReadAdapterDesc(IntPtr adapter1)
    {
        IntPtr vtbl = Marshal.ReadIntPtr(adapter1);
        var fn = Marshal.GetDelegateForFunctionPointer<GetDesc1Fn>(Marshal.ReadIntPtr(vtbl, 10 * IntPtr.Size));
        int hr = fn(adapter1, out var d);
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        ulong vram = d.DedicatedVideoMemory.ToUInt64();
        return (d.Description ?? "", d.VendorId, vram > long.MaxValue ? long.MaxValue : (long)vram);
    }

    /// <summary>Hazırlanmış kaynak: pencere veya monitör (Windows ekran yakalaması).</summary>
    /// <param name="Hwnd">Pencere kaynağıysa penceresi.</param>
    /// <param name="Game">Tam ekran yedeğinde ekranı yakalanan oyunun penceresi.</param>
    /// <param name="Device">Ekran kaynağıysa monitör adı.</param>
    private sealed record Source(GraphicsCaptureItem Item, int Width, int Height, string Name, IntPtr Hwnd,
                                 IntPtr Game = default, string? Device = null);

    private static Source Prepare(string target)
    {
        // Eski "Oyun yakalama" (masaüstü çoğaltma) bazı sürücülerde Windows içinde çöküyordu (DuplicateOutput1,
        // erişim ihlali; .NET yakalayamaz). Aynı ekran artık Windows ekran yakalamasıyla alınır.
        if (target.StartsWith("game:", StringComparison.Ordinal)) target = "monitor:" + target["game:".Length..];
        var (item, hwnd, device) = CreateItem(target);
        return new Source(item, item.Size.Width, item.Size.Height, item.DisplayName, hwnd, Device: device);
    }

    /// <summary>
    /// Tam ekran oyun pencere olarak kare vermiyorsa (gerçek tam ekran, ör. Rocket League) oyunun
    /// bulunduğu monitör yakalanır. Oyun önde değilken kareler alınmaz: masaüstü yayına gitmez.
    /// </summary>
    private static Source ScreenOf(Source window)
    {
        var item = D3D.ItemForMonitor(MonitorFromWindow(window.Hwnd, 2 /* MONITOR_DEFAULTTONEAREST */));
        return new Source(item, item.Size.Width, item.Size.Height, window.Name + " (tam ekran: monitörü)", IntPtr.Zero,
                          Game: window.Hwnd, Device: Screen.FromHandle(window.Hwnd).DeviceName);
    }

    private static bool IsFullscreen(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var r)) return false;
        var m = Screen.FromHandle(hwnd).Bounds;
        return FullscreenCheck.Covers((r.Left, r.Top, r.Right, r.Bottom), (m.Left, m.Top, m.Right, m.Bottom));
    }

    /// <summary>Yakalanan oyunun/ekranın monitörü ("akıcı yakalama" noktası buraya konur); bilinmiyorsa null.</summary>
    public Rectangle? SourceScreen
    {
        get
        {
            var h = _gameHwnd != IntPtr.Zero ? _gameHwnd : _srcHwnd;
            if (h != IntPtr.Zero) return IsWindow(h) ? Screen.FromHandle(h).Bounds : null;
            var d = _srcDevice;
            return Screen.AllScreens.FirstOrDefault(x => x.DeviceName == d)?.Bounds;
        }
    }

    private static (GraphicsCaptureItem, IntPtr, string?) CreateItem(string target)
    {
        if (target.StartsWith("monitor:", StringComparison.Ordinal))
        {
            var name = target["monitor:".Length..];
            var mons = CaptureTargets.Monitors();
            int idx = MonitorTarget.Resolve(mons.Select(m => m.Name).ToList(), name);
            if (idx < 0) throw new InvalidOperationException($"Ekran bulunamadı: {name}. Görüntü sekmesinde Yenile'ye basıp yeniden seçin.");
            return (D3D.ItemForMonitor(mons[idx].Handle), IntPtr.Zero, mons[idx].Name);
        }
        if (target.StartsWith("window:", StringComparison.Ordinal))
        {
            var title = target["window:".Length..];
            var hwnd = CaptureTargets.FindWindow(title);
            if (hwnd == IntPtr.Zero)
                throw new InvalidOperationException($"Pencere bulunamadı: '{title}'. Oyunu açıp Görüntü sekmesinde Yenile'ye basın.");
            return (D3D.ItemForWindow(hwnd), hwnd, null);
        }
        throw new InvalidOperationException("Görüntü kaynağı seçilmedi. Görüntü sekmesinden oyun penceresini seçin.");
    }

    /// <summary>"source" = kaynak boyutu; "1080p"/"720p" = 16:9 tuval (kaynak sığdırılır).</summary>
    internal static (int W, int H) TargetSize(string res, int srcW, int srcH) => res switch
    {
        "720p" => (1280, 720),
        "source" => (Math.Max(2, srcW & ~1), Math.Max(2, srcH & ~1)),
        _ => (1920, 1080),
    };

    private void CreatePipeline()
    {
        var vsCode = Compiler.Compile(ShaderSource, "VS", "video.hlsl", "vs_4_0");
        var psCode = Compiler.Compile(ShaderSource, "PS", "video.hlsl", "ps_4_0");
        _vs = _device!.CreateVertexShader(vsCode.Span);
        _ps = _device.CreatePixelShader(psCode.Span);
        _sampler = _device.CreateSamplerState(SamplerDescription.LinearClamp);
    }

    private void CreateSlots(int capacity)
    {
        _slots = Array.Empty<ID3D11Texture2D>();
        _slotRtvs = Array.Empty<ID3D11RenderTargetView>();
        AddSlots(capacity);
    }

    /// <summary>Halkaya yuva ekler (eskiler yerinde kalır). Bellek yetmezse eklenenler bırakılır ve hata atılır.</summary>
    private void AddSlots(int capacity)
    {
        var desc = new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_width, (uint)_height, 1, 1,
                                            BindFlags.RenderTarget | BindFlags.ShaderResource);
        int old = _slots.Length;
        var slots = new ID3D11Texture2D[capacity];
        var rtvs = new ID3D11RenderTargetView[capacity];
        Array.Copy(_slots, slots, old);
        Array.Copy(_slotRtvs, rtvs, old);
        try
        {
            for (int i = old; i < capacity; i++)
            {
                slots[i] = _device!.CreateTexture2D(desc);
                rtvs[i] = _device.CreateRenderTargetView(slots[i]);
                // Yayın sürerken yüzlerce dokuyu bir seferde ayırmak ekran kartını (özellikle AMD'de)
                // anlık durduruyordu: küçük parçalar halinde, arada oyuna ve çizime nefes aldırarak.
                if (_running && (i - old) % 8 == 7) Thread.Sleep(15);
            }
        }
        catch
        {
            for (int i = old; i < capacity; i++) { rtvs[i]?.Dispose(); slots[i]?.Dispose(); }
            throw;
        }
        lock (_gpu) (_slots, _slotRtvs) = (slots, rtvs);
    }

    /// <summary>
    /// Gecikmeyi yayın sürerken değiştirir (arayüz iş parçacığından). Artınca halka büyütülür;
    /// ekran kartı belleği yetmezse false döner ve gecikme değişmez.
    /// </summary>
    public bool SetDelay(int delayMs)
    {
        if (!_running || _schedule is null) return false;
        int maxDelay = delayMs + _cfg.DriftToleranceMs;
        int capacity = FrameSchedule.Capacity(_cfg.Fps, maxDelay);
        if (capacity > _schedule.SlotCount)
        {
            try { AddSlots(capacity); }
            catch (Exception e)
            {
                _log($"UYARI: Gecikme {delayMs} ms yapılamadı (ekran kartı belleği yetmedi: {e.Message}). Daha düşük gecikme veya 720p seçin.");
                return false;
            }
            _schedule.Grow(capacity); // dokular hazır olduktan sonra: yeni sıra numaraları hemen verilebilir
            long bytes = FrameSchedule.VramBytes(_width, _height, _cfg.Fps, maxDelay);
            _log($"Görüntü halkası {capacity} kareye büyütüldü (~{bytes / 1048576} MB ekran kartı belleği).");
            if (VideoBudget.CheckVram(bytes, _vram) is string warn) _log("UYARI: " + warn);
        }
        _cfg.DelayMs = delayMs;
        return true;
    }

    private void CreateSwapChain(IntPtr hwnd)
    {
        using var dxgiDevice = _device!.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        var desc = new SwapChainDescription1
        {
            Width = (uint)_width,
            Height = (uint)_height,
            Format = Format.B8G8R8A8_UNorm,
            BufferCount = 3,
            BufferUsage = Usage.RenderTargetOutput,
            Flags = SwapChainFlags.FrameLatencyWaitableObject,
            SampleDescription = new SampleDescription(1, 0),
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
        };
        _swap = factory.CreateSwapChainForHwnd(_device, hwnd, desc);
        factory.MakeWindowAssociation(hwnd, WindowAssociationFlags.IgnoreAll);
        // Çizim monitör yenilemesine bağlı: her turda ekran yeni kare almaya hazır olana kadar beklenir.
        using var sc2 = _swap.QueryInterface<IDXGISwapChain2>();
        // 2: ekran kartı bir an oyun/Whisper ile meşgul olursa sıradaki kare hazır bekler, yenileme kaçmaz.
        // Gecikmeyi ~1 kare (16 ms) artırır; saniyelerce geciktirilen yayında önemsiz.
        sc2.MaximumFrameLatency = 2;
        _frameWaitable = sc2.FrameLatencyWaitableObject;
    }

    /// <summary>
    /// Yayın sürerken kaynağı değiştirir (arayüz iş parçacığından). Halka, pencere ve gecikme
    /// aynı kalır: yayında eski kaynak gecikme süresi kadar daha görünür, sonra yenisi gelir;
    /// ses ile senkron bozulmaz. Yeni kaynak bulunamazsa eskisi sürer ve istisna fırlatılır.
    /// </summary>
    public void ChangeSource(string target)
    {
        lock (_captureLock) ChangeSourceLocked(target);
    }

    private void ChangeSourceLocked(string target)
    {
        if (!_running) throw new InvalidOperationException("Görüntü çalışmıyor.");
        var src = Prepare(target); // bulunamazsa eski kaynak sürer
        StopCapture();
        _sourceClosedAt = -1;
        try
        {
            StartCapture(src);
        }
        catch (Exception e)
        {
            // Yeni kaynak kurulamadı (ör. başka program bu ekranı çoğaltıyor): eskisine dön.
            try
            {
                StartCapture(Prepare(_currentTarget));
            }
            catch (Exception e2)
            {
                _log($"HATA: Eski kaynağa da dönülemedi ({e2.Message}); görüntü donuk. Durdur → Başlat yapın.");
            }
            throw new InvalidOperationException(e.Message, e);
        }
        _currentTarget = target;
        _newSource = true;
        _log($"Görüntü kaynağı değişti: {src.Name}");
    }

    private void StopCapture()
    {
        var (session, pool) = (_session, _pool);
        _session = null;
        _pool = null;
        _item = null;
        try { session?.Dispose(); } catch { }
        try { pool?.Dispose(); } catch { }
    }

    private void StartCapture(Source src)
    {
        Interlocked.Exchange(ref _lastFrameTicks, Stopwatch.GetTimestamp()); // bekçi yeni kaynağa süre tanısın
        var item = src.Item;
        _item = item;
        _srcHwnd = src.Hwnd;
        _gameHwnd = src.Game;
        _srcDevice = src.Device;
        _poolSize = item.Size;
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winrtDevice!, DirectXPixelFormat.B8G8R8A8UIntNormalized, PoolBuffers, _poolSize);
        _pool.FrameArrived += OnFrame;
        item.Closed += (_, _) =>
        {
            if (!ReferenceEquals(item, _item)) return; // değiştirilmiş eski kaynak
            _sourceClosedAt = Stopwatch.GetTimestamp();
            _log("UYARI: Yakalanan pencere kapandı. Görüntü sekmesinden yeni kaynak seçin.");
        };
        _session = _pool.CreateCaptureSession(item);
        _session.IsCursorCaptureEnabled = _cfg.ShowCursor;
        if (ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired"))
        {
            try
            {
                _ = GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless);
                _session.IsBorderRequired = false;
            }
            catch { /* sarı kenarlık kalır; önemli değil */ }
        }
        _session.StartCapture();
    }

    private void OnFrame(Direct3D11CaptureFramePool pool, object _)
    {
        try
        {
            using var frame = pool.TryGetNextFrame();
            if (frame is null || !_running || !ReferenceEquals(pool, _pool)) return; // eski kaynağın son kareleri
            // Tam ekran yedeği: oyun önde değilse (alt-tab) ekranı yayına verme; görüntü son karede donar.
            if (_gameHwnd != IntPtr.Zero && GetForegroundWindow() != _gameHwnd) return;
            var size = frame.ContentSize;
            if (size.Width <= 0 || size.Height <= 0) return;
            if (size.Width != _poolSize.Width || size.Height != _poolSize.Height)
            {
                // Pencere boyutu değişti: havuzu yeni boyutla yeniden kur, bu kareyi atla.
                _poolSize = size;
                pool.Recreate(_winrtDevice!, DirectXPixelFormat.B8G8R8A8UIntNormalized, PoolBuffers, size);
                return;
            }
            long ts = TimeConv.ToStopwatchTicks(frame.SystemRelativeTime.Ticks, Stopwatch.Frequency);
            var slot = _schedule!.BeginWrite(ts);
            if (slot is not int k) return;
            using (var src = D3D.TextureOf(frame.Surface))
            {
                lock (_gpu)
                {
                    if (!_running || _ctx is null) return; // Stop() bu arada kaynakları bıraktı
                    DrawInto(src, size.Width, size.Height, k);
                }
            }
            _schedule.EndWrite(k, ts);
            CountFrame();
        }
        catch (ObjectDisposedException) when (!ReferenceEquals(pool, _pool))
        {
            // Yakalama bu arada yeniden kuruldu/kaynak değişti: eski havuzun son karesi, önemsiz.
        }
        catch (Exception e)
        {
            _log($"HATA: Görüntü karesi işlenemedi: {e.Message}");
        }
    }

    private void CountFrame()
    {
        long now = Stopwatch.GetTimestamp();
        Interlocked.Exchange(ref _lastFrameTicks, now);
        if (_fpsWindowStart == 0) _fpsWindowStart = now;
        _framesThisSecond++;
        if (now - _fpsWindowStart >= Stopwatch.Frequency)
        {
            CapturedFps = _framesThisSecond * (double)Stopwatch.Frequency / (now - _fpsWindowStart);
            _framesThisSecond = 0;
            _fpsWindowStart = now;
        }
    }

    /// <summary>Kaynak kareyi en-boy oranını koruyarak yuvaya ölçekler (kenarlar siyah).</summary>
    private void DrawInto(ID3D11Texture2D src, int srcW, int srcH, int slot)
    {
        var ctx = _ctx!;
        if (_staging is null || _stagingW != srcW || _stagingH != srcH)
        {
            _stagingSrv?.Dispose();
            _staging?.Dispose();
            _staging = _device!.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)srcW, (uint)srcH, 1, 1, BindFlags.ShaderResource));
            _stagingSrv = _device.CreateShaderResourceView(_staging);
            (_stagingW, _stagingH) = (srcW, srcH);
        }
        ctx.CopySubresourceRegion(_staging, 0, 0, 0, 0, src, 0, new Box(0, 0, 0, srcW, srcH, 1));

        double scale = Math.Min((double)_width / srcW, (double)_height / srcH);
        float vw = (float)(srcW * scale), vh = (float)(srcH * scale);
        ctx.ClearRenderTargetView(_slotRtvs[slot], new Color4(0, 0, 0, 1));
        ctx.OMSetRenderTargets(_slotRtvs[slot]);
        ctx.RSSetViewport(new Viewport((_width - vw) / 2, (_height - vh) / 2, vw, vh));
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(_vs);
        ctx.PSSetShader(_ps);
        ctx.PSSetShaderResource(0, _stagingSrv!);
        ctx.PSSetSampler(0, _sampler);
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
    }

    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    /// <summary>
    /// Yakalama kare göndermeyi bırakırsa (ör. ekran kartı oyun/Whisper yüküyle tıkandı, sürücü
    /// sıfırlandı, oyun tam ekran moduna geçti) yakalamayı arka planda yeniden kurar. Her yeniden
    /// kurma oyunu da takıltır: işe yaramıyorsa giderek seyrekleşir (<see cref="StallBackoff"/>).
    /// </summary>
    private void WatchForStall(long now, long freq)
    {
        // Kaynak pencere kapandıysa yeniden kurmak boşuna (yalnız "bulunamadı" uyarısı üretir).
        if (_sourceClosedAt >= 0) return;
        var game = _gameHwnd;
        if (game != IntPtr.Zero)
        {
            if (!IsWindow(game))
            {
                _sourceClosedAt = now;
                _log("UYARI: Yakalanan oyun kapandı. Görüntü sekmesinden yeni kaynak seçin.");
                return;
            }
            if (GetForegroundWindow() != game)
            {
                Interlocked.Exchange(ref _lastFrameTicks, now); // bilerek donuk: takılma sayılmasın
                return;
            }
            if (now - _lastModeCheck > freq)
            {
                _lastModeCheck = now;
                if (!IsFullscreen(game))
                {
                    QueueRestart(() => Prepare(_currentTarget), "Oyun tam ekrandan çıktı; yeniden oyun penceresi yakalanıyor.");
                    return;
                }
            }
        }
        long last = Interlocked.Read(ref _lastFrameTicks);
        if (last == 0 || now - last < 2 * freq) return;
        // Simge durumuna küçültülmüş pencere hiç kare vermez; yeniden kurmak yalnız oyunu takıltır.
        if (_srcHwnd != IntPtr.Zero && IsIconic(_srcHwnd)) return;
        double sec = now / (double)freq;
        if (_newSource) { _newSource = false; _backoff = new(); }
        if (Volatile.Read(ref _restarting) != 0 || !_backoff.ShouldRestart(sec)) return;
        _backoff.Restarted(sec);
        // İkinci kez de kare gelmiyorsa ve oyun tam ekransa pencere yakalama işe yaramıyor: monitörünü yakala.
        var hwnd = _srcHwnd;
        Source OnScreen()
        {
            var src = Prepare(_currentTarget);
            return src.Hwnd == IntPtr.Zero ? src : ScreenOf(src);
        }
        if (_backoff.Streak >= 2 && hwnd != IntPtr.Zero && IsFullscreen(hwnd))
        {
            QueueRestart(OnScreen, "Oyun tam ekranda; pencere olarak görüntü vermiyor. Oyunun monitörü yakalanıyor " +
               "(oyundan çıkınca görüntü donar, masaüstü yayına gitmez). En akıcısı için oyunu Kenarlıksız modda açın.");
            return;
        }
        double nextWait = _backoff.WaitSec;
        // Yedekteyken monitörde kalınır; pencereye dönmek yine kare vermezdi.
        QueueRestart(game != IntPtr.Zero ? OnScreen : () => Prepare(_currentTarget), null, () =>
        {
            int n = Interlocked.Increment(ref _restarts);
            long t = Stopwatch.GetTimestamp();
            if (n == 1 || t - _lastStallLog > 60 * freq)
            {
                _lastStallLog = t;
                _log($"UYARI: Görüntü 2 sn'dir gelmiyordu; yakalama yeniden başlatıldı (toplam {n}; tekrar gerekirse en erken {nextWait:0} sn sonra). " +
                     "Sık oluyorsa: oyunu Kenarlıksız/Pencereli modda açın veya ekran kartı aşırı yüklüyse Whisper modelini küçültün.");
            }
        });
    }

    /// <summary>Yakalamayı arka planda (çizimi bekletmeden) verilen kaynakla yeniden kurar.</summary>
    private void QueueRestart(Func<Source> make, string? message, Action? after = null)
    {
        if (Interlocked.CompareExchange(ref _restarting, 1, 0) != 0) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                lock (_captureLock)
                {
                    if (!_running) return;
                    var src = make(); // bulunamazsa eski yakalama sürer
                    StopCapture();
                    StartCapture(src);
                }
                if (message is not null) _log(message);
                after?.Invoke();
            }
            catch (Exception e)
            {
                _log($"UYARI: Yakalama yeniden başlatılamadı: {e.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _restarting, 0);
            }
        });
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out WinRect rect);
    [StructLayout(LayoutKind.Sequential)] private struct WinRect { public int Left, Top, Right, Bottom; }
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    private const int DxgiStatusOccluded = 0x087A0001;

    /// <summary>
    /// Monitör yenilemesiyle çizer: kendi zamanlayıcısıyla (Sleep) çizmek, yenilemeyle uyumsuz
    /// olduğu için kareleri düzensiz gösteriyordu (takılma). Her turda swapchain'in "hazırım"
    /// sinyali beklenir (kilit dışında, yakalamayı bekletmez), sonra <c>şimdi − gecikme</c>'nin karesi
    /// çizilip vsync ile sunulur. Yüksek Hz monitörde her yenilemede değil, kaynak fps'e yetecek
    /// sıklıkta sunulur (<see cref="VsyncCounter.SyncInterval"/>).
    /// </summary>
    private void RenderLoop()
    {
        var mmcss = Mmcss.Join("Games");
        timeBeginPeriod(1);
        using var sleeper = new PreciseSleep();
        try
        {
            long freq = Stopwatch.Frequency;
            int fallbackMs = Math.Max(1, 1000 / _cfg.Fps);
            // Saat kayması düzeltmesi (en fazla tolerans kadar) yumuşatılır; kullanıcının gecikme
            // değişikliği ise sesle aynı anda, bir seferde uygulanır.
            var smooth = new Smoother(0.02, snap: _cfg.DriftToleranceMs + 100);
            using var back = _swap!.GetBuffer<ID3D11Texture2D>(0);
            using var backRtv = _device!.CreateRenderTargetView(back);
            long fpsStart = Stopwatch.GetTimestamp();
            int presented = 0;
            int interval = 1; // kaç yenilemede bir sunulur: kaynak fps'e göre, saniyede bir güncellenir
            while (_running)
            {
                // En fazla ~2 kare bekle: Windows pencereyi çizmiyorsa (ör. ekran dışında) 100 ms beklemek
                // görüntüyü 10 fps'e düşürüyordu.
                if (_frameWaitable != IntPtr.Zero) sleeper.Wait(_frameWaitable, 2 * fallbackMs + 1);
                if (!_running) break;
                long now = Stopwatch.GetTimestamp();
                double audioMs = _audioDelayMs?.Invoke() ?? _cfg.DelayMs;
                long delay = (long)((smooth.Next(audioMs) + _cfg.VideoOffsetMs) * freq / 1000);
                bool closed = _sourceClosedAt >= 0 && now - _sourceClosedAt > delay;
                var slot = closed ? null : _schedule!.SlotToShow(now, delay);
                if (!closed) WatchForStall(now, freq);
                lock (_gpu)
                {
                    if (slot is int k) _ctx!.CopyResource(back, _slots[k]);
                    else _ctx!.ClearRenderTargetView(backRtv, new Color4(0, 0, 0, 1));
                }
                // Kilit dışında: vsync beklerken yakalama iş parçacıkları bekletilmesin (cihaz çok iş
                // parçacıklı korumalı; bağlam erişimi D3D tarafından sıralanır).
                var hr = _swap.Present((uint)interval, PresentFlags.None);
                if (hr.Failure)
                {
                    string why = $"0x{hr.Code:X8}";
                    _log($"HATA: Görüntü penceresi çizilemiyor ({why}; ekran kartı sürücüsü sıfırlanmış olabilir). Durdur → Başlat yapın.");
                    Failed?.Invoke(why);
                    return;
                }
                presented++;
                long t = Stopwatch.GetTimestamp();
                if (t - fpsStart >= freq)
                {
                    RenderFps = presented * (double)freq / (t - fpsStart);
                    presented = 0;
                    fpsStart = t;
                    SampleVsync(t, freq, interval);
                    // Windows'taki ayar kesin ve gizli pencerede de okunur; ölçüm yalnız yedek.
                    _displayHz = DisplayRate.Of(_hwnd);
                    interval = VsyncCounter.SyncInterval(_displayHz > 0 ? _displayHz : _vsync.MonitorHz, _cfg.Fps);
                }
                // Görünmüyorsa (ör. tam ekran başka uygulama) vsync beklemez: boşa dönmesin.
                // Hassas bekleme: Thread.Sleep örtülü pencerede 15,6 ms'ye yuvarlanıp fps'i yarıya indiriyordu.
                bool occluded = hr.Code == DxgiStatusOccluded;
                Occluded = occluded;
                if (occluded || _frameWaitable == IntPtr.Zero) sleeper.Sleep(1000.0 / _cfg.Fps);
            }
        }
        catch (Exception e)
        {
            if (_running) _log($"HATA: Görüntü çizimi durdu: {e.Message}");
        }
        finally
        {
            timeEndPeriod(1);
            Mmcss.Leave(mmcss);
        }
    }

    private void SampleVsync(long t, long freq, int interval)
    {
        try
        {
            var r = _swap!.GetFrameStatistics(out var st);
            if (r.Success) _vsync.Sample(st.PresentCount, st.SyncRefreshCount, t, freq, interval);
            else _vsync.Reset(); // pencere gizli/taşındı vb.: istatistik yok
        }
        catch { _vsync.Reset(); }
    }

    /// <summary>Görünür konum (gizliyken gizlenmeden önceki konum); ayarlara kaydetmek için.</summary>
    public Point? WindowLocation => _window is { IsDisposed: false } w ? w.VisibleLocation : null;

    /// <summary>Yayın Görüntüsü ekran dışında mı.</summary>
    public bool WindowHidden => _window is { IsDisposed: false } w && w.Hidden;

    /// <summary>Yayın Görüntüsü'nü ekran dışına taşır / geri getirir (arayüz iş parçacığından). Yeni durumu döndürür.</summary>
    public bool ToggleWindowHidden()
    {
        if (_window is not { IsDisposed: false } w) return false;
        w.SetHidden(!w.Hidden);
        _log(w.Hidden
            ? "Yayın Görüntüsü gizlendi (ekran dışında açık; Live Studio yakalamaya devam etmeli)."
            : "Yayın Görüntüsü gösterildi.");
        return w.Hidden;
    }

    public void Stop()
    {
        _running = false;
        // Çizim döngüsü her turda kısa sürer; bitmeden GPU kaynakları bırakılmamalı.
        if (_renderThread is { } rt && !rt.Join(5000))
        {
            _log("UYARI: Görüntü çizimi zamanında durmadı; ekran kartı kaynakları program kapanınca serbest kalacak.");
            _renderThread = null;
            return;
        }
        _renderThread = null;
        lock (_captureLock) StopCapture();
        try { _winrtDevice?.Dispose(); } catch { }
        _winrtDevice = null;
        lock (_gpu)
        {
            foreach (var r in _slotRtvs) r.Dispose();
            foreach (var t in _slots) t.Dispose();
            _slotRtvs = Array.Empty<ID3D11RenderTargetView>();
            _slots = Array.Empty<ID3D11Texture2D>();
            _stagingSrv?.Dispose(); _stagingSrv = null;
            _staging?.Dispose(); _staging = null;
            _swap?.Dispose(); _swap = null;
            if (_frameWaitable != IntPtr.Zero) { CloseHandle(_frameWaitable); _frameWaitable = IntPtr.Zero; }
            _sampler?.Dispose(); _vs?.Dispose(); _ps?.Dispose();
            _sampler = null; _vs = null; _ps = null;
            _ctx?.ClearState();
            _ctx?.Dispose(); _ctx = null;
            _device?.Dispose(); _device = null;
        }
        if (_window is { IsDisposed: false } w)
        {
            w.AllowClose = true;
            w.Close();
        }
        _window = null;
    }

    /// <summary>Yayın sürerken: görüntü kayması ve fare imleci (yeniden başlatmadan).</summary>
    public void ApplyLive(int offsetMs, bool showCursor)
    {
        _cfg.VideoOffsetMs = offsetMs; // çizim döngüsü her karede okur
        if (_cfg.ShowCursor == showCursor) return;
        _cfg.ShowCursor = showCursor;
        try { if (_session is { } s) s.IsCursorCaptureEnabled = showCursor; } catch { /* sonraki Başlat'ta geçerli */ }
    }

    public void Dispose() => Stop();
}
