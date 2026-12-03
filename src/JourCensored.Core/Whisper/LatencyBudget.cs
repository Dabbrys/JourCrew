namespace JourCensored.Core.Whisper;

/// <summary>Whisper'ın ölçülen hızına göre gereken en düşük ses/görüntü gecikmesi.</summary>
public static class LatencyBudget
{
    /// <summary>
    /// Bir kelimenin BAŞI yayına çıkmadan yakalanması için gecikme:
    /// kelime süresi (0,8 sn) + kenar payı (0,1 sn) + iki pencere aralığı (bir pencerede yanlış
    /// duyulursa sonrakinde yakalanır) + işlem süresi + 0,2 sn güvenlik. 100 ms'ye yukarı yuvarlanır.
    /// Pencere aralığı, adım ile işlem süresinden büyük olanıdır.
    /// </summary>
    public static int RecommendedDelayMs(double stepMs, double procMs)
    {
        double spacing = Math.Max(stepMs, procMs);
        double ms = 800 + 100 + 2 * spacing + procMs + 200;
        return (int)(Math.Ceiling(ms / 100) * 100);
    }
}
