using JourCensored.Core;
using JourCensored.Core.Whisper;

namespace JourCensored.Tests;

public class AccuracyTests
{
    static WordList Default() => new(DefaultProfanity.Entries);

    [Fact]
    public void MatchLength_JoinsSplitWord()
    {
        // Whisper bazen kelimeyi ikiye böler: "kal tak", "fahi şe"
        var w = Default();
        Assert.Equal(2, w.MatchLength(new[] { "sus", "kal", "tak" }, 1));
        Assert.Equal(2, w.MatchLength(new[] { "fahi", "şe" }, 0));
    }

    [Fact]
    public void MatchLength_SingleWordWins()
    {
        var w = Default();
        Assert.Equal(1, w.MatchLength(new[] { "orospu", "çocuğu" }, 0));
    }

    [Fact]
    public void MatchLength_InnocentPairsDoNotMatch()
    {
        var w = Default();
        Assert.Equal(0, w.MatchLength(new[] { "kal", "dı" }, 0));
        Assert.Equal(0, w.MatchLength(new[] { "ya", "prak" }, 0));     // yaprak
        Assert.Equal(0, w.MatchLength(new[] { "sık", "sık" }, 0));
        Assert.Equal(0, w.MatchLength(new[] { "son" }, 0));
    }

    [Theory]
    [InlineData("orosbu")] [InlineData("orospuluk")] [InlineData("pezeveng")] [InlineData("fahise")]
    [InlineData("serefsiz")] [InlineData("pic")] [InlineData("amına")]
    public void DefaultProfanity_MatchesCommonMisspellings(string word) => Assert.True(Default().Matches(word), word);

    [Theory]
    [InlineData("yaprak")] [InlineData("fahiş")] [InlineData("picnic")] [InlineData("sık")] [InlineData("got")]
    public void DefaultProfanity_MisspellingsDoNotHitInnocents(string word) => Assert.False(Default().Matches(word), word);

    [Fact]
    public void AudioLevel_BoostsQuietWindowForRecognition()
    {
        var x = Enumerable.Range(0, 1000).Select(i => (i % 2 == 0 ? 0.05f : -0.05f)).ToArray();
        var y = AudioLevel.NormalizeForRecognition(x);
        Assert.Equal(0.4f, y.Max(), 3);           // tepe 0,4'e
        Assert.Equal(0.05f, x.Max());             // giriş değişmez (yayına giden ses aynı kalır)
    }

    [Fact]
    public void AudioLevel_GainIsCapped()
    {
        var x = Enumerable.Range(0, 1000).Select(i => (i % 2 == 0 ? 0.001f : -0.001f)).ToArray();
        Assert.Equal(0.008f, AudioLevel.NormalizeForRecognition(x).Max(), 4); // en fazla 8 kat
    }

    [Fact]
    public void AudioLevel_LoudWindowUnchanged()
    {
        var x = new[] { 0.9f, -0.7f, 0.2f };
        Assert.Equal(x, AudioLevel.NormalizeForRecognition(x));
    }
}

public class WhisperModelOptionTests
{
    [Theory]
    [InlineData("tiny")] [InlineData("base")] [InlineData("small")] [InlineData("medium")]
    [InlineData("large-v3-turbo")] [InlineData("large-v3-turbo-q8")] [InlineData("large-v3")]
    public void Config_AcceptsAllWhisperModels(string model)
    {
        var cfg = new AppConfig { WhisperModel = model };
        cfg.Clamp();
        Assert.Equal(model, cfg.WhisperModel);
    }
}

public class VideoBudgetTests
{
    [Fact]
    public void Vram_FitsWhenUnderSeventyPercent()
    {
        long need = FrameSchedule.VramBytes(1920, 1080, 30, 2000);      // ~620 MB
        Assert.Null(VideoBudget.CheckVram(need, dedicatedBytes: 8L << 30));
    }

    [Fact]
    public void Vram_WarnsWithSuggestionWhenTooBig()
    {
        long need = FrameSchedule.VramBytes(1920, 1080, 60, 15000);     // ~7,6 GB
        var msg = VideoBudget.CheckVram(need, dedicatedBytes: 8L << 30);
        Assert.NotNull(msg);
        Assert.Contains("FPS", msg);
    }

    [Fact]
    public void Vram_UnknownMemoryIsNotChecked()
    {
        Assert.Null(VideoBudget.CheckVram(long.MaxValue / 2, dedicatedBytes: 0));
    }
}

public class ShaderSourceTests
{
    [Fact]
    public void ShaderSource_IsAscii()
    {
        // D3DCompile'a uzunluk karakter sayısıyla gidiyor; ASCII dışı harf kaynağın sonunu keser
        // ("unexpected end of file") ve görüntü hiç açılmaz. Kaynak dosyadan okunur (Windows projesi).
        var file = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "JourCensored", "Video", "DelayedVideo.cs");
        var text = File.ReadAllText(file);
        int i = text.IndexOf("ShaderSource = @\"", StringComparison.Ordinal);
        int j = text.IndexOf("\";", i, StringComparison.Ordinal);
        Assert.True(i > 0 && j > i);
        Assert.All(text[i..j], c => Assert.True(c < 128, $"ASCII dışı karakter: {c}"));
    }
}
