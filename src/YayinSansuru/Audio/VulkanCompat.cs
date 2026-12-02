using System.Runtime.InteropServices;
using Vortice.DXGI;

namespace YayinSansuru.Audio;

/// <summary>
/// AMD ekran kartlarında Whisper'ın Vulkan hesaplaması için uyumluluk modu. Yeni AMD kartlarda
/// (ör. RDNA4 / RX 9070 XT) ve sürücülerde hızlandırılmış matris komutları (cooperative matrix)
/// takılmalara yol açabiliyor; kart kilitlenince oyun görüntüsü de donar. Bu komutlar kapatılır
/// (Whisper biraz yavaşlar, kararlı çalışır).
/// </summary>
internal static class VulkanCompat
{
    // ggml, değişkeni C çalışma zamanının getenv tablosundan okur; .NET'in SetEnvironmentVariable'ı
    // o tabloyu güncellemez. Bu yüzden ucrt'nin _wputenv_s'i de çağrılır.
    [DllImport("ucrtbase.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
    private static extern int _wputenv_s(string name, string value);

    private static bool s_applied;

    /// <summary>Sistemde AMD ekran kartı varsa (Whisper yüklenmeden ÖNCE çağrılmalı) uyumluluk modunu açar.</summary>
    public static void ApplyIfAmd(Action<string> log)
    {
        if (s_applied) return;
        s_applied = true;
        try
        {
            if (!HasAmdGpu(out var name)) return;
            foreach (var v in new[] { "GGML_VK_DISABLE_COOPMAT", "GGML_VK_DISABLE_COOPMAT2" })
            {
                Environment.SetEnvironmentVariable(v, "1");
                try { _wputenv_s(v, "1"); } catch { }
            }
            log($"AMD ekran kartı ({name}): Whisper Vulkan uyumluluk modu açık (donmaları önlemek için).");
        }
        catch (Exception e)
        {
            log($"UYARI: Ekran kartı denetlenemedi: {e.Message}");
        }
    }

    private static bool HasAmdGpu(out string name)
    {
        name = "";
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint i = 0; factory.EnumAdapters1(i, out var adapter).Success; i++)
        {
            using (adapter)
            {
                var d = adapter.Description1;
                if (d.VendorId == 0x1002 && (d.Flags & AdapterFlags.Software) == 0)
                {
                    name = d.Description;
                    return true;
                }
            }
        }
        return false;
    }
}
