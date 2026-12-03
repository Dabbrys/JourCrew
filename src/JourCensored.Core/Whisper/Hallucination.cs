namespace JourCensored.Core.Whisper;

/// <summary>
/// Whisper sessizlikte eğitim verisindeki altyazı imzalarını uydurur ("Çeviri ve Altyazı M.K.").
/// "M K" kısaltması yasaklı listede olduğundan yayında boşuna bip çalıyordu: "Altyazı"dan sonra gelen
/// 1-2 harflik baş harfler yok sayılır ("Altyazı" kelimesinin kendisi de).
/// </summary>
public static class Hallucination
{
    /// <summary>Her kelime için: tutulacak mı.</summary>
    public static bool[] KeepMask(IReadOnlyList<string> words)
    {
        var keep = Enumerable.Repeat(true, words.Count).ToArray();
        for (int i = 0; i < words.Count; i++)
        {
            if (!Letters(words[i]).Equals("altyazı", StringComparison.Ordinal)) continue;
            int j = i + 1, letters = 0;
            while (j < words.Count && Letters(words[j]) is { Length: >= 1 and <= 2 } init && letters + init.Length <= 2)
            {
                letters += init.Length;
                j++;
            }
            if (letters == 0) continue;
            for (int k = i; k < j; k++) keep[k] = false;
            i = j - 1;
        }
        return keep;
    }

    private static string Letters(string w) =>
        new string(w.Where(char.IsLetter).ToArray()).ToLower(new System.Globalization.CultureInfo("tr-TR"));
}
