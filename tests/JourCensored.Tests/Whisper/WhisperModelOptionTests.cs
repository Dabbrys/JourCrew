namespace JourCensored.Tests.Whisper;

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
