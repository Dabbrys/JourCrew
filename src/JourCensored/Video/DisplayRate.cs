using System.Runtime.InteropServices;

namespace JourCensored.Video;

/// <summary>
/// Pencerenin bulunduğu monitörün Windows'ta ayarlı yenileme hızı. Swapchain istatistikleri
/// (<see cref="VsyncCounter"/>) pencere gizliyken veya ekran dışındayken okunamayabiliyor;
/// bu değer her zaman var.
/// </summary>
internal static class DisplayRate
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string deviceName, int modeNum, ref DevMode mode);

    private const int CurrentSettings = -1;

    /// <summary>Hz; okunamazsa veya sürücü "varsayılan" (0/1) bildirirse 0. Her iş parçacığından çağrılabilir.</summary>
    public static int Of(IntPtr hwnd)
    {
        try
        {
            var mode = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
            return EnumDisplaySettingsW(Screen.FromHandle(hwnd).DeviceName, CurrentSettings, ref mode) && mode.DisplayFrequency > 1
                ? mode.DisplayFrequency
                : 0;
        }
        catch
        {
            return 0;
        }
    }
}
