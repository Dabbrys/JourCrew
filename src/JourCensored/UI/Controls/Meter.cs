using System.Drawing.Drawing2D;

namespace JourCensored.UI.Controls;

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
