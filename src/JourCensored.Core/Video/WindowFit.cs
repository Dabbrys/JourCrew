namespace JourCensored.Core.Video;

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
