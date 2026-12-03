using System.Text.Encodings.Web;
using System.Text.Json;

namespace JourCensored.Core;

/// <summary>Zaman birimi dönüşümleri.</summary>
public static class TimeConv
{
    /// <summary>
    /// 100 ns tick'i (TimeSpan) Stopwatch tick'ine çevirir. <c>ticks * freq</c> çarpımı
    /// ~25 saat açık kalma süresinden sonra long'u taşırdığı için 128 bit ile hesaplanır.
    /// </summary>
    public static long ToStopwatchTicks(long ticks100ns, long frequency) =>
        frequency == TimeSpan.TicksPerSecond
            ? ticks100ns
            : (long)((Int128)ticks100ns * frequency / TimeSpan.TicksPerSecond);
}

/// <summary>Vosk gramer listesi.</summary>
public static class Grammar
{
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Kelimeler + "[unk]"; Türkçe harfler \uXXXX'e kaçırılmaz (Vosk'un JSON okuyucusu çözmez).</summary>
    public static string ToJson(IEnumerable<string> words) => JsonSerializer.Serialize(words.Append("[unk]"), Options);
}

/// <summary>
/// Panik tuşu. Susturulduğu an çalınmakta olan yerden, açıldığı an yakalanmış olan yere
/// kadar her şey sessizdir: gecikme tamponunda bekleyen konuşma açılınca yayına çıkmaz.
/// </summary>
public sealed class MuteGate
{
    private readonly object _lock = new();
    private readonly List<(long A, long B)> _intervals = new();
    private long _openStart = -1;

    public bool Muted { get { lock (_lock) return _openStart >= 0; } }

    /// <param name="outputHead">O an çıkışa giden ilk örneğin yakalama sırası.</param>
    public void Mute(long outputHead) { lock (_lock) if (_openStart < 0) _openStart = outputHead; }

    /// <param name="captureIndex">O ana kadar yakalanmış örnek sayısı.</param>
    public void Unmute(long captureIndex)
    {
        lock (_lock)
        {
            if (_openStart < 0) return;
            _intervals.Add((_openStart, Math.Max(_openStart, captureIndex)));
            _openStart = -1;
        }
    }

    public void Apply(Span<float> mono, long start, int real)
    {
        if (real <= 0) return;
        long end = start + real;
        lock (_lock)
        {
            _intervals.RemoveAll(iv => iv.B <= start);
            var all = _openStart >= 0 ? _intervals.Append((_openStart, long.MaxValue)) : _intervals;
            foreach (var (a, b) in all)
            {
                long s = Math.Max(a, start), e = Math.Min(b, end);
                if (s < e) mono.Slice((int)(s - start), (int)(e - s)).Clear();
            }
        }
    }
}

/// <summary>Yakalanacak pencereyi kayıtlı başlıkla eşleştirir.</summary>
public static class WindowMatch
{
    /// <summary>Önce birebir başlık, yoksa başlığı içeren ilk pencere; yoksa -1.</summary>
    public static int Find(IReadOnlyList<string> titles, string wanted)
    {
        for (int i = 0; i < titles.Count; i++)
            if (string.Equals(titles[i], wanted, StringComparison.OrdinalIgnoreCase)) return i;
        for (int i = 0; i < titles.Count; i++)
            if (titles[i].Contains(wanted, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}

/// <summary>
/// Vosk model klasörü denetimi (yarım indirme yerel çökmeye yol açar). İki yerleşim vardır:
/// yeni (am/final.mdl + graph/) ve eski düz (final.mdl + HCLr.fst/HCLG.fst kökte;
/// vosk-model-small-tr-0.3 böyledir).
/// </summary>
public static class ModelFiles
{
    public static bool LooksValid(string modelPath)
    {
        string P(params string[] parts) => Path.Combine(parts.Prepend(modelPath).ToArray());
        bool acoustic = File.Exists(P("am", "final.mdl")) || File.Exists(P("final.mdl"));
        bool graph = Directory.Exists(P("graph")) || File.Exists(P("HCLr.fst")) || File.Exists(P("HCLG.fst"));
        return acoustic && graph;
    }
}
