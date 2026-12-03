using System.Diagnostics;
using System.Runtime.InteropServices;
using JourCensored.Core;

namespace JourCensored.Audio;

/// <summary>
/// Whisper'ı ayrı işlemde (<see cref="WhisperWorker"/>) çalıştıran konuşma tanıma.
/// Ekran kartı sürücüsü veya whisper.cpp çökerse ana program (ses, görüntü, yayın) kapanmaz:
/// tanıma geride kaldığı için bekçi mikrofonu susturur, Whisper yeniden başlatılır ve yetişince ses açılır.
/// Ekran kartında üst üste çökerse işlemciye geçilir (<see cref="WorkerRestartPolicy"/>).
/// </summary>
public sealed class RemoteWhisperSpotter : ISpotter
{
    private const int Rate = ISpotter.Rate;
    /// <summary>Model yükleme + ekran kartı ısınması (ilk açılışta Vulkan derlemesi uzun sürebilir).</summary>
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromMinutes(3);

    private readonly string _model, _wordsFile, _allowFile;
    private readonly int _delayMs;
    private readonly bool _transcript;
    private readonly Action<string, double, double> _onHit;
    private readonly Action<string> _log;
    private readonly WorkerRestartPolicy _policy = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _lock = new();

    private Worker? _worker;           // ses gönderilen (hazır) işlem; yeniden başlarken null
    private long _fed;                 // şimdiye kadar gelen toplam örnek
    private bool _gpu;
    private volatile bool _disposed;
    private double _downSince = -1;    // işlem kapalıyken: kapanma anı (sn, _clock)
    private double _downBacklog;

    public event Action<string>? Failed;
    public event Action<double, double>? Extended;
    public string Description { get; private set; } = "Whisper";
    public bool OnGpu { get; private set; }
    public double WindowSeconds { get; private set; }
    public (double Before, double After) ExtraPadSec { get; private set; }

    /// <summary>Test için: kaç kez hazır hale geldi (yeniden başlatmalar dahil).</summary>
    public int Starts { get; private set; }

    public RemoteWhisperSpotter(string modelPath, string wordsFile, string allowFile, bool useGpu,
                                Action<string, double, double> onHit, Action<string> log,
                                int delayMs = 0, bool logTranscript = false)
    {
        if (!File.Exists(modelPath))
            throw new InvalidOperationException("Whisper modeli indirilmedi. Sansür sekmesinden modeli indirin.");
        _model = modelPath;
        _wordsFile = Path.GetFullPath(wordsFile);
        _allowFile = Path.GetFullPath(allowFile);
        _delayMs = delayMs;
        _transcript = logTranscript;
        _onHit = onHit;
        _log = log;
        _gpu = useGpu;

        // İlk açılış: ekran kartında çökerse bir kez daha, sonra işlemcide dene (eskiden program kapanıyordu).
        while (true)
        {
            var w = StartWorker(_gpu, out var error, out bool crashed);
            if (w is not null)
            {
                Activate(w);
                return;
            }
            if (!_gpu) throw new InvalidOperationException(error);
            // Yerel çökme bir kez daha ekran kartında denenir; düzgün hata (ör. bellek yetmedi) hemen işlemciye.
            bool retryGpu = crashed && _policy.OnCrash(true, _clock.Elapsed).UseGpu;
            _log(retryGpu ? $"UYARI: {error}. Ekran kartında yeniden deneniyor."
                          : $"UYARI: {error}. Whisper işlemcide başlatılıyor.");
            _gpu = retryGpu;
        }
    }

    private void Activate(Worker w)
    {
        lock (_lock)
        {
            // Bu işlemin zaman sıfırı: şu ana kadar gelen ses (hazır olana kadar gelen işlenmedi; bekçi susturdu).
            w.BaseSamples = _fed;
            _worker = w;
            _downSince = -1;
        }
        OnGpu = w.OnGpu;
        WindowSeconds = w.WindowSeconds;
        ExtraPadSec = w.Pad;
        Description = w.Description;
        Starts++;
        w.Exited += code => OnWorkerExited(w, code);
        if (w.HasExited) OnWorkerExited(w, w.ExitCodeOrMinus1); // olaydan önce kapandıysa kaçırma
    }

    /// <summary>Whisper işlemini başlatır ve hazır olmasını bekler; olmazsa null ve nedeni.</summary>
    private Worker? StartWorker(bool gpu, out string error, out bool crashed)
    {
        crashed = false;
        Worker w;
        try
        {
            w = new Worker(this, gpu);
        }
        catch (Exception e)
        {
            error = $"Whisper işlemi başlatılamadı: {e.Message}";
            return null;
        }
        if (w.WaitReady(ReadyTimeout, out error, out crashed)) return w;
        w.Kill();
        return null;
    }

    private void OnWorkerExited(Worker w, int code)
    {
        if (_disposed) return;
        lock (_lock)
        {
            if (!ReferenceEquals(_worker, w)) return;
            _worker = null;
            _downSince = _clock.Elapsed.TotalSeconds;
            _downBacklog = w.Backlog;
        }
        _log($"HATA: Whisper işlemi beklenmedik şekilde kapandı ({ExitText(code)}). Program açık kalıyor; " +
             "sansür yeniden başlayana kadar mikrofon güvenlik için susturulur.");
        foreach (var l in w.LastNativeLines()) _log("  tanı: " + l);
        var d = _policy.OnCrash(w.Gpu, _clock.Elapsed);
        if (!d.Restart)
        {
            Failed?.Invoke("Whisper 10 dakikada 5 kez çöktü");
            return;
        }
        if (w.Gpu && !d.UseGpu)
            _log("UYARI: Whisper ekran kartında tekrar çöktü; bu oturumda işlemcide çalışacak (ekran kartı sürücüsünü güncelleyin).");
        _gpu = d.UseGpu;
        new Thread(() => Restart()) { IsBackground = true, Name = "whisper-yeniden" }.Start();
    }

    private void Restart()
    {
        while (!_disposed)
        {
            var w = StartWorker(_gpu, out var error, out _);
            if (_disposed) { w?.Kill(); return; }
            if (w is not null)
            {
                Activate(w);
                _log($"Whisper yeniden başladı: {w.Description}.");
                return;
            }
            _log($"HATA: {error}");
            var d = _policy.OnCrash(_gpu, _clock.Elapsed);
            if (!d.Restart)
            {
                Failed?.Invoke(error);
                return;
            }
            _gpu = d.UseGpu;
        }
    }

    private static string ExitText(int code) => code switch
    {
        unchecked((int)0xC0000005) => "bellek erişim hatası 0xC0000005",
        unchecked((int)0xC0000409) => "yerel kod hatası 0xC0000409",
        unchecked((int)0xC00000FD) => "yığın taşması",
        3 => "whisper.cpp durdu (abort)",
        _ => $"çıkış kodu 0x{code:X8}",
    };

    public void Feed(float[] mono16k)
    {
        Worker? w;
        lock (_lock)
        {
            _fed += mono16k.Length;
            w = _worker;
        }
        if (w is null) return;
        // 10 sn hiç mesaj yok: işlem dondu (ör. ekran kartı sürücüsü takıldı). Kapat; yeniden başlar.
        if (w.SilenceSeconds > 10) w.Kill();
        else w.Send(mono16k);
    }

    public double BacklogSeconds
    {
        get
        {
            lock (_lock)
            {
                if (_worker is { } w) return w.Backlog + w.SilenceSeconds;
                // Kapalıyken geride kalma artar: bekçi mikrofonu susturur.
                return _downSince < 0 ? 0 : _downBacklog + (_clock.Elapsed.TotalSeconds - _downSince);
            }
        }
    }

    /// <summary>Test için: Whisper işlemini öldürür (çökme benzetimi).</summary>
    internal void KillWorkerForTest()
    {
        Worker? w;
        lock (_lock) w = _worker;
        w?.Kill();
    }

    public void Dispose()
    {
        _disposed = true;
        Worker? w;
        lock (_lock) { w = _worker; _worker = null; }
        w?.Close();
    }

    // ------------------------------------------------------------------ tek bir Whisper işlemi

    private sealed class Worker
    {
        private readonly RemoteWhisperSpotter _owner;
        private readonly Process _p;
        private readonly Stream _stdin;
        private readonly ManualResetEventSlim _ready = new();
        private readonly Queue<string> _native = new();
        private readonly object _sendLock = new();
        /// <summary>Mikrofon iş parçacığı boruya yazarken beklemesin: ses kuyruğa, ayrı iş parçacığı yazar.</summary>
        private readonly System.Collections.Concurrent.BlockingCollection<float[]> _out = new(boundedCapacity: 1000);
        private bool _crashedLoading;
        private readonly Stopwatch _sinceMsg = Stopwatch.StartNew();
        private string? _failure;
        private volatile bool _closing;
        private volatile bool _broken;

        public bool Gpu { get; }
        /// <summary>Bu işlemin zaman sıfırı: başladığında ana programa gelmiş örnek sayısı.</summary>
        public long BaseSamples { get; set; }
        public bool OnGpu { get; private set; }
        public double WindowSeconds { get; private set; }
        public (double, double) Pad { get; private set; }
        public string Description { get; private set; } = "Whisper";
        public double Backlog { get; private set; }
        /// <summary>Son mesajdan beri geçen süre (normalde ≤ 0,1 sn); donarsa artar ve geride kalmaya eklenir.</summary>
        public double SilenceSeconds => Math.Max(0, _sinceMsg.Elapsed.TotalSeconds - 0.2);
        public event Action<int>? Exited;

        public Worker(RemoteWhisperSpotter owner, bool gpu)
        {
            _owner = owner;
            Gpu = gpu;
            var psi = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("exe yolu yok"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
                WorkingDirectory = AppContext.BaseDirectory,
            };
            foreach (var a in new[] { WhisperWorker.Arg, owner._model, gpu ? "1" : "0", owner._delayMs.ToString(),
                                      owner._transcript ? "1" : "0", owner._wordsFile, owner._allowFile })
                psi.ArgumentList.Add(a);
            _p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _p.OutputDataReceived += (_, e) => { if (e.Data is not null) OnLine(e.Data); };
            _p.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } l) Native(l); };
            _p.Exited += (_, _) => OnExit();
            _p.Start();
            KillOnClose.Add(_p);
            // Windows ekran kartı sırasını işlem önceliğine göre de verir: ekran kartındaki Whisper,
            // oyunun ve Yayın Görüntüsü'nün önüne geçmesin (yayın fps'i oynuyordu). İşlemcide normal.
            try { _p.PriorityClass = gpu ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal; } catch { }
            _stdin = _p.StandardInput.BaseStream;
            _p.BeginOutputReadLine();
            _p.BeginErrorReadLine();
            new Thread(SendLoop) { IsBackground = true, Name = "whisper-gonder" }.Start();
        }

        private void SendLoop()
        {
            try
            {
                foreach (var samples in _out.GetConsumingEnumerable())
                {
                    lock (_sendLock)
                    {
                        if (_closing) return;
                        WorkerProtocol.WriteAudio(_stdin, samples);
                        _stdin.Flush();
                    }
                }
            }
            catch { _broken = true; } // işlem kapandı; Exited olayı yeniden başlatır
        }

        private void Native(string line)
        {
            lock (_native)
            {
                _native.Enqueue(line);
                while (_native.Count > 40) _native.Dequeue();
            }
        }

        public IEnumerable<string> LastNativeLines()
        {
            lock (_native) return WhisperSpotter.GpuDiagnostics(string.Join("\n", _native)).TakeLast(8).ToList();
        }

        private void OnLine(string line)
        {
            _sinceMsg.Restart();
            if (!WorkerProtocol.TryParse(line, out var m))
            {
                Native(line);
                return;
            }
            double baseSec = BaseSamples / (double)Rate;
            switch (m.Kind)
            {
                case WorkerProtocol.Kind.Ready:
                    OnGpu = m.Flag;
                    WindowSeconds = m.A;
                    Pad = (m.B, m.C);
                    Description = m.Text;
                    // Ekran kartı bulunamadı, işlemcide çalışıyor: düşük öncelik oyun yükünde geri bırakırdı.
                    if (!m.Flag) try { _p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
                    _ready.Set();
                    break;
                case WorkerProtocol.Kind.Log:
                    _owner._log(m.Text);
                    break;
                case WorkerProtocol.Kind.Hit:
                    _owner._onHit(m.Text, m.A + baseSec, m.B + baseSec);
                    break;
                case WorkerProtocol.Kind.Extended:
                    _owner.Extended?.Invoke(m.A + baseSec, m.B + baseSec);
                    break;
                case WorkerProtocol.Kind.Backlog:
                    Backlog = m.A;
                    break;
                case WorkerProtocol.Kind.Failed:
                    if (!_ready.IsSet) { _failure = m.Text; _ready.Set(); }
                    else
                    {
                        // Çalışırken hata: işlemi kapat; çökme gibi yeniden başlatılır (üst üste olursa vazgeçilir).
                        _owner._log($"HATA: Whisper: {m.Text}");
                        Kill();
                    }
                    break;
            }
        }

        private void OnExit()
        {
            // Son satırlar (ör. hata mesajı) okunmadan karar verilmesin: çıktı akışının bitmesini bekle.
            try { _p.WaitForExit(); } catch { }
            if (!_ready.IsSet)
            {
                int code = SafeExitCode();
                _crashedLoading = _failure is null; // düzgün hata satırı yoksa yerel çökme
                _failure ??= $"Whisper işlemi yüklenirken kapandı ({ExitText(code)})" +
                             (LastNativeLines().LastOrDefault() is { } l ? $": {l}" : "");
                _ready.Set();
                return;
            }
            if (!_closing) Exited?.Invoke(SafeExitCode());
        }

        private int SafeExitCode()
        {
            try { _p.WaitForExit(1000); return _p.ExitCode; } catch { return -1; }
        }

        public bool WaitReady(TimeSpan timeout, out string error, out bool crashed)
        {
            crashed = false;
            if (!_ready.Wait(timeout))
            {
                error = "Whisper modeli zamanında yüklenemedi (3 dk)";
                crashed = true; // donmuş say: ekran kartında bir kez daha, sonra işlemcide
                return false;
            }
            error = _failure ?? "";
            crashed = _crashedLoading;
            return _failure is null;
        }

        public void Send(float[] samples)
        {
            if (_broken || _closing) return;
            // Kuyruk dolduysa işlem donmuştur (5+ sn ses alınmadı): kapat, yeniden başlasın.
            // Ses atlanırsa kelime zamanları kayardı; bu yüzden atlamak yerine yeniden başlatılır.
            if (!_out.TryAdd(samples))
            {
                _broken = true;
                Kill();
            }
        }

        public void Close()
        {
            _closing = true;
            _out.CompleteAdding();
            lock (_sendLock)
            {
                try { WorkerProtocol.WriteQuit(_stdin); _stdin.Flush(); _stdin.Dispose(); } catch { }
            }
            try { if (!_p.WaitForExit(5000)) _p.Kill(); } catch { }
        }

        public bool HasExited
        {
            get { try { return _p.HasExited; } catch { return true; } }
        }

        public int ExitCodeOrMinus1 => SafeExitCode();

        public void Kill()
        {
            try { _p.Kill(); } catch { }
        }
    }

    // ------------------------------------------------------------------ ana program kapanınca Whisper da kapansın

    /// <summary>Windows iş nesnesi: ana program (çökse bile) kapanınca içindeki Whisper işlemleri de kapanır.</summary>
    private static class KillOnClose
    {
        private static IntPtr s_job;
        private static readonly object s_lock = new();

        public static void Add(Process p)
        {
            try
            {
                lock (s_lock)
                {
                    if (s_job == IntPtr.Zero)
                    {
                        var job = CreateJobObject(IntPtr.Zero, null);
                        if (job == IntPtr.Zero) return;
                        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                        info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                        int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
                        if (!SetInformationJobObject(job, 9 /* ExtendedLimitInformation */, ref info, (uint)size))
                        {
                            CloseHandle(job);
                            return;
                        }
                        s_job = job;
                    }
                    AssignProcessToJobObject(s_job, p.Handle);
                }
            }
            catch { /* olmazsa stdin kapanınca işlem yine kendisi çıkar */ }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr attrs, string? name);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint size);

        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);
    }
}
