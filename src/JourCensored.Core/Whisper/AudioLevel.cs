namespace JourCensored.Core.Whisper;

/// <summary>Whisper'a giden sesin düzeyi (yayına giden ses değişmez).</summary>
public static class AudioLevel
{
    public const float TargetPeak = 0.4f, MaxGain = 8f;

    /// <summary>
    /// Kısık mikrofonda Whisper'ın isabeti düşer: pencerenin tepesi <see cref="TargetPeak"/>'in
    /// altındaysa en fazla <see cref="MaxGain"/> kat yükseltilmiş KOPYA döner. Giriş değişmez.
    /// </summary>
    public static float[] NormalizeForRecognition(float[] x)
    {
        float peak = 0;
        foreach (var v in x) peak = Math.Max(peak, Math.Abs(v));
        if (peak <= 0 || peak >= TargetPeak) return x;
        float gain = Math.Min(MaxGain, TargetPeak / peak);
        var y = new float[x.Length];
        for (int i = 0; i < x.Length; i++) y[i] = x[i] * gain;
        return y;
    }
}
