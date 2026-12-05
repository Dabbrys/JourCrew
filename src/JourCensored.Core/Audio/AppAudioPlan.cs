namespace JourCensored.Core.Audio;

/// <summary>
/// Oyun sesi cihazında ses çalan uygulamalardan hangilerinin yayına alınacağı. Hariç tutulan
/// uygulamalar (ör. Spotify) ve onların alt işlemleri, programın kendisi ve sistem sesleri (pid 0)
/// alınmaz. Uygulama yakalama ağacı (alt işlemleriyle) aldığı için atası zaten alınan işlem atlanır;
/// altında hariç tutulan uygulama olan işlem hiç alınmaz (onu da yayına sokardı).
/// </summary>
public static class AppAudioPlan
{
    /// <summary>"Spotify, chrome.exe; Discord" → ["spotify", "chrome", "discord"].</summary>
    public static string[] ParseNames(string text) =>
        text.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize).Where(n => n.Length > 0).Distinct().ToArray();

    /// <summary>Sohbet uygulaması mı (Discord, Discord PTB/Canary): "yalnız Discord" sansürü için.</summary>
    public static bool IsChat(string processName) => Normalize(processName).StartsWith("discord", StringComparison.Ordinal);

    private static string Normalize(string name)
    {
        name = name.Trim().ToLowerInvariant();
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name[..^4] : name;
    }

    /// <param name="sessionPids">Oyun sesi cihazındaki ses oturumlarının işlemleri.</param>
    /// <param name="procs">pid → (üst pid, işlem adı).</param>
    /// <param name="skipped">
    /// Ağacının altında hariç tutulan uygulama (ya da programın kendisi) olduğu için alınmayanlar.
    /// Yakalama ağacı bütünüyle alır; ör. Spotify'ı başlatan Steam/Explorer alınsa Spotify da yayına giderdi.
    /// </param>
    public static List<int> Select(IEnumerable<int> sessionPids, IReadOnlyDictionary<int, (int Parent, string Name)> procs,
                                   IReadOnlyCollection<string> excluded, int selfPid, ICollection<int>? skipped = null)
    {
        var ex = new HashSet<string>(excluded.Select(Normalize));
        bool Blocked(int p) => p == selfPid || (procs.TryGetValue(p, out var info) && ex.Contains(Normalize(info.Name)));
        var children = new Dictionary<int, List<int>>();
        foreach (var (pid, info) in procs)
            if (info.Parent != pid)
                (children.TryGetValue(info.Parent, out var l) ? l : children[info.Parent] = new()).Add(pid);
        var candidates = new List<int>();
        foreach (int pid in sessionPids.Distinct())
        {
            if (pid <= 0 || pid == selfPid) continue;
            if (Ancestry(pid, procs).Any(Blocked)) continue;
            if (Descendants(pid, children).Any(Blocked)) { skipped?.Add(pid); continue; }
            candidates.Add(pid);
        }
        var set = candidates.ToHashSet();
        return candidates.Where(pid => !Ancestry(pid, procs).Skip(1).Any(set.Contains)).ToList();
    }

    /// <summary>İşlemin alt işlemleri, torunları dahil (kendisi hariç; döngüye karşı korumalı).</summary>
    private static IEnumerable<int> Descendants(int pid, Dictionary<int, List<int>> children)
    {
        var seen = new HashSet<int> { pid };
        var stack = new Stack<int>();
        stack.Push(pid);
        while (stack.Count > 0)
            if (children.TryGetValue(stack.Pop(), out var kids))
                foreach (int k in kids)
                    if (seen.Add(k)) { yield return k; stack.Push(k); }
    }

    /// <summary>İşlemin kendisi ve ataları (döngüye karşı en fazla 64 adım).</summary>
    private static IEnumerable<int> Ancestry(int pid, IReadOnlyDictionary<int, (int Parent, string Name)> procs)
    {
        for (int i = 0; i < 64 && pid > 0; i++)
        {
            yield return pid;
            if (!procs.TryGetValue(pid, out var info) || info.Parent == pid) yield break;
            pid = info.Parent;
        }
    }
}
