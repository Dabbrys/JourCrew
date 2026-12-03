using System.Collections.Concurrent;
using System.Diagnostics.Eventing.Reader;
using System.Text;

namespace JourCensored;

/// <summary>
/// Çökmeleri kaydeder ve bir sonraki açılışta anlatır.
/// <list type="bullet">
/// <item>Kayıt dosyası: <c>logs\jourcensored.log</c> (program kapansa da son satırlar kalır).</item>
/// <item>Beklenmeyen hata: yığın izi <c>logs\cokme-*.txt</c>'ye yazılır.</item>
/// <item>Oturum işareti: program açıkken <c>logs\oturum.txt</c> durur; düzgün kapanınca silinir.
/// Açılışta varsa önceki oturum çökmüştür (yerel kod çökmesi .NET'e hiç ulaşmaz; bu yüzden işaret).</item>
/// </list>
/// </summary>
public static class CrashGuard
{
    private static readonly BlockingCollection<string> s_queue = new(new ConcurrentQueue<string>(), 10_000);
    private static Thread? s_writer;
    private static readonly object s_fileLock = new();
    private static string? s_dir;
    private const long MaxLogBytes = 2 * 1024 * 1024;

    /// <summary>Kayıt klasörü: exe'nin yanında <c>logs</c>; yazılamıyorsa %LOCALAPPDATA%\JourCensored\logs.</summary>
    public static string LogDir => s_dir ??= ResolveDir();

    public static string LogFile => Path.Combine(LogDir, "jourcensored.log");
    private static string SessionFile => Path.Combine(LogDir, "oturum.txt");

    private static string ResolveDir()
    {
        foreach (var d in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, "logs"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JourCensored", "logs"),
                     Path.Combine(Path.GetTempPath(), "JourCensored", "logs"),
                 })
        {
            try
            {
                Directory.CreateDirectory(d);
                var probe = Path.Combine(d, ".yazma-denemesi");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return d;
            }
            catch { }
        }
        return Path.GetTempPath();
    }

    /// <summary>Hata işleyicilerini kurar. <see cref="Application.Run(Form)"/>'dan önce çağrılmalı.</summary>
    public static void Install()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => OnUiException(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => OnFatal(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            Write("HATA (arka plan görevi): " + e.Exception);
        };
        s_writer = new Thread(WriterLoop) { IsBackground = true, Name = "kayit-dosyasi" };
        s_writer.Start();
        Write($"=== Jour Censored {Updater.Current.ToString(3)} açıldı · {Environment.OSVersion.VersionString} · {(Environment.Is64BitProcess ? "64" : "32")} bit ===");
    }

    /// <summary>Bir satırı kayıt dosyasına ekler (her iş parçacığından; diske arka planda yazılır).</summary>
    public static void Write(string line)
    {
        var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {line}";
        if (s_writer is null) { AppendNow(text); return; }
        s_queue.TryAdd(text);
    }

    private static void WriterLoop()
    {
        foreach (var line in s_queue.GetConsumingEnumerable())
            AppendNow(line);
    }

    private static void AppendNow(string line)
    {
        lock (s_fileLock)
        {
            try
            {
                var f = new FileInfo(LogFile);
                if (f.Exists && f.Length > MaxLogBytes)
                {
                    var old = LogFile + ".1";
                    File.Delete(old);
                    File.Move(LogFile, old);
                }
                File.AppendAllText(LogFile, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { /* kayıt yazılamaması programı durdurmamalı */ }
        }
    }

    /// <summary>Kuyruktaki satırları hemen diske yazar (çökme anında).</summary>
    private static void FlushNow()
    {
        while (s_queue.TryTake(out var line)) AppendNow(line);
    }

    private static int s_uiDialogOpen;

    private static void OnUiException(Exception e)
    {
        Write("HATA (arayüz): " + e);
        // Zamanlayıcıdan her 100 ms'de gelen aynı hata pencere yağmuruna dönmesin: aynı anda tek pencere.
        if (Interlocked.Exchange(ref s_uiDialogOpen, 1) == 1) return;
        try
        {
            MessageBox.Show(
                $"{e.Message}\n\nProgram çalışmaya devam ediyor. Ayrıntı kayda yazıldı:\n{LogFile}",
                "Jour Censored — beklenmeyen hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Interlocked.Exchange(ref s_uiDialogOpen, 0); }
    }

    private static void OnFatal(Exception? e)
    {
        string path = Path.Combine(LogDir, $"cokme-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        try
        {
            Write("ÇÖKME: " + e);
            FlushNow();
            File.WriteAllText(path, $"Jour Censored {Updater.Current.ToString(3)}\r\n{Environment.OSVersion.VersionString}\r\n\r\n{e}", Encoding.UTF8);
            MarkSession("çöktü: " + (e?.GetType().Name ?? "bilinmeyen hata"));
        }
        catch { }
        try
        {
            MessageBox.Show($"Jour Censored beklenmeyen bir hatayla kapanmak zorunda.\n\n{e?.Message}\n\nAyrıntı: {path}",
                "Jour Censored", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }

    // ------------------------------------------------------------------ oturum işareti

    /// <summary>Programın o anki durumunu işarete yazar ("açık", "başlatılıyor", "yayında").</summary>
    public static void MarkSession(string state)
    {
        try { File.WriteAllText(SessionFile, $"{DateTime.UtcNow:O}\n{state}\n"); }
        catch { }
    }

    /// <summary>Düzgün kapanış: işaret silinir.</summary>
    public static void EndSession()
    {
        Write("=== kapandı ===");
        FlushNow();
        try { File.Delete(SessionFile); } catch { }
    }

    /// <summary>Önceki oturum düzgün kapanmadıysa nedenini anlatan satırlar; düzgün kapandıysa null.</summary>
    public static List<string>? PreviousCrash()
    {
        string[] lines;
        try
        {
            if (!File.Exists(SessionFile)) return null;
            lines = File.ReadAllLines(SessionFile);
        }
        catch { return null; }
        var result = new List<string>();
        DateTime since = DateTime.UtcNow.AddDays(-1);
        if (lines.Length > 0 && DateTime.TryParse(lines[0], null, System.Globalization.DateTimeStyles.RoundtripKind, out var t))
            since = t.ToUniversalTime().AddMinutes(-1);
        string state = lines.Length > 1 ? lines[1] : "bilinmiyor";
        result.Add($"Program geçen sefer beklenmedik şekilde kapandı (o sırada: {state}).");
        result.AddRange(WindowsCrashEvents(since));
        return result;
    }

    /// <summary>
    /// Windows'un "Uygulama Hatası" / ".NET Runtime" kayıtlarından bu programa ait olanlar:
    /// hangi dosyada (ör. ggml-vulkan.dll, ekran kartı sürücüsü) çöktüğünü gösterir.
    /// </summary>
    private static IEnumerable<string> WindowsCrashEvents(DateTime sinceUtc)
    {
        var found = new List<string>();
        try
        {
            string q = "*[System[Provider[@Name='Application Error' or @Name='.NET Runtime' or @Name='Windows Error Reporting'] " +
                       $"and TimeCreated[@SystemTime>='{sinceUtc:yyyy-MM-ddTHH:mm:ss.fffZ}']]]";
            using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, q));
            for (EventRecord? r = reader.ReadEvent(); r is not null && found.Count < 3; r = reader.ReadEvent())
            {
                using (r)
                {
                    string msg;
                    try { msg = r.FormatDescription() ?? ""; } catch { msg = ""; }
                    if (!msg.Contains("JourCensored", StringComparison.OrdinalIgnoreCase)) continue;
                    // İlk birkaç satır yeter: uygulama, hata modülü, istisna kodu / .NET yığınının başı.
                    var brief = string.Join(" | ", msg.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(8));
                    if (brief.Length > 600) brief = brief[..600] + "…";
                    found.Add($"  Windows kaydı ({r.ProviderName}, {r.TimeCreated:HH:mm:ss}): {brief}");
                }
            }
        }
        catch (Exception e)
        {
            found.Add($"  (Windows olay kaydı okunamadı: {e.Message})");
        }
        return found;
    }
}
