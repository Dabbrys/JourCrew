namespace JourCensored.Core.Video;

/// <summary>Görüntü gecikmesi halkasının ekran kartı belleğine sığıp sığmadığı.</summary>
public static class VideoBudget
{
    /// <summary>
    /// Halka, ekran kartı belleğinin %70'inden fazlasını isterse (oyun ve Whisper da bellek kullanır)
    /// uyarı metni; sığıyorsa veya bellek bilinmiyorsa null.
    /// </summary>
    public static string? CheckVram(long needBytes, long dedicatedBytes)
    {
        if (dedicatedBytes <= 0 || needBytes <= dedicatedBytes * 0.7) return null;
        return $"Görüntü gecikmesi ~{needBytes / 1048576} MB ekran kartı belleği istiyor, kartta {dedicatedBytes / 1048576} MB var. " +
               "Görüntü sekmesinden FPS'i (ör. 30) veya çözünürlüğü (720p) düşürün ya da gecikmeyi azaltın; yoksa görüntü takılır veya donar.";
    }
}
