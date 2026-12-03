namespace JourCensored.Tests.Video;

public class VsyncCounterTests
{
    private const long F = 1_000_000; // sahte saat: 1 tık = 1 µs

    [Fact]
    public void FirstSampleOnlySetsBaseline()
    {
        var c = new VsyncCounter();
        c.Sample(presentCount: 100, syncRefreshCount: 500, qpc: 0, freq: F);
        Assert.Equal(0, c.MonitorHz);
        Assert.Equal(0, c.MissedPerSecond);
    }

    [Fact]
    public void EveryRefreshPresentedMeansNoMisses()
    {
        var c = new VsyncCounter();
        c.Sample(100, 500, 0, F);
        c.Sample(160, 560, F, F);
        Assert.Equal(60, c.MonitorHz, 3);
        Assert.Equal(0, c.MissedPerSecond, 3);
    }

    [Fact]
    public void RefreshesWithoutNewPresentAreMissed()
    {
        var c = new VsyncCounter();
        c.Sample(100, 500, 0, F);
        c.Sample(145, 560, F, F); // 60 yenileme, 45 yeni kare: 15 kaçtı
        Assert.Equal(15, c.MissedPerSecond, 3);
    }

    [Fact]
    public void CountersWrapAround()
    {
        var c = new VsyncCounter();
        c.Sample(uint.MaxValue - 9, uint.MaxValue - 9, 0, F);
        c.Sample(50, 50, F, F);
        Assert.Equal(60, c.MonitorHz, 3);
        Assert.Equal(0, c.MissedPerSecond, 3);
    }

    [Fact]
    public void EveryNthRefreshPresentedMeansNoMisses()
    {
        var c = new VsyncCounter();
        c.Sample(100, 500, 0, F, syncInterval: 4);
        c.Sample(160, 740, F, F, syncInterval: 4); // 240 Hz, her 4 yenilemede bir kare: 60 fps, eksiksiz
        Assert.Equal(240, c.MonitorHz, 3);
        Assert.Equal(0, c.MissedPerSecond, 3);
        c.Sample(210, 980, 2 * F, F, syncInterval: 4); // 60 bekleniyordu, 50 geldi
        Assert.Equal(10, c.MissedPerSecond, 3);
    }

    [Theory]
    [InlineData(240, 60, 4)]
    [InlineData(218, 60, 3)]
    [InlineData(144, 60, 2)]
    [InlineData(165, 60, 2)]
    [InlineData(60, 60, 1)]
    [InlineData(75, 60, 1)]
    [InlineData(240, 30, 4)] // en fazla 4 (DXGI sınırı)
    [InlineData(0, 60, 1)]   // henüz ölçülmedi
    public void SyncInterval_DrawsAtLeastSourceFps(double hz, int fps, int expected) =>
        Assert.Equal(expected, VsyncCounter.SyncInterval(hz, fps));

    [Fact]
    public void ResetDropsBaseline()
    {
        var c = new VsyncCounter();
        c.Sample(100, 500, 0, F);
        c.Reset(); // ör. istatistik kesintisi (DISJOINT)
        c.Sample(9000, 9000, F, F);
        Assert.Equal(0, c.MonitorHz);
    }
}
