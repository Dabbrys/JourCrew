using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using JourCensored.UI.Controls;

namespace JourCensored.UI;

/// <summary>Koyu tema renkleri, yazı tipleri ve standart denetimleri bu temaya uyduran yardımcılar.</summary>
public static class Theme
{
    public static readonly Color Bg = Color.FromArgb(0x0f, 0x11, 0x15);
    public static readonly Color Sidebar = Color.FromArgb(0x14, 0x17, 0x1d);
    public static readonly Color Card = Color.FromArgb(0x16, 0x1a, 0x21);
    public static readonly Color Border = Color.FromArgb(0x23, 0x28, 0x33);
    public static readonly Color Input = Color.FromArgb(0x1a, 0x1e, 0x26);
    public static readonly Color InputBorder = Color.FromArgb(0x2c, 0x33, 0x40);
    public static readonly Color Hover = Color.FromArgb(0x22, 0x27, 0x33);
    public static readonly Color Selected = Color.FromArgb(0x23, 0x28, 0x33);
    public static readonly Color Text = Color.FromArgb(0xe8, 0xea, 0xf0);
    public static readonly Color TextSoft = Color.FromArgb(0xb8, 0xc0, 0xcc);
    public static readonly Color Muted = Color.FromArgb(0x9a, 0xa3, 0xb2);
    public static readonly Color Faint = Color.FromArgb(0x6f, 0x78, 0x88);
    public static readonly Color Disabled = Color.FromArgb(0x5c, 0x63, 0x70);
    public static readonly Color Accent = Color.FromArgb(0xff, 0x4d, 0x5e);
    public static readonly Color AccentHover = Color.FromArgb(0xff, 0x66, 0x75);
    public static readonly Color AccentDown = Color.FromArgb(0xe0, 0x3c, 0x4d);
    public static readonly Color AccentSoft = Color.FromArgb(0x3a, 0x1d, 0x22);
    public static readonly Color BeepText = Color.FromArgb(0xff, 0x8a, 0x95);
    public static readonly Color Neutral = Color.FromArgb(0x3a, 0x40, 0x4c);
    public static readonly Color Ok = Color.FromArgb(0x3d, 0xdc, 0x97);
    public static readonly Color OkSoft = Color.FromArgb(0x16, 0x3a, 0x2b);
    public static readonly Color Warn = Color.FromArgb(0xff, 0xb5, 0x47);
    public static readonly Color WarnSoft = Color.FromArgb(0x3a, 0x2e, 0x14);
    public static readonly Color Danger = Color.FromArgb(0xff, 0x6b, 0x78);
    public static readonly Color Link = Color.FromArgb(0x7c, 0xc4, 0xff);

    public static readonly Font Base = new("Segoe UI", 10f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Strong = new("Segoe UI Semibold", 10f);
    public static readonly Font H1 = new("Segoe UI Semibold", 16f);
    public static readonly Font H2 = new("Segoe UI Semibold", 11.5f);
    public static readonly Font Big = new("Segoe UI Semibold", 22f);
    public static readonly Font Mono = new("Consolas", 9.5f);

    private static readonly Dictionary<int, Icon?> s_icons = new();

    /// <summary>Programın logosu istenen boyutta (exe'ye gömülü app.ico); bulunamazsa null.</summary>
    public static Icon? AppIcon(int size)
    {
        lock (s_icons)
        {
            if (s_icons.TryGetValue(size, out var cached)) return cached;
            Icon? ic = null;
            try
            {
                using var s = typeof(Theme).Assembly.GetManifestResourceStream("app.ico");
                if (s is not null) ic = new Icon(s, size, size);
            }
            catch { }
            return s_icons[size] = ic;
        }
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        if (d <= 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Başlık çubuğunu koyu yap (Windows 10 20H1+ / 11; eski sürümlerde sessizce yok sayılır).</summary>
    public static void DarkTitleBar(IntPtr hwnd)
    {
        int on = 1;
        try
        {
            if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4);
        }
        catch { }
    }

    private static void DarkScrollbars(Control c, string theme)
    {
        void Set() { try { SetWindowTheme(c.Handle, theme, null); } catch { } }
        if (c.IsHandleCreated) Set();
        c.HandleCreated += (_, _) => Set();
    }

    /// <summary>Standart WinForms denetimlerini (ve alt denetimlerini) koyu temaya uydur.</summary>
    public static void Apply(Control c)
    {
        switch (c)
        {
            case RoundButton:
                break;
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                b.UseVisualStyleBackColor = false;
                b.FlatAppearance.BorderColor = InputBorder;
                b.FlatAppearance.MouseOverBackColor = Hover;
                b.FlatAppearance.MouseDownBackColor = Selected;
                b.BackColor = Input;
                b.ForeColor = Text;
                b.Cursor = Cursors.Hand;
                b.MinimumSize = new Size(0, 32);
                b.Padding = new Padding(8, 0, 8, 0);
                break;
            case ComboBox cb:
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = Input;
                cb.ForeColor = Text;
                DarkScrollbars(cb, "DarkMode_CFD");
                break;
            case RichTextBox r:
                r.BorderStyle = BorderStyle.None;
                r.BackColor = Card;
                r.ForeColor = Text;
                DarkScrollbars(r, "DarkMode_Explorer");
                break;
            case TextBoxBase t:
                t.BorderStyle = BorderStyle.FixedSingle;
                t.BackColor = Input;
                t.ForeColor = Text;
                if (t.Multiline) DarkScrollbars(t, "DarkMode_Explorer");
                break;
            case NumericUpDown n:
                n.BorderStyle = BorderStyle.FixedSingle;
                n.BackColor = Input;
                n.ForeColor = Text;
                break;
            case CheckBox ch:
                ch.FlatStyle = FlatStyle.Flat;
                ch.FlatAppearance.BorderColor = InputBorder;
                ch.FlatAppearance.CheckedBackColor = Input;
                ch.Cursor = Cursors.Hand;
                break;
            case TrackBar tb:
                tb.BackColor = Card;
                break;
            case LinkLabel l:
                l.LinkColor = Link;
                l.ActiveLinkColor = Color.White;
                l.VisitedLinkColor = Link;
                break;
            case ScrollableControl { AutoScroll: true } s:
                DarkScrollbars(s, "DarkMode_Explorer");
                break;
        }
        foreach (Control child in c.Controls) Apply(child);
    }
}
