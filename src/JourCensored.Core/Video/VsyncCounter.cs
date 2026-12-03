namespace JourCensored.Core.Video;

/// <summary>
/// Swapchain kare istatistiklerinden (DXGI_FRAME_STATISTICS) monitör yenileme hızını ve
/// saniyede kaçırılan yenilemeyi hesaplar: yenileme oldu ama ekrana yeni kare gelmedi.
/// Sayaçlar 32 bit ve taşabilir; işaretsiz çıkarma bunu doğru sayar.
/// </summary>
public sealed class VsyncCounter
{
    private bool _has;
    private uint _present, _refresh;
    private long _qpc;

    public double MonitorHz { get; private set; }
    public double MissedPerSecond { get; private set; }

    /// <param name="syncInterval">Kaç yenilemede bir kare sunuluyor (<see cref="SyncInterval"/>).</param>
    public void Sample(uint presentCount, uint syncRefreshCount, long qpc, long freq, int syncInterval = 1)
    {
        if (_has && qpc > _qpc)
        {
            double sec = (qpc - _qpc) / (double)freq;
            uint refreshes = unchecked(syncRefreshCount - _refresh);
            uint presents = unchecked(presentCount - _present);
            double expected = refreshes / (double)Math.Max(1, syncInterval);
            MonitorHz = refreshes / sec;
            MissedPerSecond = expected > presents ? (expected - presents) / sec : 0;
        }
        (_has, _present, _refresh, _qpc) = (true, presentCount, syncRefreshCount, qpc);
    }

    public void Reset() => _has = false;

    /// <summary>
    /// Kaç yenilemede bir sunulmalı: kaynak fps'ten az olmamak üzere en seyrek (en fazla 4, DXGI sınırı).
    /// 240 Hz monitörde 60 fps kaynak için her yenilemede çizmek ekran kartına 4 kat boşuna iş
    /// yüklüyordu (ve bu iş en yüksek öncelikle, Whisper'ın ve oyunun önüne geçerek gidiyordu).
    /// Ölçüm henüz yoksa 1. Ölçülen Hz biraz oynar (239,6 gibi); küçük pay bunu yutar.
    /// </summary>
    public static int SyncInterval(double monitorHz, int fps) =>
        monitorHz <= 0 || fps <= 0 ? 1 : Math.Clamp((int)(monitorHz / fps + 0.05), 1, 4);
}
