using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace YayinSansuru.UI;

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

/// <summary>Yuvarlak köşeli, kendisi çizilen düğme (klavye, odak ve Enabled davranışı Button'dan gelir).</summary>
public sealed class RoundButton : Button
{
    public enum Style { Primary, Secondary, Neutral, Nav, Segment, Alert }

    private Style _style;
    private bool _selected, _hover, _down;

    public RoundButton(Style style = Style.Secondary)
    {
        _style = style;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = Theme.Base;
        Height = 38;
    }

    public Style Kind { get => _style; set { _style = value; Invalidate(); } }
    public bool Selected { get => _selected; set { if (_selected != value) { _selected = value; Invalidate(); } } }
    public int Radius { get; set; } = 10;

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    private (Color fill, Color border, Color fore) Colors()
    {
        if (!Enabled)
            return _style == Style.Nav ? (Color.Empty, Color.Empty, Theme.Disabled) : (Theme.Input, Theme.Border, Theme.Disabled);
        return _style switch
        {
            Style.Primary => (_down ? Theme.AccentDown : _hover ? Theme.AccentHover : Theme.Accent, Color.Empty, Color.White),
            Style.Neutral => (_hover ? Color.FromArgb(0x47, 0x4e, 0x5c) : Theme.Neutral, Color.Empty, Color.White),
            Style.Alert => (Theme.AccentSoft, Theme.Accent, Theme.BeepText),
            Style.Nav => _selected ? (Theme.Selected, Color.Empty, Color.White)
                       : (_hover ? Color.FromArgb(0x1c, 0x20, 0x29) : Color.Empty, Color.Empty, Theme.TextSoft),
            Style.Segment => _selected ? (Color.FromArgb(0x2a, 0x1a, 0x1e), Theme.Accent, Color.White)
                           : (_hover ? Theme.Hover : Theme.Input, Theme.InputBorder, Theme.TextSoft),
            _ => (_down ? Theme.Selected : _hover ? Theme.Hover : Theme.Input, Theme.InputBorder, Theme.Text),
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (fill, border, fore) = Colors();
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Theme.Round(r, Radius))
        {
            if (!fill.IsEmpty) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            var line = Focused && ShowFocusCues ? Theme.Link : border;
            if (!line.IsEmpty) using (var p = new Pen(line)) g.DrawPath(p, path);
        }
        var font = _style == Style.Nav && _selected || _style == Style.Primary || _style == Style.Neutral ? Theme.Strong : Font;
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    (_style == Style.Nav ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
        int pad = (int)((_style == Style.Nav ? 12 : 6) * DeviceDpi / 96f);
        var tr = new Rectangle(pad, 0, Width - pad * 3 / 2, Height);
        TextRenderer.DrawText(g, Text, font, tr, fore, flags);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var s = TextRenderer.MeasureText(Text, Theme.Strong);
        return new Size(s.Width + (int)(32 * DeviceDpi / 96f), Math.Max(Height, s.Height + 14));
    }
}

/// <summary>Yuvarlak köşeli kart zemini; alt denetimler kartın rengini miras alır.</summary>
public sealed class Card : Panel
{
    public Card()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        Padding = new Padding(18, 16, 18, 16);
        Margin = new Padding(0, 0, 14, 14);
        Dock = DockStyle.Fill;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 14);
        using var b = new SolidBrush(Theme.Card);
        using var p = new Pen(Theme.Border);
        g.FillPath(b, path);
        g.DrawPath(p, path);
    }
}

/// <summary>Ses seviyesi çubuğu (0..1); yükseldikçe yeşil → sarı → kırmızı.</summary>
public sealed class Meter : Control
{
    private float _value;

    public Meter()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Height = 10;
    }

    public float Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(value - _value) < 0.005f) return;
            _value = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        float rad = Height / 2f;
        using (var track = Theme.Round(r, rad))
        using (var b = new SolidBrush(Theme.Border))
            g.FillPath(b, track);
        if (_value <= 0.01f) return;
        var fill = new RectangleF(0, 0, Math.Max(Height, (Width - 1) * _value), Height - 1);
        var color = _value > 0.9f ? Theme.Accent : _value > 0.7f ? Theme.Warn : Theme.Ok;
        using var fp = Theme.Round(fill, rad);
        using var fb = new SolidBrush(color);
        g.FillPath(fb, fp);
    }
}

/// <summary>Üst çubuktaki durum etiketi: "YAYINDA · 2,0 sn gecikme" gibi.</summary>
public sealed class StatusPill : Control
{
    public enum State { Idle, Busy, Live, Muted }
    private State _state;

    public StatusPill()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Font = Theme.Strong;
        Height = 32;
    }

    public void Set(string text, State state)
    {
        if (text == Text && state == _state) return;
        _state = state;
        Text = text;
        Width = TextRenderer.MeasureText(text, Font).Width + (int)(40 * DeviceDpi / 96f);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (bg, fg, dot) = _state switch
        {
            State.Live => (Theme.AccentSoft, Theme.BeepText, Theme.Accent),
            State.Muted => (Theme.WarnSoft, Theme.Warn, Theme.Warn),
            State.Busy => (Theme.Selected, Theme.Text, Theme.Link),
            _ => (Theme.Selected, Theme.Muted, Theme.Faint),
        };
        using (var path = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), (Height - 1) / 2f))
        using (var b = new SolidBrush(bg))
            g.FillPath(b, path);
        float k = DeviceDpi / 96f, d = 8 * k, y = (Height - d) / 2f;
        using (var db = new SolidBrush(dot)) g.FillEllipse(db, 13 * k, y, d, d);
        int tx = (int)(27 * k);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(tx, 0, Width - tx, Height), fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Hazırlık listesi: her satır tik/ünlem, başlık ve açıklama. Satıra tıklayınca ilgili sayfa açılır.</summary>
public sealed class ChecklistView : Control
{
    public sealed record Item(bool Ok, string Title, string Detail, string Page);

    private IReadOnlyList<Item> _items = Array.Empty<Item>();
    private int _hover = -1;
    public event Action<string>? ItemClicked;

    public ChecklistView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    private int RowHeight => Theme.Strong.Height + Theme.Small.Height + 14;

    public void SetItems(IReadOnlyList<Item> items)
    {
        if (items.SequenceEqual(_items)) return;
        _items = items;
        Invalidate();
    }

    private int RowAt(Point p) => p.Y / RowHeight is var i && i >= 0 && i < _items.Count ? i : -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = RowAt(e.Location);
        Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
        if (i != _hover) { _hover = i; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = RowAt(e.Location);
        if (i >= 0) ItemClicked?.Invoke(_items[i].Page);
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int rh = RowHeight, d = Theme.Strong.Height + 4;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            int y = i * rh;
            if (i == _hover)
                using (var hp = Theme.Round(new RectangleF(-6, y, Width + 5, rh - 2), 8))
                using (var hb = new SolidBrush(Theme.Hover))
                    g.FillPath(hb, hp);
            using (var cb = new SolidBrush(it.Ok ? Theme.OkSoft : Theme.WarnSoft))
                g.FillEllipse(cb, 0, y + 6, d, d);
            TextRenderer.DrawText(g, it.Ok ? "✓" : "!", Theme.Strong, new Rectangle(0, y + 6, d, d),
                it.Ok ? Theme.Ok : Theme.Warn, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int x = d + 12;
            var flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, it.Title, Theme.Strong, new Rectangle(x, y + 4, Width - x, Theme.Strong.Height + 2), Theme.Text, flags);
            TextRenderer.DrawText(g, it.Detail, Theme.Small, new Rectangle(x, y + 6 + Theme.Strong.Height, Width - x, Theme.Small.Height + 2),
                it.Ok ? Theme.Muted : Theme.Warn, flags);
        }
    }
}

/// <summary>Son olaylar: en yeni üstte; saat eş aralıklı yazıyla.</summary>
public sealed class EventsView : Control
{
    private readonly List<(string Time, string Text, Color Color)> _rows = new();
    private const int Max = 60;

    public EventsView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Font = Theme.Small;
    }

    public void Add(string time, string text, Color color)
    {
        _rows.Add((time, text, color));
        if (_rows.Count > Max) _rows.RemoveRange(0, _rows.Count - Max);
        Invalidate();
    }

    public void Clear() { _rows.Clear(); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Card);
        int rh = Font.Height + 8;
        int tw = TextRenderer.MeasureText("00:00:00", Theme.Mono).Width + 8;
        if (_rows.Count == 0)
        {
            TextRenderer.DrawText(g, "Henüz olay yok. Başlat'a basınca burada görünür.", Font, new Rectangle(0, 0, Width, rh), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            return;
        }
        int y = 0;
        var flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        for (int i = _rows.Count - 1; i >= 0 && y + rh <= Height; i--, y += rh)
        {
            var r = _rows[i];
            TextRenderer.DrawText(g, r.Time, Theme.Mono, new Rectangle(0, y, tw, rh), Theme.Faint, flags);
            TextRenderer.DrawText(g, r.Text, Font, new Rectangle(tw, y, Width - tw, rh), r.Color, flags);
        }
    }
}
