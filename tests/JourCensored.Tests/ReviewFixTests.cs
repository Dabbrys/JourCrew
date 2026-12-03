using JourCensored.Core;

namespace JourCensored.Tests;

public class ReviewFixTests
{
    // C1: 100 ns tick -> Stopwatch tick dönüşümü uzun açık kalma süresinde taşmamalı.
    [Theory]
    [InlineData(10_000_000L)]
    [InlineData(3_000_000L)]
    [InlineData(2_441_406L)]
    public void TimeConv_NoOverflowAfter60DaysUptime(long freq)
    {
        long ticks = TimeSpan.FromDays(60).Ticks;
        long ts = TimeConv.ToStopwatchTicks(ticks, freq);
        Assert.True(ts > 0);
        Assert.Equal(60.0 * 86400, ts / (double)freq, 3);
    }

    // C2: Vosk'a giden gramer JSON'unda Türkçe harfler kaçırılmadan (\uXXXX olmadan) gitmeli.
    [Fact]
    public void GrammarJson_KeepsTurkishLettersLiteral()
    {
        var json = Grammar.ToJson(new[] { "şık", "göz", "ığdır" });
        Assert.Equal("[\"şık\",\"göz\",\"ığdır\",\"[unk]\"]", json);
    }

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

    // I5: Kayıtlı başlıkla birebir eşleşen pencere, başlığı onu içeren başka pencereye tercih edilmeli.
    [Fact]
    public void WindowMatch_PrefersExactTitle()
    {
        var titles = new[] { "VALORANT tracker – Google Chrome", "VALORANT" };
        Assert.Equal(1, WindowMatch.Find(titles, "VALORANT"));
        Assert.Equal(0, WindowMatch.Find(titles, "tracker"));
        Assert.Equal(-1, WindowMatch.Find(titles, "yok"));
    }

    // I6: Yarım/bozuk model klasörü hazır sayılmamalı.
    [Fact]
    public void ModelFiles_RequiresKeyFiles()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        Assert.False(ModelFiles.LooksValid(dir));
        Directory.CreateDirectory(Path.Combine(dir, "am"));
        File.WriteAllText(Path.Combine(dir, "am", "final.mdl"), "x");
        Assert.False(ModelFiles.LooksValid(dir));
        Directory.CreateDirectory(Path.Combine(dir, "graph"));
        Assert.True(ModelFiles.LooksValid(dir));
        Assert.False(ModelFiles.LooksValid(Path.Combine(dir, "yok")));
    }
}
