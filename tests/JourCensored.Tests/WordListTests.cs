using System.Text;
using JourCensored.Core;

namespace JourCensored.Tests;

public class WordListTests
{
    [Fact]
    public void Normalize_TurkishCase()
    {
        Assert.Equal("ışık", WordList.Normalize("IŞIK"));
        Assert.Equal("istanbul", WordList.Normalize("İstanbul!"));
    }

    [Fact]
    public void ExactAndPrefix()
    {
        var w = new WordList(new[] { "# yorum", "", "elma", "armut*" });
        Assert.Equal(2, w.Count);
        Assert.True(w.Matches("Elma"));
        Assert.False(w.Matches("elmalar"));
        Assert.True(w.Matches("armutlar"));
        Assert.True(w.Matches("ARMUT"));
        Assert.False(w.Matches("kiraz"));
    }

    [Fact]
    public void Grammar_ExpandsPrefixWithVocab()
    {
        var (words, missing) = new WordList(new[] { "elma", "armut*", "yok" })
            .Grammar(new HashSet<string> { "elma", "armut", "armutlar", "kiraz" });
        Assert.Equal(new[] { "armut", "armutlar", "elma" }, words);
        Assert.Equal(new[] { "yok" }, missing);
    }

    [Fact]
    public void Grammar_WithoutVocab()
    {
        var (words, missing) = new WordList(new[] { "elma", "armut*" }).Grammar(null);
        Assert.Equal(new[] { "armut", "elma" }, words);
        Assert.Empty(missing);
    }

    [Fact]
    public void WordList_HandlesCrlfBomAndTurkishCase()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "﻿# yorum\r\n  ELMA  \r\nIŞIK*\r\n\r\n", new UTF8Encoding(false));
        var w = WordList.FromFile(path);
        Assert.Equal(2, w.Count);
        Assert.True(w.Matches("elma"));
        Assert.True(w.Matches("ışıklar"));
        Assert.False(w.Matches("isik"));
    }

    [Fact]
    public void LoadModelVocab_ReadsGraphWords()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        Directory.CreateDirectory(Path.Combine(dir, "graph"));
        File.WriteAllText(Path.Combine(dir, "graph", "words.txt"), "<eps> 0\nelma 1\n#0 2\narmut 3\n");
        Assert.Equal(new HashSet<string> { "elma", "armut" }, WordList.LoadModelVocab(dir));
        Assert.Null(WordList.LoadModelVocab(Path.Combine(dir, "yok")));
    }
}
