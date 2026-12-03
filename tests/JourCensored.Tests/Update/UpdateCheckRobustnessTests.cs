namespace JourCensored.Tests.Update;

public class UpdateCheckRobustnessTests
{
    [Theory]
    [InlineData("""{"tag_name":5,"assets":[]}""")]
    [InlineData("""[1,2,3]""")]
    [InlineData("""{"tag_name":"v1.2.0","assets":[{"name":7,"browser_download_url":"x"}]}""")]
    public void ParseNeverThrows(string json) => Assert.Null(UpdateCheck.Parse(json));

    [Fact]
    public void EmptyAllowFileFallsBackToDefault()
    {
        var c = new AppConfig { AllowFile = "" };
        c.Clamp();
        Assert.Equal("izinli_kelimeler.txt", c.AllowFile);
    }
}
