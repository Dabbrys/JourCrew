namespace JourCensored.Core.Words;

/// <summary>
/// Yasaklı/izinli kelime dosyalarının değişip değişmediğini izler: yayın sürerken kaydedilen
/// liste, Durdur → Başlat yapmadan kullanılabilsin.
/// </summary>
public sealed class WordFileWatcher
{
    private readonly string _wordsFile, _allowFile;
    private (DateTime Words, DateTime Allow) _stamp;

    public WordFileWatcher(string wordsFile, string allowFile)
    {
        _wordsFile = wordsFile;
        _allowFile = allowFile;
        _stamp = Stamp();
    }

    // Var olmayan dosya için 1601-01-01 döner (hata vermez); oluşturulunca değişmiş sayılır.
    private (DateTime, DateTime) Stamp() => (File.GetLastWriteTimeUtc(_wordsFile), File.GetLastWriteTimeUtc(_allowFile));

    /// <summary>
    /// Dosyalardan biri değiştiyse yeni listeyi döndürür. Değişmediyse veya okunamadıysa null;
    /// okunamayan değişiklik sonraki çağrıda yeniden denenir.
    /// </summary>
    public WordList? TryReload()
    {
        try
        {
            // Zaman okumadan ÖNCE alınır: yazma okuma sırasında sürüyorsa zaman yine değişir ve
            // yarım okunan liste sonraki çağrıda düzelir.
            var now = Stamp();
            if (now == _stamp) return null;
            var list = WordList.FromFiles(_wordsFile, _allowFile);
            _stamp = now;
            return list;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
