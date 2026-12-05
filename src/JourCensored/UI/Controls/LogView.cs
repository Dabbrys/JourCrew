using System.Runtime.InteropServices;

namespace JourCensored.UI.Controls;

/// <summary>
/// Kayıt kutusuna satır ekler. Kullanıcı en alttaysa yeni satırları izler; yukarı kaydırıp eski
/// satırları okuyorsa görünüm ve seçim yerinde kalır (her yeni satırda en sona atmaz).
/// Ekleme ve kırpma sırasında kutu kısa süre yazılabilir yapılır: salt okunur RichEdit metin
/// silmeyi reddedip Windows uyarı sesi çalabiliyordu (2000 satırdan sonra her yeni satırda).
/// </summary>
internal static class LogView
{
    private const int KeepLines = 2000, TrimLines = 500, HardMaxLines = 6000;

    public static void Append(RichTextBox box, IReadOnlyList<(string Text, Color Color)> lines)
    {
        if (lines.Count == 0) return;
        IntPtr h = box.Handle;
        // WinForms ReadOnly özelliği yerine doğrudan ileti: renk/yeniden çizim değişmesin.
        bool ro = box.ReadOnly;
        if (ro) SendMessage(h, EmSetReadOnly, IntPtr.Zero, IntPtr.Zero);
        try { AppendCore(box, h, lines); }
        finally { if (ro) SendMessage(h, EmSetReadOnly, (IntPtr)1, IntPtr.Zero); }
    }

    private static void AppendCore(RichTextBox box, IntPtr h, IReadOnlyList<(string Text, Color Color)> lines)
    {
        bool follow = AtBottom(h);
        var pos = new Point();
        int selStart = box.SelectionStart, selLen = box.SelectionLength;
        if (!follow)
        {
            SendMessage(h, EmGetScrollPos, IntPtr.Zero, ref pos);
            SendMessage(h, WmSetRedraw, IntPtr.Zero, IntPtr.Zero); // ekleme sırasında titremesin
        }
        foreach (var (text, color) in lines)
        {
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionColor = color;
            box.AppendText(text);
        }
        // Satır sayısı: Lines dizisi kurmadan (her seferinde bütün metni kopyalardı).
        int count = box.GetLineFromCharIndex(box.TextLength);
        if (!follow && count <= HardMaxLines)
        {
            box.Select(selStart, selLen);
            SendMessage(h, EmSetScrollPos, IntPtr.Zero, ref pos);
            SendMessage(h, WmSetRedraw, (IntPtr)1, IntPtr.Zero);
            box.Invalidate();
            return;
        }
        if (count > KeepLines)
        {
            box.Select(0, box.GetFirstCharIndexFromLine(TrimLines));
            box.SelectedText = "";
        }
        if (!follow) SendMessage(h, WmSetRedraw, (IntPtr)1, IntPtr.Zero);
        box.SelectionStart = box.TextLength;
        box.ScrollToCaret();
        if (!follow) box.Invalidate();
    }

    /// <summary>Dikey çubuk en altta mı (bir satır payıyla); çubuk yoksa evet.</summary>
    private static bool AtBottom(IntPtr h)
    {
        var si = new ScrollInfo { Size = (uint)Marshal.SizeOf<ScrollInfo>(), Mask = SifAll };
        if (!GetScrollInfo(h, SbVert, ref si) || si.Page == 0) return true;
        return si.Pos + (int)si.Page >= si.Max - 20;
    }

    private const int EmSetReadOnly = 0x00CF;
    private const int WmSetRedraw = 0x000B, EmGetScrollPos = 0x04DD, EmSetScrollPos = 0x04DE, SbVert = 1;
    private const uint SifAll = 0x17;

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo
    {
        public uint Size, Mask;
        public int Min, Max;
        public uint Page;
        public int Pos, TrackPos;
    }

    [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr hwnd, int bar, ref ScrollInfo si);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, ref Point l);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
}
