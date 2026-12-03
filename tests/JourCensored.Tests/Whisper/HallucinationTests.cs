namespace JourCensored.Tests.Whisper;

public class HallucinationTests
{
    private static string[] Keep(params string[] w) =>
        Hallucination.KeepMask(w).Select((k, i) => k ? w[i] : null).OfType<string>().ToArray();

    [Fact]
    public void SubtitleCreditInitialsAreDropped() =>
        Assert.Equal(new[] { "Çeviri", "ve" }, Keep("Çeviri", "ve", "Altyazı", "M", "K"));

    [Fact]
    public void JoinedAndDottedInitialsAreDropped()
    {
        Assert.Empty(Keep("Altyazı", "MK"));
        Assert.Empty(Keep("altyazı:", "M.K."));
    }

    [Fact]
    public void RealSpeechIsKept() =>
        Assert.Equal(new[] { "Sen", "MK" }, Keep("Sen", "MK"));

    [Fact]
    public void LongWordAfterAltyaziIsKept() =>
        Assert.Equal(new[] { "Altyazı", "sikeyim" }, Keep("Altyazı", "sikeyim"));
}
