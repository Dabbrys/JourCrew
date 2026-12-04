using System.Runtime.InteropServices;

namespace JourCensored;

/// <summary>
/// Windows 11, penceresi görünmeyen (örtülü, simge durumunda, arka planda) işlemleri "verimlilik
/// moduna" alır: iş parçacıkları yavaş çekirdeğe itilir ve <c>timeBeginPeriod(1)</c> yok sayılıp
/// zamanlayıcı 15,6 ms'ye döner. Yayın Görüntüsü oyunun arkasında kalınca (alt-tab) çizim
/// döngüsünün beklemeleri yuvarlanıp yayın 60 fps'ten ~20 fps'e düşüyordu. Bu işlem için kapatılır.
/// </summary>
internal static class PowerThrottling
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1, IgnoreTimerResolution = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Version, ControlMask, StateMask; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref State info, uint size);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    /// <summary>Verimlilik modunu ve zamanlayıcı kabalaştırmayı kapatır; eski Windows'ta sessizce geçer.</summary>
    public static bool OptOut()
    {
        // StateMask 0: denetlenen her iki kısıtlama da kapalı (işlem hep "ön planda" sayılır).
        var s = new State { Version = 1, ControlMask = ExecutionSpeed | IgnoreTimerResolution, StateMask = 0 };
        try { return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref s, (uint)Marshal.SizeOf<State>()); }
        catch { return false; }
    }
}
