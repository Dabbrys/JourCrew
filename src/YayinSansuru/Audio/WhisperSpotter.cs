using System.Diagnostics;
using Whisper.net;
using Whisper.net.LibraryLoader;
using YayinSansuru.Core;
using YayinSansuru.Core.Whisper;

namespace YayinSansuru.Audio;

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
    public const double WindowSec = 3.0;
    /// <summary>
    /// DTW kelime zamanları gecikmeli gelir (ölçüm: başlangıç ~0,15 sn, bitiş ~0,5 sn geç).
    /// Kelimenin başı kaçmasın diye bip öne doğru genişletilir; bitiş zaten geç olduğu için az pay.
    /// </summary>
    public const double ExtraPadBeforeSec = 0.25, ExtraPadAfterSec = 0.05;

    private readonly WordList _words;
    private readonly Action<string, double, double> _onHit;
    private readonly Action<string> _log;
    private readonly WhisperFactory _factory;
    private readonly WhisperProcessor _processor;
    private readonly SlidingWindow _window = new(Rate, WindowSec);
    private readonly HitDeduper _dedup = new();
    private readonly Thread? _thread;
    private readonly long _stepSamples;
    private volatile bool _stop;
    private long _lastWindowEnd;
    private double _lastProcSec;
    private int _windows;
    private double _procSum;
    private bool _speedReported;
    private readonly int _delayMs;

    public event Action<string>? Failed;
    public string Description { get; }
    public bool OnGpu { get; }

    /// <summary>
    /// Tespit gecikmesi: henüz işlenmemiş ses + son pencerenin işlem süresi.
    /// Gecikmeye yaklaşırsa kelimeler yayına çıkmadan yakalanamaz.
    /// </summary>
    public double BacklogSeconds => (_window.TotalSamples - Interlocked.Read(ref _lastWindowEnd)) / (double)Rate + _lastProcSec;

    /// <param name="delayMs">Ayarlı ses/görüntü gecikmesi; ölçülen hıza yetmiyorsa uyarı verilir (0 = denetleme).</param>
    public WhisperSpotter(string modelPath, WordList words, bool useGpu,
                          Action<string, double, double> onHit, Action<string> log,
                          bool startThread = true, int delayMs = 0)
    {
        _delayMs = delayMs;
        _words = words;
        _onHit = onHit;
        _log = log;
        if (!File.Exists(modelPath))
            throw new InvalidOperationException("Whisper modeli indirilmedi. Sansür sekmesinden modeli indirin.");

        // Vulkan tek başına NVIDIA, AMD ve Intel ekran kartlarında çalışır; ek kurulum gerekmez.
        RuntimeOptions.RuntimeLibraryOrder = useGpu
            ? new List<RuntimeLibrary> { RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu }
            : new List<RuntimeLibrary> { RuntimeLibrary.Cpu };
        var options = WhisperFactoryOptions.Default;
        options.UseGpu = useGpu;
        // Kelime zamanları DTW hizalamasıyla: Whisper'ın kendi token zamanları kısa pencerede bozuluyor.
        options.UseDtwTimeStamps = true;
        options.HeadsPreset = HeadsFor(modelPath);
        _factory = WhisperFactory.FromPath(modelPath, options);
        OnGpu = RuntimeOptions.LoadedLibrary == RuntimeLibrary.Vulkan;
        int threads = Math.Clamp(Environment.ProcessorCount - 2, 2, 8); // oyuna en az 2 çekirdek bırak
        _processor = _factory.CreateBuilder()
            .WithLanguage("tr")
            .WithTokenTimestamps()
            .WithNoContext()
            .WithSingleSegment()
            .WithAudioContextSize(256) // 3 sn pencere için yeterli; işlemi ~4 kat hızlandırır
            // Emin olamayınca sıcaklığı artırıp aynı pencereyi defalarca çözmesin: denemede tek
            // pencere 5 sn sürdü ve o arada söylenen küfür kaçtı. Gerçek zamanlıda tek geçiş.
            .WithTemperature(0f)
            .WithTemperatureInc(0f)
            // Tek geçişte bazen aynı kelimeyi onlarca kez tekrarlıyor (denemede "Havar" x50, 2 sn kayıp).
            // 3 sn konuşma için 48 token fazlasıyla yeter.
            .WithMaxTokensPerSegment(48)
            .WithThreads(threads)
            .Build();

        _stepSamples = (long)(Rate * (OnGpu ? 0.4 : 0.5)); // işlemcide aralığı asıl işlem süresi belirler
        Description = $"Whisper {Path.GetFileNameWithoutExtension(modelPath).Replace("ggml-", "")} " +
                      (OnGpu ? "(ekran kartı, Vulkan)" : $"(işlemci, {threads} çekirdek)");
        if (useGpu && !OnGpu)
            log("UYARI: Whisper ekran kartında başlatılamadı (Vulkan yok veya sürücü eski); işlemcide çalışıyor. Gecikmeyi 3000 ms yapın.");

        if (startThread)
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "whisper" };
            _thread.Start();
        }
    }

    /// <summary>DTW hizalama başları model dosyasının adına göre.</summary>
    private static WhisperAlignmentHeadsPreset HeadsFor(string modelPath)
    {
        var name = Path.GetFileName(modelPath).ToLowerInvariant();
        if (name.Contains("large-v3-turbo")) return WhisperAlignmentHeadsPreset.LargeV3Turbo;
        if (name.Contains("small")) return WhisperAlignmentHeadsPreset.Small;
        if (name.Contains("base")) return WhisperAlignmentHeadsPreset.Base;
        if (name.Contains("tiny")) return WhisperAlignmentHeadsPreset.Tiny;
        return WhisperAlignmentHeadsPreset.NTopMost;
    }

    public void Feed(float[] mono16k) => _window.Push(mono16k);

    /// <summary>Bir pencereyi yazıya döker; kelimeler pencereye göre zamanlıdır.</summary>
    public List<TimedWord> Recognize(float[] window)
    {
        double windowSec = window.Length / (double)Rate;
        var points = new List<(string, double)>();
        foreach (var seg in _processor.ProcessAsync(window).ToBlockingEnumerable())
            foreach (var t in seg.Tokens)
                points.Add((t.Text ?? "", t.DtwTimestamp / 100.0));
        return TokenWords.Join(TokenWords.FromPoints(points, windowSec), windowSec);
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
                var words = Recognize(win);
                _lastProcSec = sw.Elapsed.TotalSeconds;
                Interlocked.Exchange(ref _lastWindowEnd, start + win.Length);
                ReportSpeed(_lastProcSec);
                double offset = start / (double)Rate;
                foreach (var w in words)
                {
                    if (!_words.Matches(w.Text)) continue;
                    double s = offset + w.Start, e = offset + w.End;
                    if (!_dedup.IsNew(WordList.Normalize(w.Text), s, e)) continue;
                    _onHit(w.Text, Math.Max(0, s - ExtraPadBeforeSec), e + ExtraPadAfterSec);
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
        _procSum += sec;
        if (++_windows < 5) return;
        _speedReported = true;
        double avgMs = _procSum / _windows * 1000;
        double stepMs = _stepSamples * 1000.0 / Rate;
        int rec = LatencyBudget.RecommendedDelayMs(stepMs, avgMs);
        _log($"Whisper pencere başına {avgMs:0} ms ({Description}). Önerilen en düşük gecikme: {rec} ms.");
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
