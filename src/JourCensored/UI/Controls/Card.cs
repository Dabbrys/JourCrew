using System.Drawing.Drawing2D;

namespace JourCensored.UI.Controls;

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
