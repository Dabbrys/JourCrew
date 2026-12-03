using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using YayinSansuru.Core;

namespace YayinSansuru;

/// <summary>
/// GitHub Releases'ten yeni sürümü denetler ve kurar. Kurulum: zip geçici klasöre indirilip açılır,
/// program kapanınca küçük bir betik dosyaları exe'nin klasörüne kopyalar ve programı yeniden açar.
/// Ayarlar, kelime listeleri ve modeller kopyalanmaz (zipte de yoklar), yani korunur.
/// </summary>
public static class Updater
{
    /// <summary>Betik kopyalayamazsa buraya yazar; program açılınca kullanıcıya söyler.</summary>
    public static string FailedMarker => Path.Combine(Path.GetTempPath(), "JourCensoredUpdate", "basarisiz.txt");

    /// <summary>Son güncelleme yarım kaldıysa true (işaret silinir).</summary>
    public static bool ConsumeFailure()
    {
        try
        {
            if (!File.Exists(FailedMarker)) return false;
            File.Delete(FailedMarker);
            return true;
        }
        catch { return false; }
    }

    public static Version Current => typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0);

    private static HttpClient Client(TimeSpan timeout)
    {
        var c = new HttpClient { Timeout = timeout };
        // GitHub API User-Agent ister; kişisel bilgi yok, yalnız program adı/sürümü.
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("JourCensored", Current.ToString(3)));
        return c;
    }

    /// <summary>Yeni sürüm varsa döndürür; yoksa veya ağ/yanıt hatasında null (sessiz).</summary>
    public static async Task<UpdateCheck.Release?> CheckAsync()
    {
        try
        {
            using var c = Client(TimeSpan.FromSeconds(5));
            c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            var json = await c.GetStringAsync(UpdateCheck.LatestUrl).ConfigureAwait(false);
            var r = UpdateCheck.Parse(json);
            return r is not null && UpdateCheck.IsNewer(Current, r.Tag) ? r : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// İndirir, açar ve güncelleme betiğini başlatır. Dönünce çağıran program hemen kapanmalı:
    /// betik bu işlemin bitmesini bekleyip dosyaları kopyalar.
    /// </summary>
    public static async Task InstallAsync(UpdateCheck.Release release, IProgress<double> progress, CancellationToken ct)
    {
        var work = Path.Combine(Path.GetTempPath(), "JourCensoredUpdate");
        if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        Directory.CreateDirectory(work);
        var zip = Path.Combine(work, UpdateCheck.ZipName);

        using (var c = Client(TimeSpan.FromMinutes(15)))
        using (var resp = await c.GetAsync(release.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = File.Create(zip);
            var buf = new byte[1 << 16];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                done += n;
                if (total > 0) progress.Report((double)done / total);
            }
        }

        var unpacked = Path.Combine(work, "yeni");
        ZipFile.ExtractToDirectory(zip, unpacked);
        // GitHub Actions artifact'ı gibi iç içe zip gelirse içteki zip'i aç.
        if (!File.Exists(Path.Combine(unpacked, "JourCensored.exe")) &&
            Directory.GetFiles(unpacked, "*.zip") is [var inner])
        {
            var unpacked2 = Path.Combine(work, "yeni2");
            ZipFile.ExtractToDirectory(inner, unpacked2);
            unpacked = unpacked2;
        }
        if (!File.Exists(Path.Combine(unpacked, "JourCensored.exe")))
            throw new InvalidOperationException("İndirilen pakette JourCensored.exe yok.");

        var appDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        int pid = Environment.ProcessId;
        var script = Path.Combine(work, "update.cmd");
        // chcp 65001: klasör adında Türkçe harf (ör. Masaüstü) olabilir; sonraki satırlar UTF-8 okunur.
        var cmd = new StringBuilder()
            .AppendLine("@echo off")
            .AppendLine("chcp 65001 >nul")
            .AppendLine(":wait")
            .AppendLine($"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul && (ping -n 2 127.0.0.1 >nul & goto wait)")
            // Antivirüs dosyayı kısa süre kilitleyebilir: 30 kez dene. 8 ve üstü robocopy hatasıdır.
            .AppendLine($"robocopy \"{unpacked}\" \"{appDir}\" /E /R:30 /W:1 /XF config.json yasakli_kelimeler.txt izinli_kelimeler.txt /XD models logs /NP /LOG:\"{Path.Combine(work, "robocopy.log")}\"")
            .AppendLine($"if errorlevel 8 echo hata> \"{FailedMarker}\"")
            .AppendLine($"start \"\" \"{Path.Combine(appDir, "JourCensored.exe")}\"")
            .ToString();
        await File.WriteAllTextAsync(script, cmd, new UTF8Encoding(false), ct).ConfigureAwait(false);

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{script}\"\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = work,
        });
    }
}
