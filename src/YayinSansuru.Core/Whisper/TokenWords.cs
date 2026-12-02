using System.Text;

namespace YayinSansuru.Core.Whisper;

/// <summary>Whisper token'ı: metin ve pencereye göre saniye cinsinden zaman.</summary>
public readonly record struct TimedToken(string Text, double Start, double End);

/// <summary>Bir kelime ve pencereye göre zamanı.</summary>
public readonly record struct TimedWord(string Text, double Start, double End);

/// <summary>Whisper'ın alt kelime token'larını kelimelere birleştirir.</summary>
public static class TokenWords
{
    private static bool IsBreak(char c) => (char.IsPunctuation(c) || char.IsSymbol(c) || char.IsWhiteSpace(c))
                                           && c != '\'' && c != '’';

    /// <summary>
    /// Boşlukla başlayan token yeni kelime başlatır; noktalama kelimeyi bitirir; özel token'lar
    /// (<c>[_...]</c>, <c>&lt;|...|&gt;</c>) atlanır. Pencerenin başına veya sonuna
    /// <paramref name="edge"/> saniyeden yakın kelimeler kesik olabileceği için atılır
    /// (kayan pencerede bir sonraki pencerede tamamı görülür).
    /// </summary>
    public static List<TimedWord> Join(IEnumerable<TimedToken> tokens, double windowSec, double edge = 0.1)
    {
        var words = new List<TimedWord>();
        var cur = new StringBuilder();
        double start = 0, end = 0;

        void Flush()
        {
            if (cur.Length > 0 && start >= edge && end <= windowSec - edge)
                words.Add(new TimedWord(cur.ToString(), start, end));
            cur.Clear();
        }

        foreach (var t in tokens)
        {
            var text = t.Text ?? "";
            if (text.StartsWith("[_", StringComparison.Ordinal) || text.StartsWith("<|", StringComparison.Ordinal)) continue;
            foreach (char c in text)
            {
                if (IsBreak(c)) { Flush(); continue; }
                if (cur.Length == 0) start = t.Start;
                cur.Append(c);
                end = t.End;
            }
        }
        Flush();
        return words;
    }
}
