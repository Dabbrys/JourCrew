using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using JourCensored.Video;

namespace JourCensored.Audio;

/// <summary>
/// Oyun sesi cihazında ses çalan uygulamaları tek tek yakalayıp karıştırır; hariç tutulanlar
/// (ör. Spotify) alınmaz, yani kulaklıkta duyulur ama yayına gitmez. "Uygulamayı hariç tut" modu
/// kullanılmaz: o mod bütün cihazları kapsar ve programın CABLE Input'a giden kendi çıkışını da
/// yakalayıp yankı yapardı. Yeni açılan uygulamalar 1 sn içinde eklenir; açılamayan 10 sn'de bir yeniden denenir.
/// Çıkış: programın örnekleme hızında iç içe stereo float (<see cref="DataAvailable"/>).
/// </summary>
internal sealed class FilteredGameCapture : IDisposable
{
    private const int PollMs = 10, DiscoverMs = 1000, RetryMs = 10_000;
    private readonly string _deviceId;
    private volatile string[] _excluded;
    private readonly HashSet<int> _skipLogged = new();
    private readonly int _rate;
    private readonly Action<string> _log;
    private readonly StreamMixer _mixer;
    private readonly Dictionary<int, AppLoopback> _apps = new();
    // Açılamayan işlemler → son deneme zamanı: her turda değil, 10 sn'de bir yeniden denenir
    // (uygulama açılırken bir kez başarısız olan, bütün yayın boyunca dışarıda kalmasın).
    private readonly Dictionary<int, long> _failed = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool _splitChat;
    private HashSet<int> _chatIds = new();
    private readonly Thread _thread;
    private volatile bool _stop;
    private bool _firstDiscovery = true;

    /// <summary>(diğer uygulamalar, sohbet) — sohbet yalnız ayrı istenince dolu, yoksa null.</summary>
    public event Action<float[], float[]?>? DataAvailable;
    /// <summary>Uygulama sesi yakalama hiç çalışmadı: çağıran eski yönteme (cihazın tamamı) dönmeli.</summary>
    public event Action<string>? Failed;

    /// <param name="splitChat">Discord'u ayrı akış olarak ver (yalnız onu sansürlemek için).</param>
    public FilteredGameCapture(string deviceId, string[] excluded, int rate, Action<string> log, bool splitChat = false)
    {
        _splitChat = splitChat;
        _deviceId = deviceId;
        _excluded = excluded;
        _rate = rate;
        _log = log;
        _mixer = new StreamMixer(rate / 10); // en fazla 100 ms birikir
        _thread = new Thread(Run) { IsBackground = true, Name = "uygulama-sesi", Priority = ThreadPriority.AboveNormal };
    }

    public void Start() => _thread.Start();

    /// <summary>Yayın sürerken hariç tutulanları değiştirir; bir sonraki taramada (1 sn) uygulanır.</summary>
    public void SetExcluded(string[] excluded)
    {
        _excluded = excluded;
        _log($"Yayına gitmeyen uygulamalar: {(excluded.Length > 0 ? string.Join(", ", excluded) : "yok")}.");
    }

    private void Run()
    {
        using var sleeper = new PreciseSleep();
        var clock = Stopwatch.StartNew();
        long emitted = 0;
        long lastDiscover = -DiscoverMs;
        try
        {
            while (!_stop)
            {
                if (clock.ElapsedMilliseconds - lastDiscover >= DiscoverMs)
                {
                    lastDiscover = clock.ElapsedMilliseconds;
                    if (!Discover()) return;
                }
                foreach (var app in _apps.Values.ToList())
                {
                    try { app.Read((_, st) => _mixer.Push(app.ProcessId, st)); }
                    catch
                    {
                        Close(app.ProcessId); // uygulama kapandı ya da ses aygıtı değişti: bir sonraki taramada (1 sn) yeniden açılır
                        lastDiscover = Math.Min(lastDiscover, clock.ElapsedMilliseconds - DiscoverMs + 200);
                    }
                }
                // Saate göre sabit tempoda karıştır: susan uygulama boşluk değil sessizlik verir.
                long due = (long)(clock.Elapsed.TotalSeconds * _rate) - emitted;
                if (due > 0)
                {
                    int n = (int)Math.Min(due, _rate / 5);
                    emitted += due; // 200 ms'den uzun takılmada aradaki atlanır (gecikme birikmesin)
                    if (_splitChat) DataAvailable?.Invoke(_mixer.Mix(n, _chatIds, out var chat), chat);
                    else DataAvailable?.Invoke(_mixer.Mix(n), null);
                }
                sleeper.Sleep(PollMs);
            }
        }
        catch (Exception e) when (!_stop)
        {
            _log($"HATA: Uygulama sesi yakalama durdu ({e.Message}).");
            Failed?.Invoke(e.Message);
        }
        finally
        {
            foreach (var id in _apps.Keys.ToList()) Close(id);
        }
    }

    /// <summary>Oturumları tarar, seçilenleri açar, gidenleri kapatır. Hiç çalışmıyorsa false.</summary>
    private bool Discover()
    {
        List<int> pids;
        var skipped = new List<int>();
        var procs = ProcessTable();
        try
        {
            using var en = new MMDeviceEnumerator();
            var dev = en.GetDevice(_deviceId);
            var mgr = dev.AudioSessionManager;
            mgr.RefreshSessions();
            var sessions = mgr.Sessions;
            var list = new List<int>();
            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                if (s.IsSystemSoundsSession || s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) continue;
                list.Add((int)s.GetProcessID);
            }
            pids = AppAudioPlan.Select(list, procs, _excluded, Environment.ProcessId, skipped);
        }
        catch (Exception e)
        {
            _log($"UYARI: Oyun sesi cihazındaki uygulamalar okunamadı ({e.Message}).");
            return true;
        }

        var gone = _apps.Keys.Where(id => !pids.Contains(id)).ToList();
        foreach (var id in gone) Close(id);
        var removed = gone.Where(procs.ContainsKey).Select(p => Name(procs, p)).ToList(); // kapananlar değil, çıkarılanlar
        if (removed.Count > 0) _log($"Yayından çıkarıldı: {string.Join(", ", removed)}.");
        foreach (int pid in skipped)
            if (_skipLogged.Add(pid))
                _log($"Not: {Name(procs, pid)} yayına alınmıyor: yayına gitmeyen bir uygulamayı o başlatmış, onunla birlikte alınırdı " +
                     "(kendi sesi de gitmez).");
        _chatIds = pids.Where(p => IsChatTree(procs, p)).ToHashSet();
        int opened = 0, errors = 0;
        string? lastError = null;
        var added = new List<int>();
        foreach (int pid in pids)
        {
            if (_apps.ContainsKey(pid)) continue;
            bool retry = _failed.TryGetValue(pid, out long at);
            if (retry && _clock.ElapsedMilliseconds - at < RetryMs) continue;
            try
            {
                _apps[pid] = AppLoopback.Start(pid, _rate);
                _failed.Remove(pid);
                opened++;
                added.Add(pid);
            }
            catch (Exception e)
            {
                errors++;
                lastError = e.Message;
                _failed[pid] = _clock.ElapsedMilliseconds;
                if (!retry) _log($"UYARI: {Name(procs, pid)} uygulamasının sesi yayına alınamadı ({e.Message}); 10 sn'de bir yeniden denenecek.");
            }
        }
        if (_firstDiscovery)
        {
            _firstDiscovery = false;
            string names = string.Join(", ", _apps.Keys.Select(p => Name(procs, p)));
            _log($"Oyun sesi uygulama uygulama yakalanıyor (yayına gitmeyen: {string.Join(", ", _excluded)}). " +
                 (names.Length > 0 ? $"Şu an: {names}." : "Şu an ses çalan uygulama yok."));
            if (opened == 0 && errors > 0)
            {
                Failed?.Invoke(lastError ?? "uygulama sesi yakalanamadı");
                return false;
            }
        }
        else if (opened > 0)
        {
            _log($"Yayına eklendi: {string.Join(", ", added.Select(p => Name(procs, p)))}.");
        }
        return true;
    }

    /// <summary>İşlem ya da atalarından biri Discord mu.</summary>
    private static bool IsChatTree(IReadOnlyDictionary<int, (int Parent, string Name)> procs, int pid)
    {
        for (int i = 0; i < 64 && procs.TryGetValue(pid, out var p); i++)
        {
            if (AppAudioPlan.IsChat(p.Name)) return true;
            if (p.Parent == pid) break;
            pid = p.Parent;
        }
        return false;
    }

    private void Close(int pid)
    {
        if (_apps.Remove(pid, out var app)) app.Dispose();
        _mixer.Remove(pid);
    }

    private static string Name(IReadOnlyDictionary<int, (int Parent, string Name)> procs, int pid) =>
        procs.TryGetValue(pid, out var p) ? Path.GetFileNameWithoutExtension(p.Name) : $"işlem {pid}";

    public void Dispose()
    {
        _stop = true;
        if (Thread.CurrentThread != _thread && _thread.IsAlive) _thread.Join(2000);
    }

    // ------------------------------------------------------------------ işlem tablosu

    /// <summary>pid → (üst pid, exe adı): hariç tutulan uygulamanın alt işlemlerini tanımak için.</summary>
    private static Dictionary<int, (int Parent, string Name)> ProcessTable()
    {
        var map = new Dictionary<int, (int, string)>();
        IntPtr snap = CreateToolhelp32Snapshot(0x2 /* TH32CS_SNAPPROCESS */, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
        try
        {
            var e = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
                map[(int)e.ProcessId] = ((int)e.ParentProcessId, e.ExeFile);
        }
        finally { CloseHandle(snap); }
        return map;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint Size, Usage, ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int PriClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr snap, ref ProcessEntry32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr snap, ref ProcessEntry32 e);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
