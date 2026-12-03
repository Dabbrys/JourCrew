namespace JourCensored.Core.Video;

/// <summary>"monitor:&lt;ad&gt;" hedefini ekran listesinde bulur.</summary>
public static class MonitorTarget
{
    /// <summary>
    /// Önce aygıt adı (ör. <c>\\.\DISPLAY1</c>; açılıştan açılışa sabit), eski biçim için sıra numarası.
    /// Bulunamazsa -1.
    /// </summary>
    public static int Resolve(IReadOnlyList<string> deviceNames, string target)
    {
        for (int i = 0; i < deviceNames.Count; i++)
            if (string.Equals(deviceNames[i], target, StringComparison.OrdinalIgnoreCase)) return i;
        return int.TryParse(target, out int idx) && idx >= 0 && idx < deviceNames.Count ? idx : -1;
    }
}
