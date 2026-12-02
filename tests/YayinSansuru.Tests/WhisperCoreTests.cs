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
    public void SlidingWindow_SilentWindowStillAdvancesProcessedEnd()
    {
        // Sessiz pencere atlansa da "işlendi" sayılmalı; yoksa sessizlik geride kalma sanılır.
        var w = new SlidingWindow(Rate, 3);
        w.Push(new float[3000]);
        Assert.False(w.TryTake(400, out _, out _));
        Assert.Equal(3000, w.LastTakenEnd);
    }

    [Fact]
    public void SlidingWindow_QuietShortWordInSilenceIsNotSkipped()
    {
        // Kısık mikrofon: 3 sn'lik pencerede 0,5 sn'lik sessiz konuşulan kelime. Pencere ortalaması
        // eşiğin altında kalır ama kelime atlanmamalı (küfür yayına çıkar).
        var w = new SlidingWindow(Rate, 3);
        var x = new float[3000];
        for (int i = 1200; i < 1700; i++) x[i] = (i % 2 == 0) ? 0.015f : -0.015f;
        w.Push(x);
        Assert.True(w.TryTake(400, out _, out _));
    }

    [Fact]
    public void SlidingWindow_NoiseFloorIsSilent()
    {
        var w = new SlidingWindow(Rate, 3);
        w.Push(Enumerable.Range(0, 3000).Select(i => (i % 2 == 0) ? 0.003f : -0.003f).ToArray());
        Assert.False(w.TryTake(400, out _, out _));
    }

    [Fact]
    public void SlidingWindow_SkipsSilentWindow()
    {
        var w = new SlidingWindow(Rate, 3);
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
    public void SafetyWatchdog_MutesWhenRecognitionFallsBehindAndRecovers()
    {
        // Gecikme 2 sn: tanıma 1,4 sn'den fazla geride kalırsa küfür yakalanamaz -> sustur.
        var w = new SafetyWatchdog();
        Assert.Equal(WatchdogAction.None, w.Update(backlogSec: 1.0, delaySec: 2.0));
        Assert.Equal(WatchdogAction.Mute, w.Update(1.5, 2.0));
        Assert.Equal(WatchdogAction.None, w.Update(1.2, 2.0));   // hâlâ susturulu, titreşmesin
        Assert.Equal(WatchdogAction.Unmute, w.Update(0.6, 2.0)); // yarısının altına inince aç
        Assert.Equal(WatchdogAction.None, w.Update(0.3, 2.0));
    }

    [Fact]
    public void SafetyWatchdog_SilenceIsNotFallingBehind()
    {
        // Uzun sessizlikte backlog büyümez (sessiz pencereler de alınmış sayılır): susturma yok.
        var w = new SafetyWatchdog();
        for (int i = 0; i < 100; i++) Assert.Equal(WatchdogAction.None, w.Update(0.4, 2.0));
    }

    [Fact]
    public void HitDeduper_MergesOverlappingSameWord()
    {
        var d = new HitDeduper();
        Assert.Equal(HitKind.New, d.Check(10.00, 10.40).Kind);
        var r = d.Check(10.05, 10.42);                   // sonraki pencere aynı kelime, biraz uzamış
        Assert.Equal(HitKind.Grew, r.Kind);               // sansüre yeni aralık gitmeli, bip sayılmamalı
        Assert.Equal((10.00, 10.42), (r.Start, r.End));
        Assert.Equal(HitKind.Duplicate, d.Check(10.10, 10.35).Kind);
        Assert.Equal(HitKind.New, d.Check(12.00, 12.40).Kind); // ayrı söyleyiş
    }

    [Fact]
    public void HitDeduper_SameUtteranceDifferentSpellingIsOneHit()
    {
        // Aynı söyleyiş bir pencerede "siktin", sonrakinde "siktir" yazıldı: tek bip
        var d = new HitDeduper();
        Assert.Equal(HitKind.New, d.Check(10.0, 10.4).Kind);
        Assert.Equal(HitKind.Duplicate, d.Check(10.0, 10.4).Kind);
    }

    [Fact]
    public void HitDeduper_SeparateWordsAreNew()
    {
        var d = new HitDeduper();
        Assert.Equal(HitKind.New, d.Check(10.0, 10.4).Kind);
        Assert.Equal(HitKind.New, d.Check(11.0, 11.3).Kind);
    }
}
