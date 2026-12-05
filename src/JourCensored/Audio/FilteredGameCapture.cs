using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using JourCensored.Video;

namespace JourCensored.Audio;

/// <summary>
/// Oyun sesi cihazında ses çalan uygulamaları tek tek yakalayıp karıştırır; hariç tutulanlar
/// (ör. Spotify) alınmaz, yani kulaklıkta duyulur ama yayına gitmez. "Uygulamayı hariç tut" modu
/// kullanılmaz: o mod bütün cihazları kapsar ve programın CABLE Input'a giden kendi çıkışını da
/// yakalayıp yankı yapardı. Yeni açılan uygulamalar 1 sn içinde eklenir; açılamayan 10 sn'de bir yeniden denenir. Tarama ayrı iş parçacığında.
/// Çıkış: programın örnekleme hızında iç içe stereo float (<see cref="DataAvailable"/>).
/// </summary>
internal sealed class FilteredGameCapture : IDisposable
{
    private const int PollMs = 10, DiscoverMs = 1000, RetryMs = 10_000;
    // Hiçbir uygulama açılamadıysa ve bu kadar farklı uygulama ya da bu kadar deneme başarısızsa
    // uygulama yakalama bu bilgisayarda çalışmıyor sayılır (cihazın tamamına dönülür).
    private const int FailDistinctApps = 2, FailAttempts = 3;
    private readonly string _deviceId;
    private volatile string[] _excluded;
    private readonly int _rate;
    private readonly Action<string> _log;
    private readonly StreamMixer _mixer;
    // Yalnız karıştırma iş parçacığı dokunur; tarama iş parçacığı açtıklarını kuyruktan verir.
    private readonly Dictionary<int, AppLoopback> _apps = new();
    private readonly ConcurrentQueue<AppLoopback> _added = new();
    private readonly ConcurrentQueue<int> _removed = new();
    private readonly ConcurrentQueue<int> _dead = new(); // okuma hatası: tarama yeniden açsın
    // Tarama iş parçacığının durumu.
    private readonly HashSet<int> _open = new();
    // Açılamayan işlemler → son deneme zamanı: her turda değil, 10 sn'de bir yeniden denenir
    // (uygulama açılırken bir kez başarısız olan, bütün yayın boyunca dışarıda kalmasın).
    private readonly Dictionary<int, long> _failed = new();
    private readonly Dictionary<int, (string Name, long Created)> _createdCache = new();
    private readonly HashSet<int> _skipLogged = new();
    private int _failedAttempts;
    private bool _everOpened, _firstDiscovery = true;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool _splitChat;
    private volatile HashSet<int> _chatIds = new();
    private readonly Thread _thread, _scanner;
    private volatile bool _stop;
    private readonly AutoResetEvent _rescan = new(false);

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
        // Tarama ve etkinleştirme ayrı iş parçacığında: takılan bir uygulama sesi kesmesin.
        _scanner = new Thread(Scan) { IsBackground = true, Name = "uygulama-tarama" };
    }

    public void Start()
    {
        _thread.Start();
        _scanner.Start();
    }

    /// <summary>Yayın sürerken hariç tutulanları değiştirir; bir sonraki taramada (1 sn) uygulanır.</summary>
    public void SetExcluded(string[] excluded)
    {
        _excluded = excluded;
        _log($"Yayına gitmeyen uygulamalar: {(excluded.Length > 0 ? string.Join(", ", excluded) : "yok")}.");
        _rescan.Set();
    }

    private void Run()
    {
        using var sleeper = new PreciseSleep();
        var clock = Stopwatch.StartNew();
        long emitted = 0;
        try
        {
            while (!_stop)
            {
                while (_removed.TryDequeue(out int gone)) Close(gone);
                while (_added.TryDequeue(out var app))
                {
                    if (_stop) { app.Dispose(); continue; }
                    if (_apps.Remove(app.ProcessId, out var old)) old.Dispose();
                    _apps[app.ProcessId] = app;
                }
                foreach (var app in _apps.Values.ToList())
                {
                    try { app.Read((_, st) => _mixer.Push(app.ProcessId, st)); }
                    catch
                    {
                        Close(app.ProcessId); // uygulama kapandı ya da ses aygıtı değişti: tarama yeniden açar
                        _dead.Enqueue(app.ProcessId);
                        _rescan.Set();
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
            _stop = true;
            Failed?.Invoke(e.Message);
        }
        finally
        {
            foreach (var id in _apps.Keys.ToList()) Close(id);
            while (_added.TryDequeue(out var app)) app.Dispose();
        }
    }

    private void Scan()
    {
        try
        {
            while (!_stop)
            {
                if (!Discover()) return;
                _rescan.WaitOne(DiscoverMs);
            }
        }
        catch (Exception e) when (!_stop)
        {
            _log($"UYARI: Uygulama taraması durdu ({e.Message}).");
        }
    }

    /// <summary>Oturumları tarar, seçilenleri açar, gidenleri kapatır. Hiç çalışmıyorsa false.</summary>
    private bool Discover()
    {
        while (_dead.TryDequeue(out int d)) _open.Remove(d);
        List<int> pids;
        var skipped = new List<int>();
        var procs = ProcessTable();
        var created = CreationTimes(procs);
        try
        {
            using var en = new MMDeviceEnumerator();
            using var dev = en.GetDevice(_deviceId);
            var mgr = dev.AudioSessionManager;
            mgr.RefreshSessions();
            var sessions = mgr.Sessions;
            var list = new List<int>();
            for (int i = 0; i < sessions.Count; i++)
            {
                using var s = sessions[i];
                if (s.IsSystemSoundsSession || s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) continue;
                list.Add((int)s.GetProcessID);
            }
            pids = AppAudioPlan.Select(list, procs, _excluded, Environment.ProcessId, skipped, created);
        }
        catch (Exception e)
        {
            _log($"UYARI: Oyun sesi cihazındaki uygulamalar okunamadı ({e.Message}).");
            return true;
        }

        foreach (var pid in _failed.Keys.Where(p => !procs.ContainsKey(p)).ToList()) _failed.Remove(pid); // kapananlar
        var gone = _open.Where(id => !pids.Contains(id)).ToList();
        foreach (var id in gone) { _open.Remove(id); _removed.Enqueue(id); }
        var removed = gone.Where(procs.ContainsKey).Select(p => Name(procs, p)).ToList(); // kapananlar değil, çıkarılanlar
        if (removed.Count > 0) _log($"Yayından çıkarıldı: {string.Join(", ", removed)}.");
        foreach (int pid in skipped)
            if (_skipLogged.Add(pid))
                _log($"Not: {Name(procs, pid)} yayına alınmıyor: yayına gitmeyen bir uygulamayı o başlatmış, onunla birlikte alınırdı " +
                     "(kendi sesi de gitmez).");
        _chatIds = pids.Where(p => IsChatTree(procs, p)).ToHashSet();
        int opened = 0;
        string? lastError = null;
        var added = new List<int>();
        foreach (int pid in pids)
        {
            if (_stop) return false;
            if (_open.Contains(pid)) continue;
            bool retry = _failed.TryGetValue(pid, out long at);
            if (retry && _clock.ElapsedMilliseconds - at < RetryMs) continue;
            try
            {
                _added.Enqueue(AppLoopback.Start(pid, _rate));
                _open.Add(pid);
                _failed.Remove(pid);
                _everOpened = true;
                opened++;
                added.Add(pid);
            }
            catch (Exception e)
            {
                lastError = e.Message;
                _failedAttempts++;
                _failed[pid] = _clock.ElapsedMilliseconds;
                if (!retry) _log($"UYARI: {Name(procs, pid)} uygulamasının sesi yayına alınamadı ({e.Message}); 10 sn'de bir yeniden denenecek.");
            }
        }
        if (_firstDiscovery)
        {
            _firstDiscovery = false;
            string names = string.Join(", ", added.Select(p => Name(procs, p)));
            _log($"Oyun sesi uygulama uygulama yakalanıyor (yayına gitmeyen: {string.Join(", ", _excluded)}). " +
                 (names.Length > 0 ? $"Şu an: {names}." : "Şu an ses çalan uygulama yok."));
        }
        else if (opened > 0)
        {
            _log($"Yayına eklendi: {string.Join(", ", added.Select(p => Name(procs, p)))}.");
        }
        // Bir uygulamanın açılamaması (ör. korumalı oyun) cihazın tamamına dönmeye yetmez: hariç
        // tutulanlar da yayına giderdi. Yalnız hiçbir uygulama açılamıyorsa ve birkaç farklı uygulama
        // ya da tekrarlanan denemeler başarısızsa bu bilgisayarda çalışmıyor sayılır.
        if (!_everOpened && lastError is not null && (_failed.Count >= FailDistinctApps || _failedAttempts >= FailAttempts))
        {
            _log("UYARI: Uygulama sesi yakalama bu bilgisayarda hiç çalışmadı.");
            _stop = true;
            Failed?.Invoke(lastError);
            return false;
        }
        return true;
    }

    /// <summary>pid → oluşturulma zamanı (pid yeniden kullanımını ayırt etmek için; önbellekli).</summary>
    private Dictionary<int, long> CreationTimes(Dictionary<int, (int Parent, string Name)> procs)
    {
        foreach (var pid in _createdCache.Keys.Where(p => !procs.ContainsKey(p)).ToList()) _createdCache.Remove(pid);
        var map = new Dictionary<int, long>();
        foreach (var (pid, info) in procs)
        {
            if (!_createdCache.TryGetValue(pid, out var c) || c.Name != info.Name)
            {
                c = (info.Name, ProcessCreated(pid));
                _createdCache[pid] = c;
            }
            if (c.Created > 0) map[pid] = c.Created;
        }
        return map;
    }

    private static long ProcessCreated(int pid)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return 0;
        try { return GetProcessTimes(h, out long created, out _, out _, out _) ? created : 0; }
        finally { CloseHandle(h); }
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
        _rescan.Set();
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
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
}
