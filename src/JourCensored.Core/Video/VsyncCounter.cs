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

    public void Sample(uint presentCount, uint syncRefreshCount, long qpc, long freq)
    {
        if (_has && qpc > _qpc)
        {
            double sec = (qpc - _qpc) / (double)freq;
            uint refreshes = unchecked(syncRefreshCount - _refresh);
            uint presents = unchecked(presentCount - _present);
            MonitorHz = refreshes / sec;
            MissedPerSecond = refreshes > presents ? (refreshes - presents) / sec : 0;
        }
        (_has, _present, _refresh, _qpc) = (true, presentCount, syncRefreshCount, qpc);
    }

    public void Reset() => _has = false;
}
