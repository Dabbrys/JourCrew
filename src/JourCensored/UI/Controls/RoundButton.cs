using System.Drawing.Drawing2D;

namespace JourCensored.UI.Controls;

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
