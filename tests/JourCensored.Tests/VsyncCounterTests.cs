using JourCensored.Core;

namespace JourCensored.Tests;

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
    public void ResetDropsBaseline()
    {
        var c = new VsyncCounter();
        c.Sample(100, 500, 0, F);
        c.Reset(); // ör. istatistik kesintisi (DISJOINT)
        c.Sample(9000, 9000, F, F);
        Assert.Equal(0, c.MonitorHz);
    }
}
