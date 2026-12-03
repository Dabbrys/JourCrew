using System.Drawing.Drawing2D;

namespace JourCensored.UI.Controls;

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
