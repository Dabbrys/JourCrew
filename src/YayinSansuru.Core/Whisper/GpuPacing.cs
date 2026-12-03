namespace YayinSansuru.Core.Whisper;

/// <summary>
/// Whisper ekran kartını sürekli meşgul etmesin: pencere işlemi adımın en fazla %75'i kadar sürsün.
/// Yoksa oyun ve Yayın Görüntüsü çizimi ekran kartı sırası bekler, yayın fps'i oynar.
/// </summary>
public static class GpuPacing
{
    public const double MaxDuty = 0.75, MaxStepSec = 1.0;

    /// <param name="baseStep">İstenen en kısa adım (sn).</param>
    /// <param name="procSec">Bir pencerenin ortalama işlem süresi (sn).</param>
    public static double StepSeconds(double baseStep, double procSec) =>
        Math.Clamp(procSec / MaxDuty, baseStep, Math.Max(baseStep, MaxStepSec));
}
