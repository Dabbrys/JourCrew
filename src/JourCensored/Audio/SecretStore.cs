using System.Security.Cryptography;
using System.Text;

namespace JourCensored.Audio;

/// <summary>
/// API anahtarını ayar dosyasında açık yazmadan saklar (Windows DPAPI, yalnız bu Windows
/// kullanıcısı çözebilir). Ayar dosyası paylaşılsa veya kopyalansa anahtar okunamaz.
/// </summary>
public static class SecretStore
{
    private const string Prefix = "dpapi:";

    public static string Protect(string secret)
    {
        secret = secret.Trim();
        if (secret.Length == 0) return "";
        var blob = ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(blob);
    }

    /// <summary>Çözülemezse (başka kullanıcı/bilgisayar) boş döner.</summary>
    public static string Unprotect(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return "";
        try
        {
            var raw = ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return "";
        }
    }
}
