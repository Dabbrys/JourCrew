namespace YayinSansuru;

/// <summary>Whisper modelleri (Hugging Face ggerganov/whisper.cpp) ve indirme.</summary>
public static class WhisperModels
{
    public static string FileName(string model) => model switch
    {
        "base" => "ggml-base-q5_1.bin",
        "large-v3-turbo" => "ggml-large-v3-turbo-q5_0.bin",
        _ => "ggml-small-q5_1.bin",
    };

    /// <summary>Arayüzde gösterilen ad.</summary>
    public static string Label(string model) => model switch
    {
        "base" => "Hızlı (~60 MB)",
        "large-v3-turbo" => "En isabetli (~550 MB, güçlü ekran kartı)",
        _ => "Dengeli (~190 MB, önerilen)",
    };

    public static string PathFor(string baseDir, string model) => Path.Combine(baseDir, "models", "whisper", FileName(model));

    public static bool IsDownloaded(string baseDir, string model) => File.Exists(PathFor(baseDir, model));

    public static async Task DownloadAsync(string baseDir, string model, IProgress<double> progress, CancellationToken ct)
    {
        var target = PathFor(baseDir, model);
        if (File.Exists(target)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var url = $"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{FileName(model)}";
        var part = target + ".part"; // yarım kalan indirme tam model sanılmasın
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
        using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(part);
            var buf = new byte[1 << 16];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress.Report((double)done / total);
            }
        }
        File.Move(part, target, overwrite: true);
    }
}
