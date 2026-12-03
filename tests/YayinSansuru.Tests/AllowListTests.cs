using YayinSansuru.Core;

namespace YayinSansuru.Tests;

public class AllowListTests
{
    [Fact]
    public void AllowedStemOverridesBannedStemOnlyForAllowedWords()
    {
        var w = new WordList(new[] { "göt*" }, new[] { "götür*" });
        Assert.True(w.Matches("göt"));
        Assert.True(w.Matches("götten"));
        Assert.False(w.Matches("götürdü"));
        Assert.False(w.Matches("Götür"));
    }

    [Fact]
    public void AllowedExactWordIsNeverBeeped()
    {
        Assert.False(new WordList(new[] { "ama" }, new[] { "ama" }).Matches("ama"));
        Assert.True(new WordList(new[] { "am*" }, new[] { "ama" }).Matches("amk"));
    }

    [Fact]
    public void WithoutAllowListBehaviourIsUnchanged()
    {
        var w = new WordList(new[] { "göt*" });
        Assert.True(w.Matches("götürdü"));
    }

    [Fact]
    public void JoinedWordsRespectAllowList()
    {
        var w = new WordList(new[] { "göt*" }, new[] { "götür*" });
        Assert.Equal(0, w.MatchLength(new[] { "götür", "dü" }, 0)); // ne tek başına ne birleşince
        Assert.Equal(1, w.MatchLength(new[] { "göt", "ürdü" }, 0)); // "göt" tek başına yasak
    }

    [Fact]
    public void FromFilesToleratesMissingAllowFile()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var words = Path.Combine(dir, "w.txt");
        File.WriteAllLines(words, new[] { "göt*" });
        var w = WordList.FromFiles(words, Path.Combine(dir, "yok.txt"));
        Assert.True(w.Matches("göt"));
        File.WriteAllLines(Path.Combine(dir, "a.txt"), new[] { "götür*" });
        Assert.False(WordList.FromFiles(words, Path.Combine(dir, "a.txt")).Matches("götür"));
    }
}
