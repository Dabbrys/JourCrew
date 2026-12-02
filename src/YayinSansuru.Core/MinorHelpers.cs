namespace YayinSansuru.Core;

/// <summary>Üstel yumuşatma: titreşen bir ölçümü (ör. ses gecikmesi) yavaşça izler.</summary>
public sealed class Smoother
{
    private readonly double _alpha;
    private double? _value;

    public Smoother(double alpha) => _alpha = alpha;

    public double Next(double value) => (_value = _value is double v ? v + _alpha * (value - v) : value).Value;
}

/// <summary>"monitor:&lt;ad&gt;" hedefini ekran listesinde bulur.</summary>
public static class MonitorTarget
{
    /// <summary>
    /// Önce aygıt adı (ör. <c>\\.\DISPLAY1</c>; açılıştan açılışa sabit), eski biçim için sıra numarası.
    /// Bulunamazsa -1.
    /// </summary>
    public static int Resolve(IReadOnlyList<string> deviceNames, string target)
    {
        for (int i = 0; i < deviceNames.Count; i++)
            if (string.Equals(deviceNames[i], target, StringComparison.OrdinalIgnoreCase)) return i;
        return int.TryParse(target, out int idx) && idx >= 0 && idx < deviceNames.Count ? idx : -1;
    }
}

/// <summary>Pencereyi en-boy oranını koruyarak ekrana sığdırır.</summary>
public static class WindowFit
{
    /// <summary><paramref name="fraction"/>: çalışma alanının en fazla ne kadarı kullanılsın (0–1).</summary>
    public static (int W, int H) Fit(int w, int h, int areaW, int areaH, double fraction)
    {
        double scale = Math.Min(1.0, Math.Min(areaW * fraction / w, areaH * fraction / h));
        return ((int)Math.Round(w * scale), (int)Math.Round(h * scale));
    }
}
