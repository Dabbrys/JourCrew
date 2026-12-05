namespace JourCensored.Core.Audio;

/// <summary>
/// Oyun sesi cihazında ses çalan uygulamalardan hangilerinin yayına alınacağı. Hariç tutulan
/// uygulamalar (ör. Spotify) ve onların alt işlemleri, programın kendisi ve sistem sesleri (pid 0)
/// alınmaz. Uygulama yakalama ağacı (alt işlemleriyle) aldığı için atası zaten alınan işlem atlanır;
/// altında hariç tutulan uygulama olan işlem hiç alınmaz (onu da yayına sokardı).
/// </summary>
public static class AppAudioPlan
{
    /// <summary>
    /// Yayın programları her zaman hariç: ses izleme (monitor) çıkışları yayının kendisini (CABLE) taşır,
    /// yakalanırsa ses yeniden gecikip yankı yapar.
    /// </summary>
    public static readonly string[] StreamingApps = { "tiktok live studio", "tiktoklivestudio", "obs64", "obs32", "obs", "streamlabs obs", "streamlabs desktop" };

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
    /// <param name="created">
    /// pid → oluşturulma zamanı (varsa). Windows pid'leri yeniden kullanır: kendisinden sonra oluşmuş
    /// "üst" işlem gerçek üst değildir (ör. kapanan başlatıcının pid'ini sonradan Spotify almış).
    /// </param>
    public static List<int> Select(IEnumerable<int> sessionPids, IReadOnlyDictionary<int, (int Parent, string Name)> procs,
                                   IReadOnlyCollection<string> excluded, int selfPid, ICollection<int>? skipped = null,
                                   IReadOnlyDictionary<int, long>? created = null)
    {
        var ex = new HashSet<string>(excluded.Select(Normalize).Concat(StreamingApps));
        bool Blocked(int p) => p == selfPid || (procs.TryGetValue(p, out var info) && ex.Contains(Normalize(info.Name)));
        var parents = new Dictionary<int, int>();
        foreach (var (pid, info) in procs)
            if (info.Parent != pid && info.Parent > 0 && procs.ContainsKey(info.Parent) && !NewerThan(info.Parent, pid, created))
                parents[pid] = info.Parent;
        var children = new Dictionary<int, List<int>>();
        foreach (var (pid, parent) in parents)
            (children.TryGetValue(parent, out var l) ? l : children[parent] = new()).Add(pid);
        var candidates = new List<int>();
        foreach (int pid in sessionPids.Distinct())
        {
            if (pid <= 0 || pid == selfPid) continue;
            if (Ancestry(pid, parents).Any(Blocked)) continue;
            if (Descendants(pid, children).Any(Blocked)) { skipped?.Add(pid); continue; }
            candidates.Add(pid);
        }
        var set = candidates.ToHashSet();
        return candidates.Where(pid => !Ancestry(pid, parents).Skip(1).Any(set.Contains)).ToList();
    }

    private static bool NewerThan(int parent, int child, IReadOnlyDictionary<int, long>? created) =>
        created is not null && created.TryGetValue(parent, out long p) && created.TryGetValue(child, out long c) && p > c;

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
    private static IEnumerable<int> Ancestry(int pid, Dictionary<int, int> parents)
    {
        for (int i = 0; i < 64 && pid > 0; i++)
        {
            yield return pid;
            if (!parents.TryGetValue(pid, out pid)) yield break;
        }
    }
}
