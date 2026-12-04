namespace JourCensored.Core.Whisper;

/// <summary>
/// Whisper'ın ekran kartını oyunla paylaşması. Pencereler arka arkaya işlenirse kart hiç boşta
/// kalmaz ve oyunun fps'i düşer (kullanıcıda large-v3-turbo 598 ms, adım 0,4 sn: kart %100 doluydu).
/// </summary>
public static class WhisperPacing
{
    /// <summary>Whisper'ın kartı en fazla bu oranda meşgul etmesi hedeflenir; kalanı oyunundur.</summary>
    public const double GpuDuty = 0.5;

    /// <summary>
    /// Adımın üst sınırı. 4 sn'lik pencerede 2 sn adımla her an en az 2 pencerede görülür. Eski 1,2 sn
    /// sınırı yavaş kartta (AMD'de ~1000 ms) Whisper'ı kartın %83'ünde tutuyor, oyunu düşürüyordu.
    /// </summary>
    public const double MaxGpuStepSeconds = 2.0;

    /// <summary>Ölçülen pencere işlem süresine göre ekran kartında pencere adımı (sn).</summary>
    public static double GpuStepSeconds(double procSeconds) => Math.Clamp(procSeconds / GpuDuty, 0.4, MaxGpuStepSeconds);

    /// <summary>Whisper'ın kartı gerçekte meşgul ettiği oran.</summary>
    public static double Duty(double procSeconds, double stepSeconds) => Math.Min(1, procSeconds / stepSeconds);
}
