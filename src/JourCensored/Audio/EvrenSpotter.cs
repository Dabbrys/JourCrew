using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace JourCensored.Audio;

/// <summary>
/// Bulutta tanıma: EVREN (SSB) platformundaki qwen3-asr-1.7b. Ekran kartını ve işlemciyi
/// kullanmaz; oyunun fps'i etkilenmez. Ses 2,5 sn'lik parçalar halinde 1 sn'de bir gönderilir
/// (her an 2–3 parçada duyulur). Model kelime zamanı vermediği için zamanlar sesten tahmin
/// edilir (<see cref="TextTiming"/>); kaba olduğu için bip'e ek pay eklenir.
/// Ses dakikası başına kredi harcar; kullanılan süre ve tahmini kredi düzenli kayda yazılır.
/// </summary>
public sealed class EvrenSpotter : ISpotter
{
    public const string BaseUrl = "https://evren-llmapi.ssyz.org.tr/v1/";
    public const string Model = "qwen3-asr-1.7b";
    public const double WindowSec = 2.5, StepSec = 1.0;
    private const int Rate = ISpotter.Rate;
    private const int MaxFailures = 4; // her parça bir kez yeniden denendiği için bir fazla
    private const double RetryBudgetSec = 1.5; // bundan uzun süren hatada yeniden deneme yok (gecikmeye yetişmez)

    private readonly HttpClient _http;
    private readonly SlidingWindow _window = new(Rate, WindowSec);
    private readonly WordFileWatcher _watcher;
    private readonly HitDeduper _dedup = new(0.6); // tahmini zamanlar parçadan parçaya oynar
    private readonly SpeedTracker _speed = new(warmup: 1, minSamples: 2); // hız kartı birkaç saniyede dolsun
    private readonly Action<string, double, double> _onHit;
    private readonly Action<string> _log;
    private readonly bool _logTranscript;
    private readonly double _pricePerMinute;
    private volatile WordList _words;
    private volatile bool _stop;
    private readonly Thread _thread;
    private long _procStartTicks;
    private string _lastTranscript = "";
    private int _failures;
    private int _retryAfterMs; // 429 (çok fazla istek) sonrası kısa bekleme
    private double _audioSec, _lastReportAudioSec;
    private long _lastCostLog = Stopwatch.GetTimestamp();
    private string? _creditsLeft;

    public event Action<string>? Failed;
    public event Action<double, double>? Extended;

    public string Description => "EVREN qwen3-asr (bulut; ekran kartı kullanmaz)";

    /// <summary>Zamanlar sesten tahmin edildiği için kelimenin önüne/arkasına ek pay.</summary>
    public (double Before, double After) ExtraPadSec => (0.3, 0.3);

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

    /// <summary>Anahtarı ve modeli denetler; geçersizse veya ulaşılamıyorsa hata fırlatır.</summary>
    public EvrenSpotter(string apiKey, string wordsFile, string allowFile, Action<string, double, double> onHit,
                        Action<string> log, bool logTranscript)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("EVREN API anahtarı girilmemiş (Sansür sayfası).");
        _onHit = onHit;
        _log = log;
        _logTranscript = logTranscript;
        _watcher = new WordFileWatcher(wordsFile, allowFile);
        _words = WordList.FromFiles(wordsFile, allowFile);
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(5) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        try { _pricePerMinute = CheckModel(); }
        catch { _http.Dispose(); throw; }
        _thread = new Thread(Run) { IsBackground = true, Name = "evren" };
        _thread.Start();
    }

    /// <summary>Model bilgisini okur (anahtar denetimi); dakika fiyatını döner (bilinmiyorsa 0).</summary>
    private double CheckModel()
    {
        HttpResponseMessage r;
        try { r = _http.GetAsync("models/" + Model).GetAwaiter().GetResult(); }
        catch (Exception e) { throw new InvalidOperationException($"EVREN'e ulaşılamadı ({e.Message}). İnternet bağlantısını kontrol edin."); }
        using (r)
        {
            if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new InvalidOperationException("EVREN API anahtarı geçersiz veya yetkisiz. Sansür sayfasında anahtarı kontrol edin.");
            if (!r.IsSuccessStatusCode)
                throw new InvalidOperationException($"EVREN modeli kullanılamıyor (HTTP {(int)r.StatusCode}).");
            try
            {
                using var doc = JsonDocument.Parse(r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                return doc.RootElement.GetProperty("pricing").GetProperty("audio_minute_price").GetDouble();
            }
            catch { return 0; } // fiyat yazılmasa da çalışır
        }
    }

    public void Feed(float[] mono16k) => _window.Push(mono16k);

    private void Run()
    {
        try { Loop(); }
        catch (Exception e)
        {
            // Bu iş parçacığındaki yakalanmamış hata programı kapatırdı: tanıyıcıyı durdur, program açık kalsın.
            if (!_stop) Fail($"EVREN tanıyıcı hatası ({e.Message})");
        }
    }

    private void Loop()
    {
        long stepSamples = (long)(Rate * StepSec);
        var reload = Stopwatch.StartNew();
        while (!_stop)
        {
            if (reload.ElapsedMilliseconds >= 1000)
            {
                reload.Restart();
                ReloadWords();
            }
            if (!_window.TryTake(stepSamples, out var win, out long start))
            {
                Thread.Sleep(15);
                continue;
            }
            var sw = Stopwatch.StartNew();
            Interlocked.Exchange(ref _procStartTicks, Stopwatch.GetTimestamp());
            string? text;
            try
            {
                text = Transcribe(win);
                // Geçici hatada parça atlanmasın (mikrofon + hoparlör aynı anda konuşunca küfür kaçıyordu):
                // aynı parçayı bir kez daha gönder; çok gecikmişse sonraki parça aynı sesi zaten içerir.
                if (text is null && !_stop && sw.Elapsed.TotalSeconds < RetryBudgetSec)
                {
                    if (_retryAfterMs > 0) Thread.Sleep(Math.Min(_retryAfterMs, 400));
                    if (!_stop) text = Transcribe(win);
                }
            }
            finally { Interlocked.Exchange(ref _procStartTicks, 0); }
            if (_stop) break;
            if (text is null) continue;
            ReportSpeed(sw.Elapsed.TotalSeconds);
            Account(win.Length / (double)Rate);
            Spot(text, win, start / (double)Rate);
        }
    }

    /// <summary>Parçayı yazıya döker; geçici hatada null. Kalıcı hatada <see cref="Failed"/> ve durur.</summary>
    private string? Transcribe(float[] win)
    {
        // Kısık mikrofonda isabet düşer: giden kopya yükseltilir (yayına giden ses aynı).
        var wav = WavEncoder.Pcm16(AudioLevel.NormalizeForRecognition(win), Rate);
        using var file = new ByteArrayContent(wav);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        using var form = new MultipartFormDataContent
        {
            { file, "file", "parca.wav" },
            { new StringContent(Model), "model" },
            { new StringContent("tr"), "language" },
            { new StringContent("json"), "response_format" },
        };
        _retryAfterMs = 0;
        try
        {
            using var r = _http.PostAsync("audio/transcriptions", form).GetAwaiter().GetResult();
            string body = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (r.Headers.TryGetValues("X-Evren-Credits-Remaining", out var left)) _creditsLeft = left.FirstOrDefault();
            if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Fail("EVREN API anahtarı geçersiz veya yetkisiz");
            if (r.StatusCode == HttpStatusCode.PaymentRequired ||
                (!r.IsSuccessStatusCode && (body.Contains("credit", StringComparison.OrdinalIgnoreCase) || body.Contains("kredi", StringComparison.OrdinalIgnoreCase))))
                return Fail("EVREN kredisi bitti");
            if ((int)r.StatusCode == 429) _retryAfterMs = 250;
            if (!r.IsSuccessStatusCode) return Transient($"HTTP {(int)r.StatusCode}");
            using var doc = JsonDocument.Parse(body);
            _failures = 0;
            return doc.RootElement.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
        }
        catch (Exception e)
        {
            if (_stop) return null; // Durdur/yedeğe geçiş sırasında: sessizce çık
            return Transient(e is TaskCanceledException ? "zaman aşımı" : e.Message);
        }
    }

    private string? Transient(string why)
    {
        if (++_failures >= MaxFailures) return Fail($"EVREN'e art arda {MaxFailures} kez ulaşılamadı ({why})");
        _log($"UYARI: EVREN isteği başarısız ({why}); tekrar deneniyor.");
        return null;
    }

    private string? Fail(string why)
    {
        if (_stop) return null; // bir kez bildir
        _stop = true;
        Failed?.Invoke(why);
        return null;
    }

    private void Spot(string text, float[] win, double offset)
    {
        var words = TextTiming.Estimate(text, win, Rate);
        var keep = Hallucination.KeepMask(words.Select(w => w.Text).ToList());
        words = words.Where((_, i) => keep[i]).ToList();
        var list = _words;
        if (_logTranscript)
        {
            var joined = string.Join(" ", words.Select(w => w.Text));
            if (joined.Length > 0 && joined != _lastTranscript)
                _log($"Duyulan ({offset:0.0}-{offset + win.Length / (double)Rate:0.0} sn): " +
                     string.Join(" ", words.Select(w => list.Matches(w.Text) ? $"[{w.Text}]" : w.Text)));
            _lastTranscript = joined;
        }
        var texts = words.Select(w => w.Text).ToList();
        // Zamanlar sesten tahmin: arka plan sesi varken kelime birkaç yüz ms kayabilir; aralık o kadar genişler.
        double slack = TextTiming.Uncertainty(text, win, Rate);
        for (int i = 0; i < words.Count; i++)
        {
            int n = list.MatchLength(texts, i);
            if (n == 0) continue;
            var w = n == 1 ? words[i] : new TimedWord(texts[i] + texts[i + 1], words[i].Start, words[i + 1].End);
            i += n - 1;
            double s = offset + w.Start - slack, e = offset + w.End + slack;
            var r = _dedup.Check(s, e);
            if (r.Kind == HitKind.New) _onHit(w.Text, s, e);
            else if (r.Kind == HitKind.Grew) Extended?.Invoke(r.Start, r.End);
        }
    }

    private void ReloadWords()
    {
        if (_watcher.TryReload() is not { } list) return;
        if (list.Count == 0)
        {
            _log("UYARI: Yasaklı liste boş kaydedildi; önceki liste kullanılmaya devam ediyor.");
            return;
        }
        _words = list;
        _log($"Kelime listesi güncellendi: {list.Count} yasaklı, {list.AllowCount} izinli kayıt.");
    }

    private void ReportSpeed(double sec)
    {
        if (_speed.Add(sec) is not double median) return;
        int rec = LatencyBudget.RecommendedDelayMs(StepSec * 1000, median * 1000);
        // Ana sayfadaki "Tanıma hızı" kartı bu satırı okur (Whisper ile aynı biçim).
        _log($"EVREN istek başına {median * 1000:0} ms ({Description}). Önerilen en düşük gecikme: {rec} ms.");
    }

    /// <summary>Gönderilen ses süresi ve tahmini kredi: 10 dk'da bir kayda.</summary>
    private void Account(double sec)
    {
        _audioSec += sec;
        long now = Stopwatch.GetTimestamp();
        if (now - _lastCostLog < 600 * Stopwatch.Frequency) return;
        _lastCostLog = now;
        double minutes = (_audioSec - _lastReportAudioSec) / 60;
        _lastReportAudioSec = _audioSec;
        string cost = _pricePerMinute > 0 ? $" (~{minutes * _pricePerMinute:0.00} kredi; hafta içi 09–18 arası 2 katı)" : "";
        string left = _creditsLeft is { Length: > 0 } c ? $" Kalan kredi: {c}." : "";
        _log($"EVREN: son 10 dakikada {minutes:0.0} dk ses gönderildi{cost}.{left}");
    }

    public void Dispose()
    {
        _stop = true;
        if (Thread.CurrentThread != _thread) _thread.Join(6000);
        _http.Dispose();
    }
}
