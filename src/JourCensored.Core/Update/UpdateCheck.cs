using System.Text.Json;

namespace JourCensored.Core.Update;

/// <summary>GitHub Releases'ten yeni sürüm denetimi (ağ yok; yalnız ayrıştırma ve karşılaştırma).</summary>
public static class UpdateCheck
{
    public const string Repo = "Dabbrys/JourCrew";
    public const string LatestUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
    public const string ZipName = "JourCensored.zip";

    public sealed record Release(string Tag, Version Version, string ZipUrl);

    /// <summary>"v1.2.0" / "1.2.0" → 1.2.0; olmazsa null.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var t = tag.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>Etiketteki sürüm şu ankinden yeni mi (yalnız ilk üç parça karşılaştırılır).</summary>
    public static bool IsNewer(Version current, string? tag)
    {
        var v = ParseTag(tag);
        if (v is null) return false;
        var cur = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        return v > cur;
    }

    /// <summary>
    /// releases/latest yanıtından etiket ve zip adresi. Zip yalnız bu deponun github.com indirme
    /// adresinden (HTTPS) kabul edilir; başka bir yere yönlendiren yanıt yok sayılır.
    /// </summary>
    public static Release? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.GetString() is not { } tag) return null;
            var version = ParseTag(tag);
            if (version is null || !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            foreach (var a in assets.EnumerateArray())
            {
                if (a.TryGetProperty("name", out var n) && n.GetString() == ZipName &&
                    a.TryGetProperty("browser_download_url", out var u) && u.GetString() is { } url &&
                    url.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.OrdinalIgnoreCase))
                    return new Release(tag, version, url);
            }
            return null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            // Beklenmeyen türde alan (ör. sayı olan tag_name) veya dizi kökü: güncelleme yok say.
            return null;
        }
    }
}
