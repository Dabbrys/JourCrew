namespace JourCensored.Core.Words;

/// <summary>
/// Hazır Türkçe küfür listesi ("Hazır Türkçe küfür listesini ekle" düğmesi).
/// Masum kelimelerle çakışan kökler yıldızla değil tek tek biçimleriyle yazılır:
/// <c>göt*</c> götür'ü, <c>sik*</c> sikke'yi, <c>am*</c> ama'yı, <c>anan*</c> ananas'ı yakalardı.
/// </summary>
public static class DefaultProfanity
{
    public const string Header = "# Hazır Türkçe küfür listesi (Jour Censored)";

    public static IReadOnlyList<string> Entries { get; } = new[]
    {
        // am-
        "amk", "amq", "aq", "mk", "amına*", "amını*", "amcık*", "amcik*",
        // sik- (sikke, siklet, sıkıntı yakalanmasın diye tek tek)
        "sik", "siktir*", "sikti*", "siker*", "sikeyim*", "sikeceğim*", "sikec*", "sikic*", "siktiğim*",
        "sikiyim*", "sikiyor*", "sikmiş*", "sikmek*", "sikik*", "sikiğ*", "sikiş*", "sikim*", "sikimi*",
        "sikime*", "sikimden*", "hassiktir*",
        "amın",
        // Ünlüyle başlayan ekte k → ğ olur (yarrak → yarrağı); ğ'li kökler de yazılır.
        "yarrağ*", "yarağ*", "dalyarağ*", "amcığ*", "taşağ*", "taşşağ*", "yavşağ*", "kaltağ*", "sürtüğ*",
        // göt- (götür yakalanmasın diye tek tek)
        "göt", "götü", "götün", "götüne", "götünü", "götünden", "götte", "götten",
        "götler*", "götveren*", "götlek*", "götoş*",
        // diğerleri
        "orospu*", "oç", "piç*", "yarrak*", "yarak*", "dalyarak*", "dallama*",
        "ibne*", "pezevenk*", "kahpe*", "kaltak*", "puşt*", "şerefsiz*", "gavat*",
        "yavşak*", "sürtük*", "fahişe*", "kevaşe*", "taşak*", "taşşak*",
        // Whisper'ın sık yazım farkları (ş/ç/ğ'siz veya sesçe): yalnızca masum kelimeyle çakışmayanlar
        "orosbu*", "pezeveng*", "fahise*", "serefsiz*", "pic",
    };

    private static string Key(string entry)
    {
        var e = entry.Trim();
        bool star = e.EndsWith('*');
        return WordList.Normalize(star ? e[..^1] : e) + (star ? "*" : "");
    }

    /// <summary>
    /// Hazır listeyi mevcut metnin sonuna ekler; zaten olan kayıtlar (büyük/küçük harf,
    /// Türkçe İ/I farkı gözetmeden) atlanır. Kullanıcının satırlarına dokunulmaz.
    /// </summary>
    public static string MergeInto(string existingText, out int added)
    {
        var existing = existingText.Split('\n')
            .Select(l => l.Trim().TrimStart('﻿'))
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(Key)
            .ToHashSet(StringComparer.Ordinal);
        var missing = Entries.Where(e => !existing.Contains(Key(e))).ToList();
        added = missing.Count;
        if (added == 0) return existingText;
        string nl = existingText.Contains("\r\n") ? "\r\n" : "\n";
        var sb = new System.Text.StringBuilder(existingText);
        if (sb.Length > 0 && !existingText.EndsWith('\n')) sb.Append(nl);
        if (!existingText.Contains(Header)) sb.Append(Header).Append(nl);
        foreach (var e in missing) sb.Append(e).Append(nl);
        return sb.ToString();
    }
}
