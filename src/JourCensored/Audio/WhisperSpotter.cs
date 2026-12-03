using System.Diagnostics;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;

namespace JourCensored.Audio;

/// <summary>
/// Whisper ile kelime yakalama (bilgisayarda, internetsiz). Sözlüğü sınırlı değildir; Türkçe
/// küfürleri de tanır. Ekran kartında Vulkan ile çalışır (NVIDIA, AMD, Intel); yoksa işlemcide.
///
/// Kayan pencere: her adımda (ekran kartında 0,4 sn, işlemcide 0,5 sn) son 3 sn yazıya dökülür.
/// Her kelime birkaç pencerede görülür; birinde kaçırılırsa diğerinde yakalanabilir.
/// Küfür listesi Whisper'a ipucu olarak VERİLMEZ: denemede söylenmemiş küfürleri uydurdu.
/// </summary>
public sealed class WhisperSpotter : ISpotter
{
    private const int Rate = ISpotter.Rate;
    /// <summary>İşlemcide pencere 3 sn (hız); ekran kartında 4 sn (daha çok bağlam, daha iyi isabet).</summary>
    public const double CpuWindowSec = 3.0, GpuWindowSec = 4.0;
    /// <summary>
    /// DTW kelime zamanları gecikmeli gelir (ölçüm: başlangıç ~0,15 sn, bitiş ~0,5 sn geç).
    /// Kelimenin başı kaçmasın diye bip öne doğru genişletilir; bitiş zaten geç olduğu için az pay.
    /// </summary>
    public const double ExtraPadBeforeSec = 0.25, ExtraPadAfterSec = 0.05;

    private volatile WordList _words; // yayın sürerken SetWords ile değişebilir
    private readonly Action<string, double, double> _onHit;
    private readonly Action<string> _log;
    private readonly WhisperFactory _factory;
    private WhisperProcessor _processor;
    private readonly SlidingWindow _window;
    private readonly HitDeduper _dedup = new();
    private readonly Thread? _thread;
    private long _stepSamples; // ekran kartında ilk ölçümden sonra işlem süresine göre uzar
    private volatile bool _stop;
    private long _procStartTicks; // 0 = şu an pencere işlenmiyor
    private int _windows;
    private double _procSum;
    private bool _speedReported;
    private readonly int _delayMs;
    private readonly bool _logTranscript;
    private string _lastTranscript = "";

    public event Action<string>? Failed;
    /// <summary>Daha önce bildirilen küfrün aralığı sonraki pencerelerde genişledi (ham saniye): yeni aralık da sansürlenmeli, bip sayılmamalı.</summary>
    public event Action<double, double>? Extended;
    public string Description { get; }
    /// <summary>whisper.cpp gerçekten ekran kartı arka ucunu kullanıyor mu (günlükteki "using Vulkan" satırına göre).</summary>
    public bool OnGpu { get; }
    public double WindowSeconds { get; }
    public (double Before, double After) ExtraPadSec => (ExtraPadBeforeSec, ExtraPadAfterSec);

    /// <summary>
    /// Tespit gecikmesi: henüz alınmamış ses + şu an işlenen pencerenin geçen süresi.
    /// Sessiz diye atlanan pencereler de alınmış sayılır (sessizlik geride kalma değildir).
    /// Gecikmeye yaklaşırsa kelimeler yayına çıkmadan yakalanamaz.
    /// </summary>
    public double BacklogSeconds
    {
        get
        {
            double unprocessed = (_window.TotalSamples - _window.LastTakenEnd) / (double)Rate;
            long t0 = Interlocked.Read(ref _procStartTicks);
            double inProgress = t0 == 0 ? 0 : (Stopwatch.GetTimestamp() - t0) / (double)Stopwatch.Frequency;
            return unprocessed + inProgress;
        }
    }

    /// <summary>İşlemdeki çalışma zamanı ilk yüklemede seçilir; ekran kartı ayarı sonradan değişirse uyarmak için.</summary>
    private static bool? s_firstUseGpu;

    /// <param name="delayMs">Ayarlı ses/görüntü gecikmesi; ölçülen hıza yetmiyorsa uyarı verilir (0 = denetleme).</param>
    /// <param name="logTranscript">Sorun giderme: duyulan her pencereyi (öncekinden farklıysa) kayda yaz.</param>
    public WhisperSpotter(string modelPath, WordList words, bool useGpu,
                          Action<string, double, double> onHit, Action<string> log,
                          bool startThread = true, int delayMs = 0, bool logTranscript = false)
    {
        _logTranscript = logTranscript;
        _delayMs = delayMs;
        _words = words;
        _onHit = onHit;
        _log = log;
        if (!File.Exists(modelPath))
            throw new InvalidOperationException("Whisper modeli indirilmedi. Sansür sekmesinden modeli indirin.");

        // Vulkan tek başına NVIDIA, AMD ve Intel ekran kartlarında çalışır; ek kurulum gerekmez.
        RuntimeOptions.RuntimeLibraryOrder = useGpu
            ? new List<RuntimeLibrary> { RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx }
            : new List<RuntimeLibrary> { RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx };
        if (s_firstUseGpu is bool first && first != useGpu)
            log("UYARI: Ekran kartı ayarındaki değişiklik programı kapatıp açınca etkili olur.");
        s_firstUseGpu ??= useGpu;
        var options = WhisperFactoryOptions.Default;
        options.UseGpu = useGpu;
        // Kelime zamanları DTW hizalamasıyla: Whisper'ın kendi token zamanları kısa pencerede bozuluyor.
        options.UseDtwTimeStamps = true;
        options.HeadsPreset = HeadsFor(modelPath);
        // Vulkan kütüphanesi ekran kartı bulamasa da yüklenir ve sessizce işlemciye düşer (CI'da
        // görüldü). Gerçek kullanımı whisper.cpp'nin "using Vulkan0 backend" satırından anla.
        var native = new System.Text.StringBuilder();
        using var nativeLog = LogProvider.AddLogger((_, m) =>
        {
            if (string.IsNullOrEmpty(m)) return;
            lock (native) native.Append(m.EndsWith('\n') ? m : m + "\n");
        });
        _factory = WhisperFactory.FromPath(modelPath, options);
        int threads = Math.Clamp(Environment.ProcessorCount - 2, 2, 8); // oyuna en az 2 çekirdek bırak
        string nativeText;
        try
        {
            _processor = BuildProcessor(gpu: false, threads);
            // whisper.cpp ekran kartını kurulumda değil İLK işlemde seçer ("whisper_backend_init_gpu:
            // using Vulkan0 backend" o zaman yazılır). Önce 1 sn sessizlikle ısın, sonra bak.
            WarmUp();
            lock (native) nativeText = native.ToString();
            OnGpu = RuntimeOptions.LoadedLibrary == RuntimeLibrary.Vulkan &&
                    nativeText.Contains("using Vulkan", StringComparison.OrdinalIgnoreCase);
            if (OnGpu)
            {
                // Ekran kartında isabet ayarları: tam bağlam, 4 sn pencere, beam search (5 çözüm).
                // İşlemcide çok yavaş oldukları için yalnızca ekran kartında.
                _processor.Dispose();
                _processor = BuildProcessor(gpu: true, threads);
                WarmUp();
            }
        }
        catch
        {
            _factory.Dispose();
            throw;
        }

        _stepSamples = (long)(Rate * (OnGpu ? 0.4 : 0.5)); // işlemcide aralığı asıl işlem süresi belirler
        WindowSeconds = OnGpu ? GpuWindowSec : CpuWindowSec;
        _window = new SlidingWindow(Rate, WindowSeconds);
        Description = $"Whisper {Path.GetFileNameWithoutExtension(modelPath).Replace("ggml-", "")} " +
                      (OnGpu ? "(ekran kartı, Vulkan)" : $"(işlemci, {threads} çekirdek)");
        if (useGpu && !OnGpu)
        {
            log("UYARI: Whisper ekran kartında başlatılamadı; işlemcide çalışıyor. Ekran kartı sürücüsünü güncelleyin; olmazsa gecikmeyi 3000 ms yapın.");
            // Nedenini görebilmek için yükleyicinin ve Vulkan'ın ilgili mesajları:
            foreach (var line in GpuDiagnostics(nativeText))
                log("  tanı: " + line);
        }

        if (startThread)
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "whisper" };
            _thread.Start();
        }
    }

    private void WarmUp()
    {
        foreach (var _ in _processor.ProcessAsync(new float[Rate]).ToBlockingEnumerable()) { }
    }

    private WhisperProcessor BuildProcessor(bool gpu, int threads)
    {
        var b = _factory.CreateBuilder()
            .WithLanguage("tr")
            .WithTokenTimestamps()
            .WithNoContext()
            .WithSingleSegment()
            // Emin olamayınca sıcaklığı artırıp aynı pencereyi defalarca çözmesin: denemede tek
            // pencere 5 sn sürdü ve o arada söylenen küfür kaçtı. Gerçek zamanlıda tek geçiş.
            .WithTemperature(0f)
            .WithTemperatureInc(0f)
            // Tek geçişte bazen aynı kelimeyi onlarca kez tekrarlıyor (denemede "Havar" x50, 2 sn kayıp).
            // 3 sn konuşma için 48 token fazlasıyla yeter.
            .WithMaxTokensPerSegment(48)
            .WithThreads(threads);
        if (gpu) b = b.WithBeamSearchSamplingStrategy(o => o.WithBeamSize(5));
        else b = b.WithAudioContextSize(256); // işlemcide ~4 kat hızlandırır ama isabeti biraz düşürür
        return b.Build();
    }

    /// <summary>Ekran kartı kullanılamadığında nedenini gösteren günlük satırları (en fazla 20).</summary>
    internal static IEnumerable<string> GpuDiagnostics(string nativeLog)
    {
        string[] keys = { "vulkan", "gpu", "backend", "dependency", "device", "error", "fail", "load whisper library", "loaded whisper library" };
        return nativeLog.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("whisper_model_load", StringComparison.Ordinal)
                        && keys.Any(k => l.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .Distinct()
            .Take(20);
    }

    /// <summary>DTW hizalama başları model dosyasının adına göre.</summary>
    private static WhisperAlignmentHeadsPreset HeadsFor(string modelPath)
    {
        var name = Path.GetFileName(modelPath).ToLowerInvariant();
        if (name.Contains("large-v3-turbo")) return WhisperAlignmentHeadsPreset.LargeV3Turbo;
        if (name.Contains("large-v3")) return WhisperAlignmentHeadsPreset.LargeV3;
        if (name.Contains("medium")) return WhisperAlignmentHeadsPreset.Medium;
        if (name.Contains("small")) return WhisperAlignmentHeadsPreset.Small;
        if (name.Contains("base")) return WhisperAlignmentHeadsPreset.Base;
        if (name.Contains("tiny")) return WhisperAlignmentHeadsPreset.Tiny;
        return WhisperAlignmentHeadsPreset.NTopMost;
    }

    public void Feed(float[] mono16k) => _window.Push(mono16k);

    /// <summary>Yeni kelime listesi bir sonraki pencereden itibaren kullanılır (model yeniden yüklenmez).</summary>
    public void SetWords(WordList words) => _words = words;

    /// <summary>Bir pencereyi yazıya döker; kelimeler pencereye göre zamanlıdır.</summary>
    public List<TimedWord> Recognize(float[] window)
    {
        double windowSec = window.Length / (double)Rate;
        var points = new List<(string, double)>();
        // Kısık mikrofonda isabet düşer: Whisper'a giden kopya yükseltilir (yayına giden ses aynı).
        window = AudioLevel.NormalizeForRecognition(window);
        foreach (var seg in _processor.ProcessAsync(window).ToBlockingEnumerable())
            foreach (var t in seg.Tokens)
                points.Add((t.Text ?? "", t.DtwTimestamp / 100.0));
        var words = TokenWords.Join(TokenWords.FromPoints(points, windowSec), windowSec);
        // Sessizlikte uydurulan altyazı imzası ("Altyazı M.K.") boşuna bip çalmasın.
        var keep = Hallucination.KeepMask(words.Select(w => w.Text).ToList());
        return words.Where((_, i) => keep[i]).ToList();
    }

    private void Run()
    {
        try
        {
            while (!_stop)
            {
                if (!_window.TryTake(_stepSamples, out var win, out long start))
                {
                    Thread.Sleep(15);
                    continue;
                }
                var sw = Stopwatch.StartNew();
                Interlocked.Exchange(ref _procStartTicks, Stopwatch.GetTimestamp());
                List<TimedWord> words;
                try { words = Recognize(win); }
                finally { Interlocked.Exchange(ref _procStartTicks, 0); }
                ReportSpeed(sw.Elapsed.TotalSeconds);
                double offset = start / (double)Rate;
                var list = _words; // pencere boyunca aynı liste
                if (_logTranscript)
                {
                    var text = string.Join(" ", words.Select(w => w.Text));
                    if (text.Length > 0 && text != _lastTranscript)
                        _log($"Duyulan ({offset:0.0}-{offset + win.Length / (double)Rate:0.0} sn): " +
                             string.Join(" ", words.Select(w => list.Matches(w.Text) ? $"[{w.Text}]" : w.Text)));
                    _lastTranscript = text;
                }
                var texts = words.Select(w => w.Text).ToList();
                for (int i = 0; i < words.Count; i++)
                {
                    int n = list.MatchLength(texts, i); // 2: "kal tak" gibi bölünmüş kelime
                    if (n == 0) continue;
                    var w = n == 1 ? words[i] : new TimedWord(texts[i] + texts[i + 1], words[i].Start, words[i + 1].End);
                    i += n - 1;
                    double s = offset + w.Start, e = offset + w.End;
                    var r = _dedup.Check(s, e);
                    // Ham zamanlar gider; pay (ExtraPadSec) ve geç kalma denetimi AudioEngine'de.
                    if (r.Kind == HitKind.New) _onHit(w.Text, s, e);
                    else if (r.Kind == HitKind.Grew) Extended?.Invoke(r.Start, r.End);
                }
            }
        }
        catch (Exception e)
        {
            if (!_stop) Failed?.Invoke(e.Message);
        }
    }

    private void ReportSpeed(double sec)
    {
        if (_speedReported) return;
        // İlk 2 pencere ısınmadır (Vulkan derlemesi vb.); ölçüme katılmaz.
        if (++_windows <= 2) return;
        _procSum += sec;
        if (_windows < 7) return;
        _speedReported = true;
        double avgMs = _procSum / (_windows - 2) * 1000;
        double oldStep = _stepSamples / (double)Rate;
        if (OnGpu)
        {
            // Pencereler arka arkaya işlenirse kart hiç boşalmaz ve oyunun fps'i düşer.
            _stepSamples = (long)(Rate * WhisperPacing.GpuStepSeconds(avgMs / 1000));
        }
        double stepMs = _stepSamples * 1000.0 / Rate;
        int rec = LatencyBudget.RecommendedDelayMs(stepMs, avgMs);
        _log($"Whisper pencere başına {avgMs:0} ms ({Description}). Önerilen en düşük gecikme: {rec} ms.");
        if (OnGpu && Math.Abs(stepMs / 1000 - oldStep) > 0.01)
            _log($"Whisper {stepMs / 1000:0.0} sn'de bir dinliyor (ekran kartının ~%{WhisperPacing.GpuDuty * 100:0}'ı; kalanı oyuna).");
        if (_delayMs > 0 && _delayMs < rec)
            _log($"UYARI: Gecikme {_delayMs} ms; Whisper bu hızda küfrün başını kaçırabilir. Ses sekmesinden gecikmeyi en az {rec} ms yapın " +
                 "(Görüntü gecikmesi otomatik uyar) ya da daha hızlı model seçin.");
    }

    public void Dispose()
    {
        _stop = true;
        // İşlem yerel kodda sürerken serbest bırakılırsa program çöker; bitmediyse bırakma.
        if (_thread is not null && !_thread.Join(5000))
        {
            _log("UYARI: Whisper zamanında durmadı; kaynakları program kapanınca serbest kalacak.");
            return;
        }
        _processor.Dispose();
        _factory.Dispose();
    }
}
