using YayinSansuru.Core;

namespace YayinSansuru.Tests;

public class UpdateCheckTests
{
    [Theory]
    [InlineData(1, 0, 0, "v1.1.0", true)]
    [InlineData(1, 0, 0, "v1.0.0", false)]
    [InlineData(1, 9, 0, "v1.10.0", true)]
    [InlineData(1, 1, 0, "1.0.9", false)]
    [InlineData(1, 0, 0, "bozuk", false)]
    [InlineData(1, 0, 0, "", false)]
    public void IsNewerComparesNumerically(int a, int b, int c, string tag, bool expected) =>
        Assert.Equal(expected, UpdateCheck.IsNewer(new Version(a, b, c), tag));

    [Fact]
    public void IsNewerIgnoresRevisionPartOfAssemblyVersion() =>
        Assert.False(UpdateCheck.IsNewer(new Version(1, 1, 0, 0), "v1.1.0"));

    private const string Json = """
        {"tag_name":"v1.2.0","name":"Jour Censored v1.2.0","assets":[
          {"name":"other.txt","browser_download_url":"https://github.com/Dabbrys/JourCrew/releases/download/v1.2.0/other.txt"},
          {"name":"JourCensored.zip","browser_download_url":"https://github.com/Dabbrys/JourCrew/releases/download/v1.2.0/JourCensored.zip"}]}
        """;

    [Fact]
    public void ParseReadsTagAndZip()
    {
        var r = UpdateCheck.Parse(Json);
        Assert.NotNull(r);
        Assert.Equal("v1.2.0", r!.Tag);
        Assert.Equal(new Version(1, 2, 0), r.Version);
        Assert.Equal("https://github.com/Dabbrys/JourCrew/releases/download/v1.2.0/JourCensored.zip", r.ZipUrl);
    }

    [Theory]
    [InlineData("""{"tag_name":"v1.2.0","assets":[]}""")]
    [InlineData("""{"assets":[{"name":"JourCensored.zip","browser_download_url":"https://x/y.zip"}]}""")]
    [InlineData("""{"tag_name":"v1.2.0","assets":[{"name":"JourCensored.zip","browser_download_url":"http://evil.example/JourCensored.zip"}]}""")]
    [InlineData("not json")]
    [InlineData("")]
    public void ParseReturnsNullForUnusableReleases(string json) => Assert.Null(UpdateCheck.Parse(json));
}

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
