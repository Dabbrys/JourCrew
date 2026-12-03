using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace JourCensored.Video;

/// <summary>Yakalanabilecek pencereler ve monitörler.</summary>
public static class CaptureTargets
{
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr hmon, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public int rcLeft, rcTop, rcRight, rcBottom;
        public int wkLeft, wkTop, wkRight, wkBottom;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hmon, ref MonitorInfoEx info);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const int DWMWA_CLOAKED = 14;
    private const uint GA_ROOT = 2;

    /// <summary>Görünür, başlıklı üst düzey pencereler (bu programınkiler hariç).</summary>
    public static List<(string Title, IntPtr Hwnd)> Windows()
    {
        var list = new List<(string, IntPtr)>();
        uint self = (uint)Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetAncestor(h, GA_ROOT) != h) return true;
            int len = GetWindowTextLength(h);
            if (len == 0) return true;
            if ((GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64() & WS_EX_TOOLWINDOW) != 0) return true;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == self) return true;
            var sb = new StringBuilder(len + 1);
            GetWindowText(h, sb, sb.Capacity);
            list.Add((sb.ToString(), h));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>
    /// Ekranlar ve aygıt adları (ör. <c>\\.\DISPLAY1</c>). Sıra açılıştan açılışa değişebilir,
    /// ad değişmez; bu yüzden ayarlara ad kaydedilir.
    /// </summary>
    public static List<(string Name, IntPtr Handle)> Monitors()
    {
        var list = new List<(string, IntPtr)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) =>
        {
            var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>(), szDevice = "" };
            string name = GetMonitorInfo(m, ref info) ? info.szDevice : $"{list.Count}";
            list.Add((name, m));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>Önce birebir başlık, yoksa başlığı içeren pencere; bulunamazsa <see cref="IntPtr.Zero"/>.</summary>
    public static IntPtr FindWindow(string title)
    {
        var wins = Windows();
        int i = JourCensored.Core.WindowMatch.Find(wins.Select(w => w.Title).ToList(), title);
        return i < 0 ? IntPtr.Zero : wins[i].Hwnd;
    }
}
