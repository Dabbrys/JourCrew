using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace JourCensored.Video;

/// <summary>Direct3D 11 cihazı ve Windows.Graphics.Capture (WinRT) ile arasındaki köprü.</summary>
internal static class D3D
{
    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        IntPtr GetInterface([In] ref Guid iid);
    }

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow([In] IntPtr window, [In] ref Guid iid);
        IntPtr CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid);
    }

    private static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid Texture2DIid = typeof(ID3D11Texture2D).GUID;

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    /// <param name="adapter">Belirli ekran kartı (masaüstü çoğaltma, monitörün bağlı olduğu kartı ister); null = varsayılan.</param>
    public static (ID3D11Device Device, ID3D11DeviceContext Context) CreateDevice(IDXGIAdapter? adapter = null)
    {
        // Varsayılan kart: dizüstülerde (Intel + NVIDIA/AMD) sıradaki ilk kart çoğu zaman tümleşik
        // karttır; görüntü orada işlenince yavaşlar. Windows'tan "yüksek performanslı" kartı iste.
        IDXGIAdapter1? preferred = adapter is null ? HighPerformanceAdapter() : null;
        try
        {
            if (preferred is not null) return Create(preferred);
        }
        catch { /* olmazsa varsayılan karta düş */ }
        finally { preferred?.Dispose(); }
        return Create(adapter);
    }

    /// <summary>Windows'un "yüksek performans" tercihine göre ilk ekran kartı (Windows 10 1803+); yoksa null.</summary>
    public static IDXGIAdapter1? HighPerformanceAdapter()
    {
        try
        {
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory6>();
            var hr = factory.EnumAdapterByGpuPreference(0, GpuPreference.HighPerformance, out IDXGIAdapter1? a);
            if (hr.Failure || a is null) return null;
            // Yazılım (Microsoft Basic Render) kartı istemiyoruz.
            if ((a.Description1.Flags & AdapterFlags.Software) != 0) { a.Dispose(); return null; }
            return a;
        }
        catch { return null; }
    }

    private static (ID3D11Device Device, ID3D11DeviceContext Context) Create(IDXGIAdapter? adapter)
    {
        var levels = new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 };
        var hr = D3D11.D3D11CreateDevice(adapter, adapter is null ? DriverType.Hardware : DriverType.Unknown,
                                         DeviceCreationFlags.BgraSupport, levels,
                                         out ID3D11Device? device, out ID3D11DeviceContext? context);
        if (hr.Failure || device is null || context is null)
            throw new InvalidOperationException($"Direct3D 11 başlatılamadı (0x{hr.Code:X8}). Ekran kartı sürücüsünü güncelleyin.");
        return (device, context);
    }

    public static IDirect3DDevice ToWinRT(ID3D11Device device)
    {
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        int hr = CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var ptr);
        Marshal.ThrowExceptionForHR(hr);
        try { return MarshalInterface<IDirect3DDevice>.FromAbi(ptr); }
        finally { Marshal.Release(ptr); }
    }

    public static ID3D11Texture2D TextureOf(IDirect3DSurface surface)
    {
        var access = surface.As<IDirect3DDxgiInterfaceAccess>();
        var iid = Texture2DIid;
        return new ID3D11Texture2D(access.GetInterface(ref iid));
    }

    private static IGraphicsCaptureItemInterop Interop()
    {
        var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
        return factory.AsInterface<IGraphicsCaptureItemInterop>();
    }

    public static GraphicsCaptureItem ItemForWindow(IntPtr hwnd)
    {
        var iid = GraphicsCaptureItemIid;
        var ptr = Interop().CreateForWindow(hwnd, ref iid);
        try { return GraphicsCaptureItem.FromAbi(ptr); }
        finally { Marshal.Release(ptr); }
    }

    public static GraphicsCaptureItem ItemForMonitor(IntPtr hmon)
    {
        var iid = GraphicsCaptureItemIid;
        var ptr = Interop().CreateForMonitor(hmon, ref iid);
        try { return GraphicsCaptureItem.FromAbi(ptr); }
        finally { Marshal.Release(ptr); }
    }
}
