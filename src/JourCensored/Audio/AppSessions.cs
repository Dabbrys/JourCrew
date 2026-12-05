using System.Diagnostics;
using NAudio.CoreAudioApi.Interfaces;

namespace JourCensored.Audio;

/// <summary>Bir çıkış cihazında ses oturumu olan uygulamalar (Ses sayfasındaki seçim listesi için).</summary>
public static class AppSessions
{
    /// <summary>İşlem adları ("Spotify", "Discord"); sistem sesleri ve bu program hariç. Hata olursa boş.</summary>
    public static List<string> On(string deviceName)
    {
        var names = new List<string>();
        try
        {
            using var dev = Devices.FindSpeaker(deviceName);
            var mgr = dev.AudioSessionManager;
            mgr.RefreshSessions();
            var sessions = mgr.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                if (s.IsSystemSoundsSession || s.State == AudioSessionState.AudioSessionStateExpired) continue;
                int pid = (int)s.GetProcessID;
                if (pid <= 0 || pid == Environment.ProcessId) continue;
                try
                {
                    using var p = Process.GetProcessById(pid);
                    if (!names.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase)) names.Add(p.ProcessName);
                }
                catch { /* işlem kapandı */ }
            }
        }
        catch { }
        return names;
    }
}
