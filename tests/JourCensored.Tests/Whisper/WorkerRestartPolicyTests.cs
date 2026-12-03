namespace JourCensored.Tests.Whisper;

public class WorkerRestartPolicyTests
{
    private static readonly TimeSpan Min = TimeSpan.FromMinutes(1);

    [Fact]
    public void FirstGpuCrashRetriesOnGpu()
    {
        var p = new WorkerRestartPolicy();
        Assert.Equal(new WorkerRestartPolicy.Decision(true, true), p.OnCrash(wasGpu: true, now: TimeSpan.Zero));
    }

    [Fact]
    public void SecondGpuCrashWithinWindowFallsBackToCpuAndStaysThere()
    {
        var p = new WorkerRestartPolicy();
        p.OnCrash(true, TimeSpan.Zero);
        Assert.Equal(new WorkerRestartPolicy.Decision(true, false), p.OnCrash(true, 3 * Min));
        Assert.Equal(new WorkerRestartPolicy.Decision(true, false), p.OnCrash(false, 4 * Min));
    }

    [Fact]
    public void GpuCrashesFarApartKeepGpu()
    {
        var p = new WorkerRestartPolicy();
        p.OnCrash(true, TimeSpan.Zero);
        Assert.Equal(new WorkerRestartPolicy.Decision(true, true), p.OnCrash(true, 30 * Min));
    }

    [Fact]
    public void GivesUpAfterFiveCrashesInWindow()
    {
        var p = new WorkerRestartPolicy();
        for (int i = 0; i < 4; i++) Assert.True(p.OnCrash(false, i * Min).Restart);
        Assert.False(p.OnCrash(false, 5 * Min).Restart);
    }

    [Fact]
    public void OldCrashesExpire()
    {
        var p = new WorkerRestartPolicy();
        for (int i = 0; i < 4; i++) p.OnCrash(false, i * Min);
        Assert.True(p.OnCrash(false, 40 * Min).Restart);
    }
}
