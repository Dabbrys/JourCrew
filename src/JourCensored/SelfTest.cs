using JourCensored.Audio;
using JourCensored.Core;

namespace JourCensored;

/// <summary>
/// <c>JourCensored.exe --whisper-selftest &lt;model&gt; &lt;wav&gt;</c>: Whisper çalışma zamanının bu
/// bilgisayarda (ör. GitHub Actions'ta) yüklendiğini ve bir ses dosyasını yazıya döktüğünü doğrular.
/// Sonuç exe'nin yanındaki <c>selftest.txt</c>'ye yazılır. Çıkış kodu: 0 = tamam, 1 = hata, 2 = metin yok.
/// </summary>
public static class SelfTest
{
    /// <summary><c>--shader-selftest</c>: görüntü shader'ı bu Windows'ta derleniyor mu (ekran kartı gerekmez).</summary>
    public static int RunShader()
    {
        var lines = new List<string>();
        int code = 0;
        foreach (var (entry, profile) in new[] { ("VS", "vs_4_0"), ("PS", "ps_4_0") })
        {
            try
            {
                var bytes = Vortice.D3DCompiler.Compiler.Compile(Video.DelayedVideo.ShaderSource, entry, "video.hlsl", profile);
                lines.Add($"{entry}: tamam ({bytes.Length} bayt)");
            }
            catch (Exception e)
            {
                lines.Add($"{entry}: HATA {e.Message}");
                code = 1;
            }
        }
        foreach (var l in lines) Console.WriteLine(l);
        try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "selftest.txt"), lines); } catch { }
        return code;
    }

    /// <summary>
    /// <c>--whisper-remote-selftest &lt;model&gt; &lt;wav&gt;</c>: Whisper'ı ayrı işlemde çalıştırır, sesi gerçek
    /// zamanlı besler, yarıda Whisper işlemini öldürür ve yeniden başlayıp yazıya dökmeye devam ettiğini doğrular.
    /// Çıkış kodu: 0 = tamam, 1 = hata, 2 = yeniden başlamadı, 3 = metin yok.
    /// </summary>
    public static int RunRemoteWhisper(string modelPath, string wavPath)
    {
        var lines = new List<string>();
        void Log(string s) { lock (lines) lines.Add($"{DateTime.Now:HH:mm:ss.fff} {s}"); }
        int code;
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "jc-selftest");
            Directory.CreateDirectory(dir);
            var words = Path.Combine(dir, "yasakli.txt");
            File.WriteAllLines(words, DefaultProfanity.Entries);
            var mono = WavReader.Load(wavPath, ISpotter.Rate);
            int heardBefore = 0;
            using (var sp = new RemoteWhisperSpotter(modelPath, words, Path.Combine(dir, "izinli.txt"), useGpu: true,
                                                     (w, a, b) => Log($"[BİP] {w} {a:0.00}-{b:0.00}"), Log, logTranscript: true))
            {
                Log($"Motor: {sp.Description}");
                int chunk = ISpotter.Rate / 10;
                // İki tur: arada Whisper işlemi öldürülür.
                for (int round = 0; round < 2; round++)
                {
                    for (int i = 0; i < mono.Length; i += chunk)
                    {
                        sp.Feed(mono[i..Math.Min(i + chunk, mono.Length)]);
                        Thread.Sleep(100);
                    }
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    while (sp.BacklogSeconds > 0.3 && sw.Elapsed.TotalSeconds < 60) Thread.Sleep(100);
                    Log($"Tur {round + 1} bitti, geride: {sp.BacklogSeconds:0.00} sn");
                    if (round == 0)
                    {
                        lock (lines) heardBefore = lines.Count(l => l.Contains("Duyulan"));
                        Log("Whisper işlemi öldürülüyor (çökme benzetimi)…");
                        sp.KillWorkerForTest();
                        var wait = System.Diagnostics.Stopwatch.StartNew();
                        while (sp.Starts < 2 && wait.Elapsed.TotalSeconds < 120)
                        {
                            sp.Feed(new float[chunk]); // ses gelmeye devam eder
                            Thread.Sleep(100);
                        }
                    }
                }
                int heardAfter;
                lock (lines) heardAfter = lines.Count(l => l.Contains("Duyulan")) - heardBefore;
                Log($"Başlatma: {sp.Starts}, duyulan satır: önce {heardBefore}, sonra {heardAfter}");
                code = sp.Starts < 2 ? 2 : heardBefore > 0 && heardAfter > 0 ? 0 : 3;
            }
        }
        catch (Exception e)
        {
            Log($"HATA: {e}");
            code = 1;
        }
        lock (lines)
        {
            foreach (var l in lines) Console.WriteLine(l);
            try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "selftest.txt"), lines); } catch { }
        }
        return code;
    }

    /// <summary><c>--adapter-selftest</c>: ekran kartı adı/belleği doğrudan GetDesc1 ile okunabiliyor mu.</summary>
    public static int RunAdapter()
    {
        var lines = new List<string>();
        int code = 0;
        try
        {
            var (dev, ctx) = Video.D3D.CreateDevice();
            using (dev)
            using (ctx)
            {
                using var dxgi = dev.QueryInterface<Vortice.DXGI.IDXGIDevice>();
                using var a0 = dxgi.GetAdapter();
                using var a1 = a0.QueryInterface<Vortice.DXGI.IDXGIAdapter1>();
                var (name, vendor, vram) = Video.DelayedVideo.ReadAdapterDesc(a1.NativePointer);
                lines.Add($"Kart: {name}, üretici 0x{vendor:X4}, {vram / 1048576} MB");
                if (string.IsNullOrWhiteSpace(name)) code = 1;
            }
        }
        catch (Exception e)
        {
            lines.Add($"HATA: {e}");
            code = 1;
        }
        foreach (var l in lines) Console.WriteLine(l);
        try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "selftest.txt"), lines); } catch { }
        return code;
    }

    public static int RunWhisper(string modelPath, string wavPath)
    {
        var lines = new List<string>();
        void Log(string s) { lines.Add(s); Console.WriteLine(s); }
        int code;
        try
        {
            var mono = WavReader.Load(wavPath, ISpotter.Rate);
            var words = new WordList(DefaultProfanity.Entries);
            using var sp = new WhisperSpotter(modelPath, words, useGpu: true, (_, _, _) => { }, Log, startThread: false);
            Log($"Motor: {sp.Description}");
            var all = new List<string>();
            int win = (int)(ISpotter.Rate * sp.WindowSeconds), step = ISpotter.Rate;
            for (int end = Math.Min(win, mono.Length); ; end = Math.Min(end + step, mono.Length))
            {
                int start = Math.Max(0, end - win);
                var ws = sp.Recognize(mono[start..end]);
                Log($"{start / (double)ISpotter.Rate:0.0}-{end / (double)ISpotter.Rate:0.0} sn: " +
                    string.Join(" ", ws.Select(w => (words.Matches(w.Text) ? "[BİP]" : "") + w.Text)));
                all.AddRange(ws.Select(w => w.Text));
                if (end >= mono.Length) break;
            }
            int hits = all.Count(words.Matches);
            Log($"Kelime: {all.Count}, yakalanan küfür: {hits}");
            code = all.Count > 0 ? 0 : 2;
        }
        catch (Exception e)
        {
            Log($"HATA: {e}");
            code = 1;
        }
        try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "selftest.txt"), lines); } catch { }
        return code;
    }
}
