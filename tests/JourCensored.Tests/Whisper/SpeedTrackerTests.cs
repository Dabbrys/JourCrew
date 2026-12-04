namespace JourCensored.Tests.Whisper;

public class SpeedTrackerTests
{
    private static double? Feed(SpeedTracker t, params double[] secs)
    {
        double? last = null;
        foreach (var s in secs) last = t.Add(s) ?? last;
        return last;
    }

    [Fact]
    public void WarmupIgnored_FirstReportAfterFiveWindows()
    {
        var t = new SpeedTracker();
        Assert.Null(t.Add(9)); // ısınma
        Assert.Null(t.Add(9)); // ısınma
        for (int i = 0; i < 4; i++) Assert.Null(t.Add(0.6));
        Assert.Equal(0.6, t.Add(0.6)!.Value, 3);
    }

    [Fact]
    public void SingleSpike_DoesNotMoveReport()
    {
        var t = new SpeedTracker();
        Feed(t, 1, 1, 0.6, 0.6, 0.6, 0.6, 0.6);
        Assert.Null(Feed(t, 5.0, 0.6, 0.6)); // 4,9 sn'lik tek takılma öneriyi uçurmasın
    }

    [Fact]
    public void SmallDrift_NotReported_BigChangeReported()
    {
        var t = new SpeedTracker();
        Feed(t, 1, 1, 0.6, 0.6, 0.6, 0.6, 0.6);
        Assert.Null(Feed(t, 0.65, 0.65, 0.65, 0.65, 0.65));
        var r = Feed(t, Enumerable.Repeat(1.5, 15).ToArray());
        Assert.Equal(1.5, r!.Value, 3); // kalıcı yavaşlama bildirilir
    }

    [Fact]
    public void CloudTracker_ReportsAfterThreeWindows()
    {
        var t = new SpeedTracker(warmup: 1, minSamples: 2); // EVREN: yalnız ilk istek (TLS) ısınma
        Assert.Null(t.Add(2.0));
        Assert.Null(t.Add(0.7));
        Assert.Equal(0.75, t.Add(0.8)!.Value, 3);
    }
}
