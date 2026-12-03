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
using YayinSansuru.Core;

namespace YayinSansuru.Video;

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
cbuffer Rot : register(b0) { int rot; int3 pad; };
struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
VSOut VS(uint id : SV_VertexID) {
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2);
    o.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    // Rotated (portrait) monitor: desktop duplication gives the panel's native orientation.
    if (rot == 1) uv = float2(1 - uv.y, uv.x);        // 90
    else if (rot == 2) uv = float2(1 - uv.x, 1 - uv.y); // 180
    else if (rot == 3) uv = float2(uv.y, 1 - uv.x);   // 270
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
    private ID3D11Buffer[] _rotCb = Array.Empty<ID3D11Buffer>(); // 0, 90, 180, 270 derece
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
    private long _lastRestartTicks;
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

    /// <summary>Yayın Görüntüsü penceresinin bulunduğu monitörün yenileme hızı (Windows'un kare istatistiğinden; bilinmiyorsa 0).</summary>
    public double MonitorHz => _vsync.MonitorHz;

    /// <summary>Saniyede kaçan yenileme: monitör yeni kare bekledi ama çizim yetişmedi (ekran kartı meşgul).</summary>
    public double MissedPerSecond => _vsync.MissedPerSecond;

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
            long vram = DescribeAdapterAndRaisePriority();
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
            CreateSwapChain(_window.Handle);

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
    private sealed record Source(GraphicsCaptureItem Item, int Width, int Height, string Name);

    private static Source Prepare(string target)
    {
        // Eski "Oyun yakalama" (masaüstü çoğaltma) bazı sürücülerde Windows içinde çöküyordu (DuplicateOutput1,
        // erişim ihlali; .NET yakalayamaz). Aynı ekran artık Windows ekran yakalamasıyla alınır.
        if (target.StartsWith("game:", StringComparison.Ordinal)) target = "monitor:" + target["game:".Length..];
        var item = CreateItem(target);
        return new Source(item, item.Size.Width, item.Size.Height, item.DisplayName);
    }

    private static GraphicsCaptureItem CreateItem(string target)
    {
        if (target.StartsWith("monitor:", StringComparison.Ordinal))
        {
            var name = target["monitor:".Length..];
            var mons = CaptureTargets.Monitors();
            int idx = MonitorTarget.Resolve(mons.Select(m => m.Name).ToList(), name);
            if (idx < 0) throw new InvalidOperationException($"Ekran bulunamadı: {name}. Görüntü sekmesinde Yenile'ye basıp yeniden seçin.");
            return D3D.ItemForMonitor(mons[idx].Handle);
        }
        if (target.StartsWith("window:", StringComparison.Ordinal))
        {
            var title = target["window:".Length..];
            var hwnd = CaptureTargets.FindWindow(title);
            if (hwnd == IntPtr.Zero)
                throw new InvalidOperationException($"Pencere bulunamadı: '{title}'. Oyunu açıp Görüntü sekmesinde Yenile'ye basın.");
            return D3D.ItemForWindow(hwnd);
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
        _rotCb = Enumerable.Range(0, 4).Select(r => _device.CreateBuffer(new Int4(r, 0, 0, 0),
            new BufferDescription(16, BindFlags.ConstantBuffer, ResourceUsage.Immutable))).ToArray();
    }

    private void CreateSlots(int capacity)
    {
        var desc = new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_width, (uint)_height, 1, 1,
                                            BindFlags.RenderTarget | BindFlags.ShaderResource);
        _slots = new ID3D11Texture2D[capacity];
        _slotRtvs = new ID3D11RenderTargetView[capacity];
        for (int i = 0; i < capacity; i++)
        {
            _slots[i] = _device!.CreateTexture2D(desc);
            _slotRtvs[i] = _device.CreateRenderTargetView(_slots[i]);
        }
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
    /// <param name="rotation">0/1/2/3 = 0/90/180/270 derece (yalnız oyun yakalamada, dikey monitör).</param>
    private void DrawInto(ID3D11Texture2D src, int srcW, int srcH, int slot, int rotation = 0)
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

        // 90/270'de görünen boyutlar yer değiştirir.
        var (dispW, dispH) = rotation % 2 == 1 ? (srcH, srcW) : (srcW, srcH);
        double scale = Math.Min((double)_width / dispW, (double)_height / dispH);
        float vw = (float)(dispW * scale), vh = (float)(dispH * scale);
        ctx.ClearRenderTargetView(_slotRtvs[slot], new Color4(0, 0, 0, 1));
        ctx.OMSetRenderTargets(_slotRtvs[slot]);
        ctx.RSSetViewport(new Viewport((_width - vw) / 2, (_height - vh) / 2, vw, vh));
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(_vs);
        ctx.VSSetConstantBuffer(0, _rotCb[rotation & 3]);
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
    /// sıfırlandı, oyun tam ekran moduna geçti) yakalamayı arka planda yeniden kurar. Değişmeyen
    /// görüntüde de kare gelmeyebilir; yeniden kurmak o durumda zararsızdır.
    /// </summary>
    private void WatchForStall(long now, long freq)
    {
        long last = Interlocked.Read(ref _lastFrameTicks);
        if (last == 0 || now - last < 2 * freq || now - Interlocked.Read(ref _lastRestartTicks) < 5 * freq) return;
        if (Interlocked.CompareExchange(ref _restarting, 1, 0) != 0) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                lock (_captureLock)
                {
                    if (!_running) return;
                    StopCapture();
                    StartCapture(Prepare(_currentTarget));
                }
                int n = Interlocked.Increment(ref _restarts);
                long t = Stopwatch.GetTimestamp();
                if (n == 1 || t - _lastStallLog > 60 * freq)
                {
                    _lastStallLog = t;
                    _log($"UYARI: Görüntü 2 sn'dir gelmiyordu; yakalama yeniden başlatıldı (toplam {n}). " +
                         "Sık oluyorsa: oyun pencere/kenarlıksız modda mı, ekran kartı aşırı yüklü mü (Whisper modelini küçültün)?");
                }
            }
            catch (Exception e)
            {
                _log($"UYARI: Yakalama yeniden başlatılamadı: {e.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _lastRestartTicks, Stopwatch.GetTimestamp());
                Interlocked.Exchange(ref _restarting, 0);
            }
        });
    }

    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObjectEx(IntPtr handle, uint ms, bool alertable);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    private const int DxgiStatusOccluded = 0x087A0001;

    /// <summary>
    /// Monitör yenilemesiyle çizer: kendi zamanlayıcısıyla (Sleep) çizmek, yenilemeyle uyumsuz
    /// olduğu için kareleri düzensiz gösteriyordu (takılma). Her turda swapchain'in "hazırım"
    /// sinyali beklenir (kilit dışında, yakalamayı bekletmez), sonra <c>şimdi − gecikme</c>'nin karesi
    /// çizilip vsync ile sunulur.
    /// </summary>
    private void RenderLoop()
    {
        var mmcss = Mmcss.Join("Games");
        timeBeginPeriod(1);
        try
        {
            long freq = Stopwatch.Frequency;
            int fallbackMs = Math.Max(1, 1000 / _cfg.Fps);
            var smooth = new Smoother(0.02);
            using var back = _swap!.GetBuffer<ID3D11Texture2D>(0);
            using var backRtv = _device!.CreateRenderTargetView(back);
            long fpsStart = Stopwatch.GetTimestamp();
            int presented = 0;
            while (_running)
            {
                // En fazla ~2 kare bekle: Windows pencereyi çizmiyorsa (ör. ekran dışında) 100 ms beklemek
                // görüntüyü 10 fps'e düşürüyordu.
                if (_frameWaitable != IntPtr.Zero) WaitForSingleObjectEx(_frameWaitable, (uint)(2 * fallbackMs + 1), true);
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
                var hr = _swap.Present(1, PresentFlags.None);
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
                    SampleVsync(t, freq);
                }
                // Görünmüyorsa (ör. tam ekran başka uygulama) vsync beklemez: boşa dönmesin.
                if (hr.Code == DxgiStatusOccluded || _frameWaitable == IntPtr.Zero) Thread.Sleep(fallbackMs);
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

    private void SampleVsync(long t, long freq)
    {
        try
        {
            var r = _swap!.GetFrameStatistics(out var st);
            if (r.Success) _vsync.Sample(st.PresentCount, st.SyncRefreshCount, t, freq);
            else _vsync.Reset(); // pencere gizli/taşındı vb.: istatistik yok
        }
        catch { _vsync.Reset(); }
    }

    /// <summary>"Yayın Görüntüsü" penceresinin konumu (ayarlara kaydetmek için).</summary>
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
            foreach (var b in _rotCb) b.Dispose();
            _rotCb = Array.Empty<ID3D11Buffer>();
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

    public void Dispose() => Stop();
}

/// <summary>
/// Live Studio'nun yakaladığı pencere. Simge durumuna küçültülemez (küçültülen pencere
/// yakalanamaz) ve sansür çalışırken kapatılamaz.
/// </summary>
internal sealed class VideoWindow : Form
{
    private readonly Action<string> _log;
    public bool AllowClose { get; set; }
    public bool Hidden { get; private set; }
    private Point _visibleLocation;

    public Point VisibleLocation => Hidden ? _visibleLocation : Location;

    /// <summary>
    /// Gizle: pencere bütün monitörlerin dışına taşınır ama açık kalır (küçültülen pencere
    /// yakalanamaz). Göster: gizlenmeden önceki konuma döner.
    /// </summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        base.OnHandleDestroyed(e);
    }

    /// <summary>Monitör eklenir/çıkarılırsa gizli pencere görünür alana düşebilir: yeniden dışarı taşı.</summary>
    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (!Hidden || IsDisposed) return;
        BeginInvoke(MoveToHiddenSpot);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>
    /// En sağdaki monitörde 1 piksel kalacak şekilde dışarı taşı ve bütün pencerelerin arkasına gönder.
    /// Tamamen ekran dışındaki pencereyi Windows monitör hızında çizmiyor (yayında fps düşüyordu).
    /// </summary>
    private void MoveToHiddenSpot()
    {
        if (IsDisposed) return;
        var mons = Screen.AllScreens.Select(sc => (sc.Bounds.Left, sc.Bounds.Top, sc.Bounds.Right, sc.Bounds.Bottom)).ToList();
        var (x, y) = WindowPlacement.Peek(mons);
        const uint NoSize = 0x0001, NoActivate = 0x0010;
        SetWindowPos(Handle, new IntPtr(1) /* HWND_BOTTOM */, x, y, 0, 0, NoSize | NoActivate);
    }

    public void SetHidden(bool hidden)
    {
        if (hidden == Hidden) return;
        if (hidden)
        {
            _visibleLocation = Location;
            MoveToHiddenSpot();
        }
        else
        {
            var target = _visibleLocation;
            // Monitör düzeni değiştiyse görünür bir yere getir.
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.Contains(target.X + 50, target.Y + 50)))
                target = Screen.PrimaryScreen!.WorkingArea.Location;
            Location = target;
            Activate();
        }
        Hidden = hidden;
    }

    public VideoWindow(int width, int height, int? x, int? y, Action<string> log)
    {
        _log = log;
        Text = DelayedVideo.WindowTitle;
        if (YayinSansuru.UI.Theme.AppIcon(32) is { } icon) Icon = icon;
        // Ekrandan büyükse en-boy oranı korunarak küçültülür (görüntü yine tam çözünürlükte
        // çizilir; pencere büyütüldükçe Live Studio daha net yakalar).
        var screen = x is int sx && y is int sy ? Screen.FromPoint(new Point(sx, sy)) : Screen.PrimaryScreen!;
        var (cw, ch) = WindowFit.Fit(width, height, screen.WorkingArea.Width, screen.WorkingArea.Height, 0.9);
        ClientSize = new System.Drawing.Size(cw, ch);
        MinimizeBox = false;
        BackColor = System.Drawing.Color.Black;
        ShowInTaskbar = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        if (x is int px && y is int py && Screen.AllScreens.Any(s => s.WorkingArea.Contains(px + 50, py + 50)))
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(px, py);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Win+D vb. ile küçültülen pencere yakalanamaz: geri aç.
        if (WindowState == FormWindowState.Minimized && !AllowClose)
        {
            BeginInvoke(() => WindowState = FormWindowState.Normal);
            _log("Yayın Görüntüsü simge durumuna küçültülemez (yayında görüntü kesilir); geri açıldı.");
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            _log("Yayın Görüntüsü penceresi açık kalmalı. Kapatmak için ana pencerede Durdur'a basın.");
        }
        base.OnFormClosing(e);
    }
}
