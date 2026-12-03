namespace JourCensored.Core.Whisper;

/// <summary>
/// Whisper'ın ekran kartını oyunla paylaşması. Pencereler arka arkaya işlenirse kart hiç boşta
/// kalmaz ve oyunun fps'i düşer (kullanıcıda large-v3-turbo 598 ms, adım 0,4 sn: kart %100 doluydu).
/// </summary>
public static class WhisperPacing
{
    /// <summary>Whisper'ın kartı en fazla bu oranda meşgul etmesi hedeflenir; kalanı oyunundur.</summary>
    public const double GpuDuty = 0.6;

    /// <summary>
    /// Ölçülen pencere işlem süresine göre ekran kartında pencere adımı (sn). 4 sn'lik pencerede
    /// 1,2 sn adımla bile her an en az 3 pencerede görülür; kaçırma riski artmaz, gecikme biraz artar.
    /// </summary>
    public static double GpuStepSeconds(double procSeconds) => Math.Clamp(procSeconds / GpuDuty, 0.4, 1.2);
}
