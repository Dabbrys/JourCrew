using System.Drawing.Drawing2D;

namespace JourCensored.UI.Controls;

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
