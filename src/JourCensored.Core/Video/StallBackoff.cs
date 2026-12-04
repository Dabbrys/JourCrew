namespace JourCensored.Core.Video;

/// <summary>
/// Görüntü gelmeyince yakalamayı ne sıklıkla yeniden kuracağımız. Her yeniden kurma oyunun
/// sunum modunu değiştirip onu takıltır; yeniden kurmak işe yaramıyorsa (ör. oyun tam ekran,
/// görüntü yalnız arada geliyor) bekleme 5 → 10 → 20 → 40 → 60 sn'ye uzar. Bir süre sorun
/// olmazsa yeniden 5 sn'den başlar.
/// </summary>
public sealed class StallBackoff
{
    public const double FirstSec = 5, MaxSec = 60, ForgetSec = 120;
    private int _streak;
    private double _last = double.NegativeInfinity;

    /// <summary>Arka arkaya (arada uzun sorunsuz dönem olmadan) kaç kez yeniden kuruldu.</summary>
    public int Streak => _streak;

    /// <summary>Son yeniden kurmadan sonra beklenecek süre.</summary>
    public double WaitSec => Math.Min(FirstSec * Math.Pow(2, Math.Max(0, _streak - 1)), MaxSec);

    public bool ShouldRestart(double nowSec)
    {
        double gap = nowSec - _last;
        if (gap > ForgetSec) _streak = 0;
        return _streak == 0 || gap >= WaitSec;
    }

    public void Restarted(double nowSec)
    {
        _streak++;
        _last = nowSec;
    }
}
