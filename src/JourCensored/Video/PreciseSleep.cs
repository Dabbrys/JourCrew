using System.Runtime.InteropServices;

namespace JourCensored.Video;

/// <summary>
/// Milisaniye hassasiyetinde bekleme: yüksek çözünürlüklü bekleme zamanlayıcısı (Windows 10 1803+)
/// sistem zamanlayıcı ayarına bağlı değildir. <see cref="Thread.Sleep(int)"/> Windows 11'de pencere
/// görünmezken 15,6 ms'ye yuvarlanıyordu (16 ms bekleme 31 ms sürüyor, 60 fps 30'a iniyor).
/// Zamanlayıcı kurulamazsa Sleep'e döner. Tek iş parçacığında kullanılmalı.
/// </summary>
internal sealed class PreciseSleep : IDisposable
{
    private const uint HighResolution = 0x2, AllAccess = 0x1F0003, Infinite = 0xFFFFFFFF;
    private IntPtr _timer;

    public PreciseSleep()
    {
        try { _timer = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess); }
        catch { _timer = IntPtr.Zero; }
    }

    public bool HighResolutionTimer => _timer != IntPtr.Zero;

    public void Sleep(double ms)
    {
        if (ms <= 0) return;
        if (_timer == IntPtr.Zero) { Thread.Sleep(Math.Max(1, (int)Math.Round(ms))); return; }
        long due = -(long)(ms * 10_000); // negatif: göreli, 100 ns biriminde
        if (!SetWaitableTimerEx(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0))
        {
            Thread.Sleep(Math.Max(1, (int)Math.Round(ms)));
            return;
        }
        WaitForSingleObject(_timer, Infinite);
    }

    /// <summary>Tutamaç (ör. swapchain'in hazır sinyali) en fazla <paramref name="ms"/> bekler; zaman aşımı hassastır.</summary>
    public void Wait(IntPtr handle, double ms)
    {
        if (_timer == IntPtr.Zero) { WaitForSingleObjectEx(handle, (uint)Math.Max(1, Math.Ceiling(ms)), true); return; }
        long due = -(long)(ms * 10_000);
        if (!SetWaitableTimerEx(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0))
        {
            WaitForSingleObjectEx(handle, (uint)Math.Max(1, Math.Ceiling(ms)), true);
            return;
        }
        WaitForMultipleObjects(2, new[] { handle, _timer }, false, Infinite);
        CancelWaitableTimer(_timer);
    }

    public void Dispose()
    {
        if (_timer != IntPtr.Zero) { CloseHandle(_timer); _timer = IntPtr.Zero; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimerEx(IntPtr timer, ref long due, int period, IntPtr completion, IntPtr arg, IntPtr wakeContext, uint tolerableDelay);
    [DllImport("kernel32.dll")] private static extern bool CancelWaitableTimer(IntPtr timer);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObjectEx(IntPtr handle, uint ms, bool alertable);
    [DllImport("kernel32.dll")] private static extern uint WaitForMultipleObjects(uint count, IntPtr[] handles, bool waitAll, uint ms);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
