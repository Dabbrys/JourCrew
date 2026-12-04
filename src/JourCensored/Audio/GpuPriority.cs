using System.Runtime.InteropServices;

namespace JourCensored.Audio;

/// <summary>
/// Windows ekran kartı zamanlayıcısında bir işlemin önceliği (DirectX, Vulkan, hepsi için geçerli).
/// Whisper işlemi düşük öncelikte çalışınca kart aynı anda iş alırsa önce oyunun karesi çizilir;
/// Whisper boşluklarda ilerler. AMD'de Whisper (Vulkan) oyunla yarışıp fps'i düşürüyordu.
/// </summary>
internal static class GpuPriority
{
    private const int BelowNormal = 1; // D3DKMT_SCHEDULINGPRIORITYCLASS_BELOW_NORMAL

    public static bool Lower(IntPtr process)
    {
        try { return D3DKMTSetProcessSchedulingPriorityClass(process, BelowNormal) >= 0; }
        catch { return false; } // eski Windows / dışa aktarım yok
    }

    [DllImport("gdi32.dll")] private static extern int D3DKMTSetProcessSchedulingPriorityClass(IntPtr process, int priority);
}
