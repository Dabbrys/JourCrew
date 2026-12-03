namespace JourCensored.Core.Video;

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
