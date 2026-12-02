namespace YayinSansuru.Core.Whisper;

public enum WatchdogAction { None, Mute, Unmute }

/// <summary>
/// Konuşma tanıma geride kalırsa (ekran kartı takıldı, sürücü sıfırlandı, işlemci yetişmiyor) küfür
/// yayına çıkmadan yakalanamaz. Bu durumda mikrofonu geçici olarak susturur; yetişince açar.
/// Sınır: gecikme − 0,6 sn (en az 0,5 sn). Açmak için geri kalmanın sınırın yarısına inmesi gerekir
/// (eşikte titreşmesin).
/// </summary>
public sealed class SafetyWatchdog
{
    public bool Muted { get; private set; }

    public static double Limit(double delaySec) => Math.Max(0.5, delaySec - 0.6);

    public WatchdogAction Update(double backlogSec, double delaySec)
    {
        double limit = Limit(delaySec);
        if (!Muted && backlogSec > limit)
        {
            Muted = true;
            return WatchdogAction.Mute;
        }
        if (Muted && backlogSec < limit * 0.5)
        {
            Muted = false;
            return WatchdogAction.Unmute;
        }
        return WatchdogAction.None;
    }
}
