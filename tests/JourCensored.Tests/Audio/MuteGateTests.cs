namespace JourCensored.Tests.Audio;

public class MuteGateTests
{
    // I1: Susturma açıldığında, susturulmuşken söylenenler yayına çıkmamalı.
    [Fact]
    public void MuteGate_SilencesEverythingCapturedWhileMuted()
    {
        var g = new MuteGate();
        g.Mute(outputHead: 100);          // o an çalınan yerden itibaren sessiz
        Assert.True(g.Muted);
        g.Unmute(captureIndex: 300);      // basıldığı ana kadar yakalanan her şey sessiz
        Assert.False(g.Muted);
        var block = Enumerable.Repeat(1f, 400).ToArray();
        g.Apply(block, start: 0, real: 400);
        Assert.All(block[..100], x => Assert.Equal(1f, x));
        Assert.All(block[100..300], x => Assert.Equal(0f, x));
        Assert.All(block[300..], x => Assert.Equal(1f, x));
    }

    [Fact]
    public void MuteGate_OpenIntervalSilencesWhileMuted()
    {
        var g = new MuteGate();
        g.Mute(50);
        var block = Enumerable.Repeat(1f, 100).ToArray();
        g.Apply(block, 1000, 100);
        Assert.All(block, x => Assert.Equal(0f, x));
    }
}
