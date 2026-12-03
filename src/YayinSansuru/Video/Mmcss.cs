using System.Runtime.InteropServices;

namespace YayinSansuru.Video;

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
