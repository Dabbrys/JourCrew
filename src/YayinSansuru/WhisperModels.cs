namespace YayinSansuru;

/// <summary>Whisper modelleri (Hugging Face ggerganov/whisper.cpp) ve indirme.</summary>
public static class WhisperModels
{
    public static string FileName(string model) => model switch
    {
        "tiny" => "ggml-tiny-q5_1.bin",
        "base" => "ggml-base-q5_1.bin",
        "medium" => "ggml-medium-q5_0.bin",
        "large-v3-turbo" => "ggml-large-v3-turbo-q5_0.bin",
        "large-v3-turbo-q8" => "ggml-large-v3-turbo-q8_0.bin",
        "large-v3" => "ggml-large-v3-q5_0.bin",
        _ => "ggml-small-q5_1.bin",
    };

    /// <summary>Arayüzde gösterilen ad.</summary>
    public static string Label(string model) => model switch
    {
        "tiny" => "En hızlı (~31 MB; isabet düşük)",
        "base" => "Hızlı (~57 MB; ekran kartı yoksa)",
        "medium" => "İyi (~514 MB; ekran kartı)",
        "large-v3-turbo" => "Çok iyi (~547 MB; ekran kartıyla önerilen)",
        "large-v3-turbo-q8" => "Çok iyi, yüksek hassasiyet (~834 MB; ekran kartı)",
        "large-v3" => "En isabetli (~1 GB; güçlü ekran kartı, yavaş)",
        _ => "Dengeli (~181 MB)",
    };

    public static string PathFor(string baseDir, string model) => Path.Combine(baseDir, "models", "whisper", FileName(model));

    /// <summary>En küçük model ~60 MB; bundan küçük dosya yarım/bozuk sayılır.</summary>
    public static bool IsDownloaded(string baseDir, string model)
    {
        var f = new FileInfo(PathFor(baseDir, model));
        return f.Exists && f.Length > 20_000_000;
    }

    public static async Task DownloadAsync(string baseDir, string model, IProgress<double> progress, CancellationToken ct)
    {
        var target = PathFor(baseDir, model);
        if (IsDownloaded(baseDir, model)) return;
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
            if (total > 0 && done != total)
                throw new IOException($"İndirme yarım kaldı ({done / 1048576} / {total / 1048576} MB). Tekrar deneyin.");
        }
        File.Move(part, target, overwrite: true);
    }
}
