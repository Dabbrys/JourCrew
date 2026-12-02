using YayinSansuru.Core.Whisper;

namespace YayinSansuru.Tests;

public class WhisperCoreTests
{
    const int Rate = 1000; // testte küçük hız yeterli

    static float[] Tone(int n, float amp = 0.3f) => Enumerable.Range(0, n).Select(i => (i % 2 == 0 ? amp : -amp)).ToArray();

    [Fact]
    public void SlidingWindow_TakeReturnsLatestOnly()
    {
        var w = new SlidingWindow(Rate, windowSec: 3);
        w.Push(Tone(10_000));                          // 10 sn birikti (işlemci geride kaldı)
        Assert.True(w.TryTake(500, out var win, out long start));
        Assert.Equal(3000, win.Length);
        Assert.Equal(7000, start);                     // eski pencereler atlandı, en yenisi
        Assert.False(w.TryTake(500, out _, out _));    // yeni ses yok
    }

    [Fact]
    public void SlidingWindow_NeedsNewSamples()
    {
        var w = new SlidingWindow(Rate, 3);
        w.Push(Tone(3000));
        Assert.True(w.TryTake(400, out _, out _));
        w.Push(Tone(300));
        Assert.False(w.TryTake(400, out _, out _));
        w.Push(Tone(100));
        Assert.True(w.TryTake(400, out _, out long start));
        Assert.Equal(400, start);
    }

    [Fact]
    public void SlidingWindow_ShortStartUsesWhatExists()
    {
        var w = new SlidingWindow(Rate, 3);
        w.Push(Tone(1000));
        Assert.True(w.TryTake(400, out var win, out long start));
        Assert.Equal(1000, win.Length);
        Assert.Equal(0, start);
    }

    [Fact]
    public void SlidingWindow_SkipsSilentWindow()
    {
        var w = new SlidingWindow(Rate, 3, silenceRms: 0.01);
        w.Push(new float[3000]);
        Assert.False(w.TryTake(400, out _, out _));    // sessiz: işlenmez
        w.Push(Tone(500));
        Assert.True(w.TryTake(400, out _, out _));     // ses geldi
    }

    static TimedToken T(string text, double s, double e) => new(text, s, e);

    [Fact]
    public void TokenWords_JoinsSubwordsAndPunctuation()
    {
        var words = TokenWords.Join(new[]
        {
            T("[_BEG_]", 0, 0), T(" sik", 0.5, 0.7), T("tir", 0.7, 0.9), T(",", 0.9, 0.95),
            T(" git", 1.0, 1.2), T(".", 1.2, 1.3), T("[_TT_150]", 1.3, 1.3),
        }, windowSec: 3);
        Assert.Equal(new[] { "siktir", "git" }, words.Select(w => w.Text));
        Assert.Equal(0.5, words[0].Start);
        Assert.Equal(0.9, words[0].End);
    }

    [Fact]
    public void TokenWords_DropsWordsTouchingEdges()
    {
        var words = TokenWords.Join(new[]
        {
            T(" tir", 0.0, 0.2),     // pencerenin başında kesik
            T(" orta", 1.0, 1.3),
            T(" sik", 2.85, 3.0),    // pencerenin sonunda kesik
        }, windowSec: 3, edge: 0.1);
        Assert.Equal(new[] { "orta" }, words.Select(w => w.Text));
    }

    [Fact]
    public void TokenWords_SplitsOnInnerPunctuationAndKeepsApostrophe()
    {
        var words = TokenWords.Join(new[] { T(" amk", 0.5, 0.7), T("...", 0.7, 0.8), T(" Ali'nin", 1.0, 1.4) }, 3);
        Assert.Equal(new[] { "amk", "Ali'nin" }, words.Select(w => w.Text));
    }

    [Fact]
    public void TokenWords_FromPointsEndsAtNextToken()
    {
        // DTW her token için tek zaman verir; bitiş = sonraki token'ın zamanı
        var tokens = TokenWords.FromPoints(new[] { ("[_BEG_]", 0.0), (" sik", 2.52), ("tir", 2.70), (".", 2.92) }, windowSec: 3);
        Assert.Equal(new[] { (" sik", 2.52, 2.70), ("tir", 2.70, 2.92), (".", 2.92, 3.0) },
                     tokens.Select(t => (t.Text, t.Start, t.End)));
        var words = TokenWords.Join(TokenWords.FromPoints(new[] { (" yar", 1.32), ("ak", 1.66), (" gibi", 1.90), (".", 2.72) }, 3), 3);
        Assert.Equal(new[] { ("yarak", 1.32, 1.90), ("gibi", 1.90, 2.72) }, words.Select(w => (w.Text, w.Start, w.End)));
    }

    [Fact]
    public void LatencyBudget_RecommendsDelayFromMeasuredSpeed()
    {
        // İşlemci, base: adım 500 ms, işlem 500 ms. Denemede kelime başından tespite 2,26 sn geçti.
        Assert.Equal(2600, LatencyBudget.RecommendedDelayMs(stepMs: 500, procMs: 500));
        // İşlem adımdan uzunsa pencere aralığını işlem süresi belirler.
        Assert.Equal(4400, LatencyBudget.RecommendedDelayMs(stepMs: 500, procMs: 1067)); // 4301 -> 4400
        // Ekran kartı tahmini: adım 400, işlem 150 -> 100'e yuvarlanır.
        Assert.Equal(2100, LatencyBudget.RecommendedDelayMs(stepMs: 400, procMs: 150));
    }

    [Fact]
    public void HitDeduper_MergesOverlappingSameWord()
    {
        var d = new HitDeduper();
        Assert.True(d.IsNew("siktir", 10.00, 10.40));
        Assert.False(d.IsNew("siktir", 10.05, 10.42));  // sonraki pencere aynı kelime
        Assert.False(d.IsNew("siktir", 10.10, 10.35));
        Assert.True(d.IsNew("siktir", 12.00, 12.40));   // ayrı söyleyiş
    }

    [Fact]
    public void HitDeduper_DifferentWordsAreNew()
    {
        var d = new HitDeduper();
        Assert.True(d.IsNew("siktir", 10.0, 10.4));
        Assert.True(d.IsNew("git", 10.4, 10.6));
    }
}
