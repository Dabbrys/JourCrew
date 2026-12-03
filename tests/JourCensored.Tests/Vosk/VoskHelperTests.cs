namespace JourCensored.Tests.Vosk;

public class VoskHelperTests
{
    // C2: Vosk'a giden gramer JSON'unda Türkçe harfler kaçırılmadan (\uXXXX olmadan) gitmeli.
    [Fact]
    public void GrammarJson_KeepsTurkishLettersLiteral()
    {
        var json = Grammar.ToJson(new[] { "şık", "göz", "ığdır" });
        Assert.Equal("[\"şık\",\"göz\",\"ığdır\",\"[unk]\"]", json);
    }

    // I6: Yarım/bozuk model klasörü hazır sayılmamalı.
    [Fact]
    public void ModelFiles_RequiresKeyFiles()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        Assert.False(ModelFiles.LooksValid(dir));
        Directory.CreateDirectory(Path.Combine(dir, "am"));
        File.WriteAllText(Path.Combine(dir, "am", "final.mdl"), "x");
        Assert.False(ModelFiles.LooksValid(dir));
        Directory.CreateDirectory(Path.Combine(dir, "graph"));
        Assert.True(ModelFiles.LooksValid(dir));
        Assert.False(ModelFiles.LooksValid(Path.Combine(dir, "yok")));
    }
}
