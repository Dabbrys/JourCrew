using System.Text.RegularExpressions;

namespace JourCensored.Core.Whisper;

/// <summary>
/// Kelime zamanı vermeyen tanıma (EVREN qwen3-asr yalnız metin döner) için kelime zamanlarını
/// tahmin eder: konuşmanın başladığı/bittiği yer sesin şiddetinden bulunur, kelimeler bu aralığa
/// harf sayılarına göre dağıtılır. Kısa (2,5 sn) parçalarda hata birkaç yüz ms; pay bunu karşılar.
/// </summary>
public static partial class TextTiming
{
    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’][\p{L}]+)?")]
    private static partial Regex WordRx();

    public static List<string> Words(string text) => WordRx().Matches(text).Select(m => m.Value).ToList();

    public static List<TimedWord> Estimate(string text, ReadOnlySpan<float> window, int rate)
    {
        var words = Words(text);
        var result = new List<TimedWord>(words.Count);
        if (words.Count == 0 || window.Length == 0) return result;
        var (from, to) = VoicedSpan(window, rate);
        double total = words.Sum(w => w.Length + 1.0); // +1: kelime arası
        double pos = 0;
        foreach (var w in words)
        {
            double a = from + (to - from) * pos / total;
            pos += w.Length + 1;
            double b = from + (to - from) * (pos - 1) / total;
            result.Add(new TimedWord(w, a, b));
        }
        return result;
    }

    /// <summary>Hızlı konuşmada saniyedeki harf sayısı (üst sınır); metin bundan uzun süremez sayılır.</summary>
    public const double FastCharsPerSec = 15;

    /// <summary>
    /// Tahminin belirsizliği (sn): sesli bölüm metnin hızlı söylenişinden ne kadar uzunsa kelimeler o
    /// kadar kayabilir (ör. mikrofona oyun/müzik sızınca bütün parça "sesli" görünür). Pay buna göre
    /// genişletilmeli; en fazla <paramref name="max"/>.
    /// </summary>
    public static double Uncertainty(string text, ReadOnlySpan<float> window, int rate, double max = 0.8)
    {
        var words = Words(text);
        if (words.Count == 0 || window.Length == 0) return 0;
        var (from, to) = VoicedSpan(window, rate);
        double needed = words.Sum(w => w.Length + 1.0) / FastCharsPerSec;
        return Math.Clamp((to - from - needed) / 2, 0, max);
    }

    /// <summary>Konuşmanın parça içindeki başı ve sonu (sn); belirgin ses yoksa bütün parça.</summary>
    public static (double From, double To) VoicedSpan(ReadOnlySpan<float> x, int rate)
    {
        int frame = Math.Max(1, rate / 50); // 20 ms
        int n = (x.Length + frame - 1) / frame;
        var rms = new double[n];
        double peak = 0;
        for (int f = 0; f < n; f++)
        {
            int s = f * frame, len = Math.Min(frame, x.Length - s);
            double sum = 0;
            for (int i = s; i < s + len; i++) sum += x[i] * (double)x[i];
            rms[f] = Math.Sqrt(sum / len);
            peak = Math.Max(peak, rms[f]);
        }
        double sec = x.Length / (double)rate;
        double thr = Math.Max(0.005, peak * 0.15);
        int first = Array.FindIndex(rms, v => v >= thr), last = Array.FindLastIndex(rms, v => v >= thr);
        if (first < 0) return (0, sec);
        return (first * frame / (double)rate, Math.Min(sec, (last + 1) * frame / (double)rate));
    }
}
