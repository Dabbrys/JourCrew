namespace JourCensored.Tests.Video;

public class StallBackoffTests
{
    [Fact]
    public void FirstStallRestartsAtOnce()
    {
        Assert.True(new StallBackoff().ShouldRestart(0));
    }

    [Fact]
    public void RepeatedStallsWaitLongerUpToMax()
    {
        var b = new StallBackoff();
        double t = 0;
        var waits = new List<double>();
        for (int i = 0; i < 7; i++)
        {
            Assert.True(b.ShouldRestart(t));
            b.Restarted(t);
            waits.Add(b.WaitSec);
            Assert.False(b.ShouldRestart(t + b.WaitSec - 0.1)); // erken: oyunu yine takıltma
            t += b.WaitSec;
        }
        Assert.Equal(new double[] { 5, 10, 20, 40, 60, 60, 60 }, waits);
    }

    [Fact]
    public void QuietPeriodResetsToFirstWait()
    {
        var b = new StallBackoff();
        b.Restarted(0);
        b.Restarted(5);
        b.Restarted(15);
        Assert.True(b.ShouldRestart(15 + StallBackoff.ForgetSec + 1));
        b.Restarted(200);
        Assert.Equal(StallBackoff.FirstSec, b.WaitSec);
    }

    [Fact]
    public void StreakCountsRestartsInARow()
    {
        var b = new StallBackoff();
        b.Restarted(0);
        b.Restarted(5);
        Assert.Equal(2, b.Streak);
        b.ShouldRestart(5 + StallBackoff.ForgetSec + 1);
        Assert.Equal(0, b.Streak);
    }
}
