using System.Text;

namespace JourCensored.Audio;

/// <summary>
/// <c>JourCensored.exe --whisper-worker &lt;model&gt; &lt;gpu 0|1&gt; &lt;gecikme ms&gt; &lt;transkript 0|1&gt; &lt;yasaklı&gt; &lt;izinli&gt;</c>:
/// Whisper'ı ayrı işlemde çalıştırır. Ekran kartı sürücüsü veya whisper.cpp çökerse yalnızca bu işlem
/// kapanır; ana program mikrofonu susturur ve Whisper'ı yeniden başlatır (<see cref="RemoteWhisperSpotter"/>).
/// Ses stdin'den gelir, sonuçlar stdout'a <see cref="WorkerProtocol"/> satırları olarak gider.
/// </summary>
public static class WhisperWorker
{
    public const string Arg = "--whisper-worker";

    public static int Run(string[] args)
    {
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        var gate = new object();
        void Send(string line)
        {
            lock (gate)
            {
                try { stdout.WriteLine(line); }
                catch { /* ana program kapandı */ }
            }
        }

        if (args.Length != 7)
        {
            Send(WorkerProtocol.Failed("Whisper işlemi yanlış başlatıldı."));
            return 2;
        }
        string model = args[1], wordsFile = args[5], allowFile = args[6];
        bool gpu = args[2] == "1", transcript = args[4] == "1";
        int delayMs = int.TryParse(args[3], out var d) ? d : 0;

        WhisperSpotter spotter;
        // Listeden önce kurulur: model yüklenirken kaydedilen liste de yakalansın.
        var watcher = new WordFileWatcher(wordsFile, allowFile);
        try
        {
            var words = WordList.FromFiles(wordsFile, allowFile);
            spotter = new WhisperSpotter(model, words, gpu,
                (w, s, e) => Send(WorkerProtocol.Hit(w, s, e)),
                msg => Send(WorkerProtocol.Log(msg)),
                delayMs: delayMs, logTranscript: transcript);
        }
        catch (Exception e)
        {
            Send(WorkerProtocol.Failed(e.Message));
            return 1;
        }
        spotter.Extended += (s, e) => Send(WorkerProtocol.Extended(s, e));
        spotter.Failed += msg => Send(WorkerProtocol.Failed(msg));
        var pad = spotter.ExtraPadSec;
        Send(WorkerProtocol.Ready(spotter.OnGpu, spotter.WindowSeconds, pad.Before, pad.After, spotter.Description));

        // Ne kadar geride olduğumuzu düzenli bildir; ana program susarsak (donma) bunu fark eder.
        // Saniyede bir de kelime dosyalarına bak: yayın sürerken kaydedilen liste hemen geçerli olsun.
        using var stop = new CancellationTokenSource();
        var backlog = new Thread(() =>
        {
            for (int tick = 1; !stop.IsCancellationRequested; tick++)
            {
                Send(WorkerProtocol.Backlog(spotter.BacklogSeconds));
                if (tick % 10 == 0 && watcher.TryReload() is { } list)
                {
                    if (list.Count == 0)
                        Send(WorkerProtocol.Log("UYARI: Yasaklı liste boş kaydedildi; önceki liste kullanılmaya devam ediyor."));
                    else
                    {
                        spotter.SetWords(list);
                        Send(WorkerProtocol.Log($"Kelime listesi güncellendi: {list.Count} yasaklı, {list.AllowCount} izinli kayıt."));
                    }
                }
                stop.Token.WaitHandle.WaitOne(100);
            }
        }) { IsBackground = true, Name = "backlog" };
        backlog.Start();

        using var stdin = Console.OpenStandardInput();
        try
        {
            // Akış bitince (ana program kapandı/çık dedi) döngü biter.
            while (WorkerProtocol.ReadAudio(stdin) is { } samples)
                if (samples.Length > 0) spotter.Feed(samples);
        }
        catch { /* boru kırıldı: ana program yok */ }
        stop.Cancel();
        spotter.Dispose();
        return 0;
    }
}
