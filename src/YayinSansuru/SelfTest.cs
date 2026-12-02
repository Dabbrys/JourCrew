using YayinSansuru.Audio;
using YayinSansuru.Core;

namespace YayinSansuru;

/// <summary>
/// <c>YayinSansuru.exe --whisper-selftest &lt;model&gt; &lt;wav&gt;</c>: Whisper çalışma zamanının bu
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
