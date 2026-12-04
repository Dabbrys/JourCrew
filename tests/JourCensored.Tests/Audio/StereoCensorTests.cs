namespace JourCensored.Tests.Audio;

public class StereoCensorTests
{
    [Fact]
    public void ApplyStereo_ReplacesBothChannelsOnlyInsideInterval()
    {
        var c = new Censor(1000, padMs: 0, fadeMs: 1, mode: CensorMode.Silence);
        c.AddSamples(10, 20); // kare indeksi
        var st = Enumerable.Repeat(0.5f, 60).ToArray(); // 30 kare, sol/sağ
        int n = c.ApplyStereo(st, start: 0, realFrames: 30);
        Assert.Equal(9, n); // ilk kare yumuşak geçişin sıfır noktası
        Assert.Equal(0.5f, st[2 * 9], 3);
        Assert.Equal(0.5f, st[2 * 9 + 1], 3);
        Assert.Equal(0f, st[2 * 15], 3);
        Assert.Equal(0f, st[2 * 15 + 1], 3);
        Assert.Equal(0.5f, st[2 * 25 + 1], 3);
    }

    [Fact]
    public void ApplyStereo_UsesFrameIndexWithOffset()
    {
        var c = new Censor(1000, padMs: 0, fadeMs: 1, mode: CensorMode.Silence);
        c.AddSamples(105, 110);
        var st = Enumerable.Repeat(1f, 20).ToArray(); // kare 100..109
        c.ApplyStereo(st, start: 100, realFrames: 10);
        Assert.Equal(1f, st[2 * 4], 3);
        Assert.Equal(0f, st[2 * 7 + 1], 3);
    }
}
