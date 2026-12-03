using System.Text.RegularExpressions;

namespace JourCensored.Core.Words;

/// <summary>
/// Yasaklı kelime listesi. İki tür kayıt vardır:
/// <c>kelime</c> yalnızca tam eşleşir, <c>kelime*</c> bu kökle başlayan her kelimeyle
/// (ek almış halleri dahil) eşleşir. <c>#</c> ile başlayan satırlar yorumdur.
/// </summary>
public sealed partial class WordList
{
    private readonly HashSet<string> _exact = new(StringComparer.Ordinal);
    private readonly List<string> _prefixes = new();

    [GeneratedRegex(@"[^\p{L}\p{Nd}_]+")]
    private static partial Regex NonWord();

    /// <summary>Türkçe kurallarına göre küçült ve noktalama işaretlerini at.</summary>
    public static string Normalize(string word) =>
        NonWord().Replace(word.Replace('I', 'ı').Replace('İ', 'i').ToLowerInvariant(), "");

    private readonly HashSet<string> _allowExact = new(StringComparer.Ordinal);
    private readonly List<string> _allowPrefixes = new();

    /// <param name="allow">
    /// İzin verilen kelimeler (aynı sözdizimi): bunlarla eşleşen kelime yasaklı listeye takılsa da
    /// bip'lenmez. Ör. yasak <c>göt*</c> + izin <c>götür*</c>: "götten" bip, "götürdü" değil.
    /// </param>
    public WordList(IEnumerable<string> lines, IEnumerable<string>? allow = null)
    {
        Parse(lines, _exact, _prefixes);
        if (allow is not null) Parse(allow, _allowExact, _allowPrefixes);
    }

    private static void Parse(IEnumerable<string> lines, HashSet<string> exact, List<string> prefixes)
    {
        foreach (var line in lines)
        {
            var raw = line.Trim().TrimStart('﻿');
            if (raw.Length == 0 || raw.StartsWith('#')) continue;
            if (raw.EndsWith('*'))
            {
                var stem = Normalize(raw[..^1]);
                if (stem.Length > 0) prefixes.Add(stem);
            }
            else
            {
                var w = Normalize(raw);
                if (w.Length > 0) exact.Add(w);
            }
        }
    }

    public static WordList FromFile(string path) => new(File.ReadAllLines(path));

    /// <summary>Yasaklı + izinli dosyası; izinli dosya yoksa boş sayılır.</summary>
    public static WordList FromFiles(string wordsPath, string allowPath) =>
        new(File.ReadAllLines(wordsPath), File.Exists(allowPath) ? File.ReadAllLines(allowPath) : null);

    /// <summary>İzin verilen kayıt sayısı.</summary>
    public int AllowCount => _allowExact.Count + _allowPrefixes.Count;

    public int Count => _exact.Count + _prefixes.Count;

    public bool Matches(string word)
    {
        var w = Normalize(word);
        if (w.Length == 0) return false;
        if (_allowExact.Contains(w) || _allowPrefixes.Any(p => w.StartsWith(p, StringComparison.Ordinal))) return false;
        return _exact.Contains(w) || _prefixes.Any(p => w.StartsWith(p, StringComparison.Ordinal));
    }

    /// <summary>
    /// <paramref name="i"/>'inci kelimeden başlayan eşleşmenin kelime sayısı: 1 (kelime listede),
    /// 2 (kelime tek başına değil ama sonrakiyle birleşince listede; Whisper bazen "kal tak" diye
    /// böler) veya 0. Tek kelime eşleşmesi önceliklidir.
    /// </summary>
    public int MatchLength(IReadOnlyList<string> words, int i)
    {
        if (Matches(words[i])) return 1;
        if (i + 1 < words.Count && Matches(words[i] + words[i + 1])) return 2;
        return 0;
    }

    /// <summary>
    /// Vosk'un yalnızca bu kelimeleri araması için gramer listesi üretir.
    /// <paramref name="vocab"/> modelin sözlüğüdür (bilinmiyorsa null).
    /// </summary>
    public (List<string> Words, List<string> Missing) Grammar(ISet<string>? vocab)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var w in _exact.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (vocab is null || vocab.Contains(w)) words.Add(w);
            else missing.Add(w);
        }
        foreach (var p in _prefixes)
        {
            if (vocab is null) { words.Add(p); continue; }
            var found = vocab.Where(v => v.StartsWith(p, StringComparison.Ordinal)).ToList();
            if (found.Count > 0) words.UnionWith(found);
            else missing.Add(p + "*");
        }
        return (words.OrderBy(x => x, StringComparer.Ordinal).ToList(), missing);
    }

    /// <summary>Modelin sözlüğünü (graph/words.txt) oku; yoksa null.</summary>
    public static HashSet<string>? LoadModelVocab(string modelPath)
    {
        foreach (var rel in new[] { Path.Combine("graph", "words.txt"), "words.txt" })
        {
            var path = Path.Combine(modelPath, rel);
            if (!File.Exists(path)) continue;
            var vocab = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in File.ReadLines(path))
            {
                var first = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (first is not null && !first.StartsWith('<') && !first.StartsWith('#')) vocab.Add(first);
            }
            return vocab;
        }
        // Eski modeller (ör. vosk-model-small-tr-0.3): sözlük Gr.fst/HCLG.fst içinde gömülü.
        foreach (var rel in new[] { "Gr.fst", Path.Combine("graph", "Gr.fst"), "HCLG.fst", Path.Combine("graph", "HCLG.fst") })
        {
            var path = Path.Combine(modelPath, rel);
            if (!File.Exists(path)) continue;
            var syms = FstSymbols.Read(path);
            if (syms is null) continue;
            syms.RemoveWhere(w => w.StartsWith('<') || w.StartsWith('#'));
            return syms;
        }
        return null;
    }
}
