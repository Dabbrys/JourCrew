namespace JourCensored.Tests.Words;

public class WordFileWatcherTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("jc-words-").FullName;
    private string Words => Path.Combine(_dir, "yasakli.txt");
    private string Allow => Path.Combine(_dir, "izinli.txt");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>Dosyayı yazar ve değişiklik zamanını açıkça ilerletir (dosya sistemi zaman çözünürlüğüne takılmasın).</summary>
    private static void Write(string path, string text, int minutes)
    {
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, minutes, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Unchanged_ReturnsNull()
    {
        Write(Words, "amk\n", 1);
        var w = new WordFileWatcher(Words, Allow);
        Assert.Null(w.TryReload());
    }

    [Fact]
    public void WordsFileChanged_ReturnsNewList()
    {
        Write(Words, "amk\n", 1);
        var w = new WordFileWatcher(Words, Allow);
        Write(Words, "amk\nyeni*\n", 2);
        var list = w.TryReload();
        Assert.NotNull(list);
        Assert.True(list!.Matches("yenisi"));
        Assert.Null(w.TryReload()); // aynı değişiklik ikinci kez bildirilmez
    }

    [Fact]
    public void AllowFileCreated_ReturnsNewList()
    {
        Write(Words, "göt*\n", 1);
        var w = new WordFileWatcher(Words, Allow);
        Write(Allow, "götür*\n", 2);
        var list = w.TryReload();
        Assert.NotNull(list);
        Assert.False(list!.Matches("götürdü"));
        Assert.True(list.Matches("götten"));
    }

    [Fact]
    public void UnreadableFile_ReturnsNull_AndRetriesLater()
    {
        Write(Words, "amk\n", 1);
        var w = new WordFileWatcher(Words, Allow);
        File.Delete(Words); // okunamaz: eski liste kalmalı
        Assert.Null(w.TryReload());
        Write(Words, "amk\nyeni\n", 3);
        Assert.True(w.TryReload()!.Matches("yeni"));
    }
}
