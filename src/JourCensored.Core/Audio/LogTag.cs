namespace JourCensored.Core.Audio;

/// <summary>
/// İkinci tanıyıcının (hoparlör sesi) kayıt satırlarını etiketler. Arayüzün baktığı başlar
/// (<c>UYARI:</c>, <c>HATA:</c>, <c>Duyulan</c>, baştaki boşluk) yerinde kalır: renk ve süzme bozulmasın.
/// </summary>
public static class LogTag
{
    private static readonly string[] Prefixes = { "UYARI: ", "HATA: ", "Duyulan " };

    public static string Insert(string msg, string tag)
    {
        foreach (var p in Prefixes)
            if (msg.StartsWith(p, StringComparison.Ordinal)) return p + tag + " " + msg[p.Length..];
        int lead = msg.Length - msg.TrimStart(' ').Length;
        return msg[..lead] + tag + " " + msg[lead..];
    }
}
