using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace YayinSansuru.Video;

/// <summary>
/// Oyun yakalama (ekran tabanlı): DXGI Desktop Duplication ile bir monitörün görüntüsü.
/// Tam ekran (exclusive dahil çoğu) oyunları yakalar; oyuna kod enjekte etmez (hile korumalı
/// oyunlarda ban riski yok). Fare imleci görüntüye çizilmez.
/// </summary>
internal sealed class DesktopDuplication : IDisposable
{
    /// <summary>Kare: doku, genişlik, yükseklik, QPC zamanı (Stopwatch tick'i), dönüş (0/1/2/3 = 0/90/180/270).</summary>
    public delegate void FrameHandler(ID3D11Texture2D texture, int width, int height, long qpcTime, int rotation);

    private readonly ID3D11Device _device;
    private readonly IDXGIOutput1 _output;
    private readonly FrameHandler _onFrame;
    private readonly Action<string> _log;
    private readonly Thread _thread;
    private IDXGIOutputDuplication? _dup;
    private volatile bool _stop;
    private int _rotation;

    public int Width { get; }
    public int Height { get; }

    /// <summary>Aygıt adı (ör. \\.\DISPLAY1) ile monitörü ve bağlı olduğu ekran kartını bulur.</summary>
    public static (IDXGIAdapter1 Adapter, IDXGIOutput1 Output)? Find(string deviceName)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
        {
            for (uint o = 0; adapter.EnumOutputs(o, out var output).Success; o++)
            {
                if (string.Equals(output.Description.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                {
                    var o1 = output.QueryInterface<IDXGIOutput1>();
                    output.Dispose();
                    return (adapter, o1);
                }
                output.Dispose();
            }
            adapter.Dispose();
        }
        return null;
    }

    public DesktopDuplication(ID3D11Device device, IDXGIOutput1 output, FrameHandler onFrame, Action<string> log)
    {
        _device = device;
        _output = output;
        _onFrame = onFrame;
        _log = log;
        var r = output.Description.DesktopCoordinates;
        Width = r.Right - r.Left;
        Height = r.Bottom - r.Top;
        try { Create(); } // ilk kurulum hatası çağırana gitsin (ör. başka program bu ekranı çoğaltıyor)
        catch
        {
            _output.Dispose();
            throw;
        }
        _thread = new Thread(Run) { IsBackground = true, Name = "oyun-yakalama", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private void Create()
    {
        _dup?.Dispose();
        _dup = null;
        try
        {
            // BGRA8 iste: HDR monitörde de ölçekleme yolunun beklediği biçim gelir.
            using var o5 = _output.QueryInterface<IDXGIOutput5>();
            _dup = o5.DuplicateOutput1(_device, 0, new[] { Format.B8G8R8A8_UNorm });
        }
        catch (Exception) when (_dup is null)
        {
            _dup = _output.DuplicateOutput(_device); // eski Windows
        }
        // ModeRotation: Unspecified=0, Identity=1, Rotate90=2, Rotate180=3, Rotate270=4
        _rotation = Math.Max(0, (int)_dup!.Description.Rotation - 1) & 3;
    }

    private void Run()
    {
        var mmcss = Mmcss.Join("Capture");
        try { Loop(); }
        finally { Mmcss.Leave(mmcss); }
    }

    private void Loop()
    {
        int failures = 0;
        while (!_stop)
        {
            try
            {
                if (_dup is null)
                {
                    Create();
                    failures = 0;
                }
                var hr = _dup!.AcquireNextFrame(100, out var info, out var resource);
                if (hr.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code) continue;
                if (hr.Code == Vortice.DXGI.ResultCode.AccessLost.Code)
                {
                    // Çözünürlük değişti, UAC, tam ekrana geçiş: yeniden kur.
                    _dup.Dispose();
                    _dup = null;
                    Thread.Sleep(100);
                    continue;
                }
                hr.CheckError();
                try
                {
                    // LastPresentTime 0: yalnızca fare hareket etti, yeni görüntü yok.
                    if (info.LastPresentTime != 0 && resource is not null)
                    {
                        using var tex = resource.QueryInterface<ID3D11Texture2D>();
                        var d = tex.Description;
                        _onFrame(tex, (int)d.Width, (int)d.Height, info.LastPresentTime, _rotation);
                    }
                }
                finally
                {
                    resource?.Dispose();
                    _dup.ReleaseFrame();
                }
            }
            catch (Exception e) when (!_stop)
            {
                _dup?.Dispose();
                _dup = null;
                if (++failures == 1 || failures % 50 == 0)
                    _log($"UYARI: Oyun yakalama: {e.Message} (yeniden deneniyor)");
                Thread.Sleep(200);
            }
        }
    }

    public void Dispose()
    {
        _stop = true;
        // İş parçacığı AcquireNextFrame içindeyken serbest bırakmak çökertir; bitmediyse bırakma.
        if (!_thread.Join(2000)) return;
        _dup?.Dispose();
        _dup = null;
        _output.Dispose();
    }
}

/// <summary>Windows'un çoklu ortam zamanlayıcısı (MMCSS): iş parçacığına oyun/yakalama önceliği verir.</summary>
internal static class Mmcss
{
    [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref uint index);

    [DllImport("avrt.dll")]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

    /// <summary>
    /// Bu iş parçacığını MMCSS görevine katar ("Games", "Capture"). İş parçacığı biterken
    /// <see cref="Leave"/> çağrılmalı; havuz iş parçacıklarında kullanılmamalı.
    /// </summary>
    public static IntPtr Join(string task)
    {
        try
        {
            uint index = 0;
            return AvSetMmThreadCharacteristicsW(task, ref index);
        }
        catch { return IntPtr.Zero; }
    }

    public static void Leave(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        try { AvRevertMmThreadCharacteristics(handle); } catch { }
    }
}
