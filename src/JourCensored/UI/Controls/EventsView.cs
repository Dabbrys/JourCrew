namespace JourCensored.UI.Controls;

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
