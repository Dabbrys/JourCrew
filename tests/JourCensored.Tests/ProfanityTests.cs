using JourCensored.Core;

namespace JourCensored.Tests;

public class ProfanityTests
{
    static WordList Default() => new(DefaultProfanity.Entries);

    [Theory]
    [InlineData("orospu")] [InlineData("orospuçocuğu")] [InlineData("piç")] [InlineData("amına")]
    [InlineData("amınakoyayım")] [InlineData("amk")] [InlineData("siktir")] [InlineData("sikerim")]
    [InlineData("yarrak")] [InlineData("ibne")] [InlineData("pezevenk")] [InlineData("göt")]
    [InlineData("götveren")] [InlineData("Sikti")] [InlineData("şerefsiz")] [InlineData("kaltak")] [InlineData("Siktiğimin")]
    [InlineData("yarrağı")] [InlineData("yarrağa")] [InlineData("amcığı")] [InlineData("taşağını")]
    [InlineData("yavşağa")] [InlineData("kaltağın")] [InlineData("sürtüğe")] [InlineData("dalyarağı")]
    [InlineData("sik")] [InlineData("amın")] [InlineData("sikerler")] [InlineData("sikicem")]
    [InlineData("sikecem")] [InlineData("sikiyor")] [InlineData("sikmiş")] [InlineData("sikmek")]
    public void DefaultProfanity_MatchesCommonWords(string word) => Assert.True(Default().Matches(word), word);

    [Theory]
    [InlineData("götür")] [InlineData("götürdü")] [InlineData("sikke")] [InlineData("siklet")]
    [InlineData("ama")] [InlineData("ameliyat")] [InlineData("amir")] [InlineData("ananas")]
    [InlineData("pikap")] [InlineData("taşa")] [InlineData("yarar")] [InlineData("kahve")]
    [InlineData("malatya")] [InlineData("sıkıntı")] [InlineData("sürtünme")] [InlineData("gitar")]
    [InlineData("sıkıcı")] [InlineData("amil")] [InlineData("sikkeler")]
    public void DefaultProfanity_DoesNotMatchInnocentWords(string word) => Assert.False(Default().Matches(word), word);

    [Fact]
    public void DefaultProfanity_MergeSkipsExisting()
    {
        var text = DefaultProfanity.MergeInto("# benim listem\nelma\nSİKTİR*\n", out int added);
        Assert.Equal(DefaultProfanity.Entries.Count - 1, added);   // siktir* zaten vardı
        Assert.StartsWith("# benim listem\nelma\nSİKTİR*\n", text); // kullanıcının satırları korunur
        Assert.Contains("orospu*", text);
        var again = DefaultProfanity.MergeInto(text, out int added2);
        Assert.Equal(0, added2);
        Assert.Equal(text, again);
    }

    [Fact]
    public void Config_WhisperDefaultsAndClamp()
    {
        var cfg = new AppConfig();
        Assert.Equal("whisper", cfg.AsrEngine);
        Assert.Equal("small", cfg.WhisperModel);
        Assert.True(cfg.WhisperGpu);
        Assert.False(cfg.LogTranscript);   // sorun giderme: varsayılan kapalı
        cfg.AsrEngine = "garip";
        cfg.WhisperModel = "dev";
        cfg.Clamp();
        Assert.Equal("whisper", cfg.AsrEngine);
        Assert.Equal("small", cfg.WhisperModel);
        cfg.AsrEngine = "vosk";
        cfg.WhisperModel = "large-v3-turbo";
        cfg.Clamp();
        Assert.Equal("vosk", cfg.AsrEngine);
        Assert.Equal("large-v3-turbo", cfg.WhisperModel);
    }
}
