using NAudio.CoreAudioApi;

namespace JourCensored.Audio;

/// <summary>WASAPI ses cihazlarını listeleme ve ada göre bulma.</summary>
public static class Devices
{
    public static List<string> Microphones() => List(DataFlow.Capture);
    public static List<string> Speakers() => List(DataFlow.Render);

    private static List<string> List(DataFlow flow)
    {
        using var en = new MMDeviceEnumerator();
        return en.EnumerateAudioEndPoints(flow, DeviceState.Active).Select(d => d.FriendlyName).ToList();
    }

    public static MMDevice FindMic(string? name) => Find(DataFlow.Capture, name, "Mikrofon");
    public static MMDevice FindSpeaker(string? name) => Find(DataFlow.Render, name, "Çıkış cihazı");

    /// <summary>Boş ad = Windows varsayılanı. Ad parçası, büyük/küçük harf duyarsız.</summary>
    private static MMDevice Find(DataFlow flow, string? name, string kind)
    {
        var en = new MMDeviceEnumerator();
        if (string.IsNullOrWhiteSpace(name))
        {
            try { return en.GetDefaultAudioEndpoint(flow, Role.Multimedia); }
            catch (Exception e) { throw new InvalidOperationException($"{kind}: varsayılan cihaz yok ({e.Message})"); }
        }
        return en.EnumerateAudioEndPoints(flow, DeviceState.Active)
                   .FirstOrDefault(d => d.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException($"{kind} bulunamadı: '{name}'");
    }
}
