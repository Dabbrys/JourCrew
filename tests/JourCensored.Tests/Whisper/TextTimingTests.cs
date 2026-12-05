namespace JourCensored.Tests.Whisper;

public class TextTimingTests
{
    const int Rate = 16000;

    static float[] Speech(double silenceBefore, double speech, double silenceAfter)
    {
        var x = new float[(int)((silenceBefore + speech + silenceAfter) * Rate)];
        var rnd = new Random(3);
        int a = (int)(silenceBefore * Rate), b = a + (int)(speech * Rate);
        for (int i = a; i < b; i++) x[i] = (float)(rnd.NextDouble() - 0.5) * 0.6f;
        return x;
    }

    [Fact]
    public void Words_KeepTurkishLettersAndApostrophe()
    {
        Assert.Equal(new[] { "Siktir", "git", "Ali'nin", "üç" }, TextTiming.Words("Siktir git. Ali'nin, üç!"));
    }

    [Fact]
    public void Uncertainty_GrowsWhenWholeWindowIsVoiced()
    {
        // Kısa söz, bütün parça sesli (arka plan müziği): kelime her yerde olabilir, pay genişler.
        double loose = TextTiming.Uncertainty("siktir", Speech(0, 2.5, 0), Rate);
        Assert.InRange(loose, 0.7, 0.8);
        // Sesli bölüm metne uygun uzunlukta: belirsizlik yok.
        Assert.Equal(0, TextTiming.Uncertainty("bir orospu çocuğu", Speech(1.0, 1.0, 0.5), Rate));
    }

    [Fact]
    public void Estimate_SpreadsWordsOverVoicedPartInOrder()
    {
        var w = TextTiming.Estimate("bir orospu çocuğu", Speech(0.5, 1.5, 0.5), Rate);
        Assert.Equal(3, w.Count);
        Assert.InRange(w[0].Start, 0.45, 0.55);   // konuşma 0,5 sn'de başlıyor
        Assert.InRange(w[^1].End, 1.85, 2.05);    // 2,0 sn'de bitiyor
        for (int i = 1; i < w.Count; i++) Assert.True(w[i].Start >= w[i - 1].End);
        // uzun kelime daha uzun sürer
        Assert.True(w[1].End - w[1].Start > w[0].End - w[0].Start);
    }

    [Fact]
    public void Estimate_EmptyTextGivesNothing() => Assert.Empty(TextTiming.Estimate("  . ", Speech(0, 1, 0), Rate));

    [Fact]
    public void WavEncoder_WritesValidHeader()
    {
        var b = WavEncoder.Pcm16(new[] { 0f, 1f, -1f, 2f }, Rate);
        Assert.Equal(44 + 8, b.Length);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(Rate, BitConverter.ToInt32(b, 24));
        Assert.Equal(8, BitConverter.ToInt32(b, 40));
        Assert.Equal(short.MaxValue, BitConverter.ToInt16(b, 46));
        Assert.Equal(short.MaxValue, BitConverter.ToInt16(b, 50)); // 2,0 kırpılır
    }
}
