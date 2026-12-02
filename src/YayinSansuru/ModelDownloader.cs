using System.IO.Compression;

namespace YayinSansuru;

/// <summary>Vosk Türkçe konuşma tanıma modelini indirir (~35 MB).</summary>
public static class ModelDownloader
{
    public const string ModelName = "vosk-model-small-tr-0.3";
    public static readonly string Url = $"https://alphacephei.com/vosk/models/{ModelName}.zip";

    public static async Task<string> DownloadAsync(string modelsDir, IProgress<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(modelsDir);
        var target = Path.Combine(modelsDir, ModelName);
        if (Core.ModelFiles.LooksValid(target)) return target;
        if (Directory.Exists(target)) Directory.Delete(target, true); // yarım kalmış indirme
        var zip = target + ".zip";
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
        using (var resp = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(zip);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress.Report((double)done / total);
            }
        }
        var tmp = target + ".tmp";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        ZipFile.ExtractToDirectory(zip, tmp);
        // Zip'in içinde model klasörü var; tek klasörse onu hedefe taşı.
        var inner = Directory.GetDirectories(tmp);
        Directory.Move(inner.Length == 1 && Directory.GetFiles(tmp).Length == 0 ? inner[0] : tmp, target);
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        File.Delete(zip);
        return target;
    }
}
