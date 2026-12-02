using System.Text;
using YayinSansuru.Core;

namespace YayinSansuru.Tests;

/// <summary>
/// vosk-model-small-tr-0.3 eski "düz" yerleşimde gelir: final.mdl, HCLr.fst, Gr.fst kök klasörde,
/// words.txt yok; kelime sözlüğü Gr.fst'nin içindeki OpenFst sembol tablosunda.
/// </summary>
public class ModelLayoutTests
{
    static void Str(BinaryWriter w, string s)
    {
        var b = Encoding.UTF8.GetBytes(s);
        w.Write(b.Length);
        w.Write(b);
    }

    /// <summary>Gerçek Gr.fst başlığıyla aynı biçimde küçük bir FST yazar (giriş+çıkış sembol tabloları).</summary>
    static void WriteFst(string path, string[] words, int flags = 3)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write(2125659606);           // FST sihirli sayısı
        Str(w, "ngram"); Str(w, "standard");
        w.Write(4); w.Write(flags);     // sürüm, bayraklar (1 = giriş, 2 = çıkış sembolleri)
        w.Write(0UL); w.Write(0L); w.Write(0L); w.Write(0L); // özellikler, başlangıç, durum, yay
        for (int t = 0; t < ((flags & 1) + ((flags & 2) >> 1)); t++)
        {
            w.Write(2125658996);       // sembol tablosu sihirli sayısı
            Str(w, "words.txt");
            w.Write((long)words.Length); w.Write((long)words.Length);
            for (int i = 0; i < words.Length; i++) { Str(w, words[i]); w.Write((long)i); }
        }
        w.Write(new byte[64]);          // FST gövdesi (okunmaz)
    }

    static string FlatModel(params string[] words)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "final.mdl"), "x");
        File.WriteAllText(Path.Combine(dir, "HCLr.fst"), "x");
        WriteFst(Path.Combine(dir, "Gr.fst"), words);
        return dir;
    }

    [Fact]
    public void FstSymbols_ReadsEmbeddedWordTable()
    {
        var path = Path.GetTempFileName();
        WriteFst(path, new[] { "<eps>", "!SIL", "elma", "şeker", "şekerci", "#0" });
        var words = FstSymbols.Read(path);
        Assert.NotNull(words);
        Assert.Contains("şekerci", words);
        Assert.Contains("elma", words);
    }

    [Fact]
    public void FstSymbols_ReadsOutputTableWhenOnlyOutputPresent()
    {
        var path = Path.GetTempFileName();
        WriteFst(path, new[] { "<eps>", "göz" }, flags: 2);
        Assert.Contains("göz", FstSymbols.Read(path)!);
    }

    [Fact]
    public void FstSymbols_NullWithoutTableOrForNonFst()
    {
        var path = Path.GetTempFileName();
        WriteFst(path, new[] { "x" }, flags: 0);
        Assert.Null(FstSymbols.Read(path));
        File.WriteAllText(path, "fst değil");
        Assert.Null(FstSymbols.Read(path));
    }

    [Fact]
    public void ModelFiles_AcceptsFlatLayout()
    {
        Assert.True(ModelFiles.LooksValid(FlatModel("<eps>", "elma")));
    }

    [Fact]
    public void ModelFiles_RejectsFlatLayoutWithoutGraph()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "final.mdl"), "x");
        Assert.False(ModelFiles.LooksValid(dir));
    }

    /// <summary>
    /// Gerçek model indirilmişse onunla doğrular: YS_MODEL=.../vosk-model-small-tr-0.3 dotnet test
    /// (yol verilmezse hiçbir şey denetlemeden geçer).
    /// </summary>
    [Fact]
    public void RealTurkishModel_IsValidAndHasVocabulary()
    {
        var dir = Environment.GetEnvironmentVariable("YS_MODEL");
        if (string.IsNullOrEmpty(dir)) return;
        Assert.True(ModelFiles.LooksValid(dir));
        var vocab = WordList.LoadModelVocab(dir);
        Assert.NotNull(vocab);
        Assert.True(vocab.Count > 90_000);
        var (words, missing) = new WordList(new[] { "elma", "şeker*" }).Grammar(vocab);
        Assert.Contains("şekerci", words);
        Assert.Contains("elma", words);
        Assert.Empty(missing);
    }

    [Fact]
    public void LoadModelVocab_ReadsGrFstWhenNoWordsTxt()
    {
        var vocab = WordList.LoadModelVocab(FlatModel("<eps>", "!SIL", "#0", "elma", "şeker", "şekerci", "şekerde"));
        Assert.NotNull(vocab);
        Assert.DoesNotContain("<eps>", vocab);
        Assert.DoesNotContain("#0", vocab);
        var (words, missing) = new WordList(new[] { "elma", "şeker*" }).Grammar(vocab);
        Assert.Equal(new[] { "elma", "şeker", "şekerci", "şekerde" }, words);
        Assert.Empty(missing);
    }
}
