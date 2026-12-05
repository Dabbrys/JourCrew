using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace JourCensored.Audio;

/// <summary>
/// Ses akışı: mikrofon + oyun sesi → gecikme + sansür → sanal kablo (VB-Cable).
/// <code>
/// Mikrofon ──┬─> süzgeç 48→16 kHz ─> Vosk ─> sansür aralıkları
///            └─> gecikme tamponu ─> sansür ─┐
/// Oyun sesi ───> gecikme tamponu ───────────┼─> karıştır ─> CABLE Input
/// </code>
/// TikTok LIVE Studio mikrofon olarak "CABLE Output" seçer.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private readonly AppConfig _cfg;
    private readonly Action<string> _log;
    private readonly int _rate;
    private readonly DelayFifo _micFifo;
    private readonly DelayFifo _gameFifo;
    // "Yalnız Discord" hoparlör sansürü: Discord ayrı kuyrukta gecikir, bip yalnız ona uygulanır.
    private readonly DelayFifo _chatFifo;
    private volatile bool _chatOnly;
    private readonly Censor _censor;
    private readonly Decimator _decimator;
    private readonly WordList _words;

    // Tanıyıcı yuvaları: yayın sürerken değiştirilebilir (EVREN → yedek Whisper → EVREN); yuva,
    // sonradan takılan tanıyıcının kelime zamanlarını yayın sesinin zamanına kaydırır.
    private readonly FeedSlot<ISpotter> _micSpot = new(ISpotter.Rate);
    // Hoparlör sesi (oyun, Discord, müzik) için ikinci tanıyıcı ve ayrı sansür (kare indeksiyle).
    private readonly FeedSlot<ISpotter> _gameSpot = new(ISpotter.Rate);
    private int _returning;
    private readonly Censor _gameCensor;
    private readonly Decimator _gameDecimator;
    private float[] _gameMono = Array.Empty<float>();
    private WasapiCapture? _mic;
    private WasapiLoopbackCapture? _game;
    private FilteredGameCapture? _appGame; // hariç tutulan uygulamalar varken: uygulama uygulama yakalama
    private WasapiOut? _out;
    private LinearResampler? _micResampler, _gameResampler;
    private int _stopping;
    private readonly MuteGate _mute = new();
    // Tanıma geride kalınca otomatik susturma (panik tuşundan ayrı; biri diğerini açmasın).
    private readonly MuteGate _safety = new();
    // Basılı tutunca sustur (panik tuşundan ayrı; biri diğerini açmasın).
    private readonly MuteGate _holdMute = new();
    private long _holdBeepStart = -1;
    private readonly SafetyWatchdog _watchdog = new();
    // Hoparlör tanıyıcısı geride kalınca sansürlenen hoparlör sesi (ya da yalnız Discord) geçici olarak kısılır.
    private readonly SafetyWatchdog _gameWatchdog = new();
    private readonly MuteGate _gameSafety = new();

    public bool Running { get; private set; }
    /// <summary>
    /// Panik tuşu: mikrofon çıkışını tamamen kapatır. Ses geciktiği için basıldığı
    /// anda son <c>delay_ms</c> içinde söylenenler de yayına çıkmaz.
    /// </summary>
    public bool Muted => _mute.Muted;
    private int _beeps;
    /// <summary>Toplam bip (ses, tanıma ve arayüz iş parçacıklarından artar; kilitsiz sayaç).</summary>
    public int Beeps => Volatile.Read(ref _beeps);
    public float MicLevel { get; private set; }
    /// <summary>Yayına giden sesin o anki gecikmesi (ms); görüntü gecikmesi bunu izler.</summary>
    public double CurrentDelayMs => _micFifo.CurrentDelayFrames * 1000.0 / _rate;
    public event Action? Stopped;
    /// <summary>Whisper kelime dosyalarını yayın sürerken yeniden okur; Vosk Durdur → Başlat ister.</summary>
    public bool ReloadsWordsLive => _cfg.AsrEngine != "vosk";

    private readonly string _evrenKey;

    /// <param name="evrenKey">EVREN bulut tanıma için çözülmüş API anahtarı (yalnız bellekte).</param>
    public AudioEngine(AppConfig cfg, Action<string> log, string evrenKey = "")
    {
        _evrenKey = evrenKey;
        _cfg = cfg;
        _log = log;
        _rate = cfg.SampleRate;
        if (_rate % ISpotter.Rate != 0) throw new ArgumentException("sample_rate 16000'in katı olmalı (ör. 48000).");
        int target = _rate * cfg.DelayMs / 1000;
        int tol = _rate * cfg.DriftToleranceMs / 1000;
        _micFifo = new DelayFifo(1, target, tol);
        _gameFifo = new DelayFifo(2, target, tol);
        _chatFifo = new DelayFifo(2, target, tol);
        _censor = CensorFactory.Create(cfg, log);
        _gameCensor = CensorFactory.Create(cfg, _ => { }); // uyarılar zaten bir kez yazıldı
        _decimator = new Decimator(_rate / ISpotter.Rate);
        _gameDecimator = new Decimator(_rate / ISpotter.Rate);
        _words = WordList.FromFiles(cfg.WordsFile, cfg.AllowFile);
        if (_words.Count == 0) throw new InvalidOperationException("Yasaklı kelime listesi boş.");
    }

    /// <summary>
    /// Gecikmeyi yayın sürerken değiştirir. Düşürülünce aradaki ses atlanır; artırılınca fark kadar
    /// sessizlik olur (görüntü de o arada donar). Whisper'ın hızı yetmiyorsa uyarır.
    /// </summary>
    public int DelayMs => _cfg.DelayMs;

    public void SetDelay(int delayMs)
    {
        int target = _rate * delayMs / 1000;
        _micFifo.SetTarget(target);
        _gameFifo.SetTarget(target);
        _chatFifo.SetTarget(target);
        _cfg.DelayMs = delayMs;
    }

    public bool ToggleMute()
    {
        if (_mute.Muted)
        {
            // Susturulmuşken söylenip tamponda bekleyenler de sessiz kalır.
            _mute.Unmute(_micFifo.HeadIndex + _micFifo.Size);
            _log("Mikrofon açıldı");
        }
        else
        {
            _mute.Mute(_micFifo.HeadIndex);
            _log("Mikrofon SUSTURULDU (panik tuşu)");
        }
        return _mute.Muted;
    }

    /// <summary>Şu ana kadar yakalanmış örnek sayısı: şimdi söylenenin yakalama sırası.</summary>
    private long CaptureNow => _micFifo.HeadIndex + _micFifo.Size;

    /// <summary>Basılı tutulduğu sürece söylenenler yayına çıkmaz (tuşa basıldığı andan itibaren).</summary>
    public void HoldMute(bool down)
    {
        if (down) _holdMute.Mute(CaptureNow);
        else _holdMute.Unmute(CaptureNow);
    }

    /// <summary>
    /// Basılı tutulduğu sürece söylenenler bip'lenir (elle sansür). Aralık basıldığı an açık uçlu
    /// başlar; tuş gecikmeden uzun tutulsa da başı sansürsüz çıkmaz.
    /// </summary>
    public void HoldBeep(bool down)
    {
        if (down && _holdBeepStart < 0)
        {
            _holdBeepStart = CaptureNow;
            _censor.Open(_holdBeepStart);
            Interlocked.Increment(ref _beeps);
            _log("[BİP] (elle, kısayol)");
        }
        else if (!down && _holdBeepStart >= 0)
        {
            _censor.Close(_holdBeepStart, CaptureNow);
            _holdBeepStart = -1;
        }
    }

    /// <summary>Şu an söylenen sesi sansürle: gecikme sonunda yayında sansür sesi duyulmalı.</summary>
    public void TestBeep(double seconds = 0.5)
    {
        long now = _micFifo.HeadIndex + _micFifo.Size;
        _censor.AddSamples(now, now + (long)(_rate * seconds));
        _log($"Test: {_cfg.DelayMs} ms sonra yayında sansür sesi duyulmalı.");
    }

    /// <summary>Motorun ham kelime zamanları (sn); motorun ek payı burada eklenir.</summary>
    private (long A, long B) CensorRaw(double startS, double endS)
    {
        var pad = _micSpot.Current?.ExtraPadSec ?? (0, 0);
        return _censor.AddSeconds(Math.Max(0, startS - pad.Before), endS + pad.After);
    }

    private void OnHit(string word, double startS, double endS)
    {
        var (_, b) = CensorRaw(startS, endS);
        Interlocked.Increment(ref _beeps);
        var msg = $"[BİP] {word}  ({startS:0.00}-{endS:0.00} sn)";
        long aired = _micFifo.HeadIndex;
        long wordStart = (long)(startS * _rate); // paysız: yalnızca pay yayına çıktıysa uyarma
        if (b <= aired) msg += "  !! GEÇ KALINDI: kelime yayına çıktı, gecikmeyi artırın";
        else if (wordStart < aired) msg += "  !! KISMEN GEÇ: kelimenin başı yayına çıktı, gecikmeyi artırın";
        _log(msg);
    }

    public void Start()
    {
        _log($"Yasaklı kayıt sayısı: {_words.Count}");
        _log("Konuşma tanıma modeli yükleniyor...");
        if (_cfg.AsrEngine == "whisper" && _cfg.WhisperGpu) VulkanCompat.ApplyIfAmd(_log); // Whisper yüklenmeden önce
        AttachMic(NewSpotter(_cfg.AsrEngine, game: false, out var micClock), micClock);
        if (_cfg.GameAudio && _cfg.CensorGameAudio) StartGameSpotter(_cfg.AsrEngine);
        try
        {
            var micDev = Devices.FindMic(_cfg.MicDevice);
            var outDev = Devices.FindSpeaker(_cfg.OutputDevice);
            _log($"Mikrofon : {micDev.FriendlyName}");
            _log($"Çıkış    : {outDev.FriendlyName}");
            if (!outDev.FriendlyName.Contains("cable", StringComparison.OrdinalIgnoreCase))
                _log("UYARI: Çıkış cihazı VB-Cable değil gibi görünüyor. Çıkış olarak 'CABLE Input' seçilmeli.");

            _mic = new WasapiCapture(micDev, true, _cfg.BlockMs);
            _micResampler = MakeResampler(_mic.WaveFormat, 1);
            _mic.DataAvailable += OnMicData;
            _mic.RecordingStopped += OnDeviceStopped;

            if (_cfg.GameAudio)
            {
                var gameDev = Devices.FindSpeaker(_cfg.GameDevice);
                if (gameDev.ID == outDev.ID)
                    throw new InvalidOperationException("Oyun sesi cihazı ile çıkış cihazı aynı olamaz (ses kendine döner).");
                var excluded = AppAudioPlan.ParseNames(_cfg.ExcludeApps);
                bool discordOnly = _cfg.CensorGameAudio && _cfg.CensorGameScope == "discord";
                if (discordOnly && !AppLoopback.Supported)
                    _log("Not: \"Yalnız Discord\" hoparlör sansürü Windows 11 ister; bütün hoparlör sesi sansürleniyor.");
                if ((excluded.Length > 0 || discordOnly) && AppLoopback.Supported)
                {
                    _chatOnly = discordOnly;
                    _log($"Oyun sesi: {gameDev.FriendlyName} (uygulama uygulama; yayına gitmeyen: {string.Join(", ", excluded)})");
                    var app = _appGame = new FilteredGameCapture(gameDev.ID, excluded, _rate, _log, splitChat: _chatOnly);
                    // Cihazın tamamına dönüldükten sonra eski yakalamanın geç gelen verisi yok sayılır
                    // (iki iş parçacığı aynı kuyruğa yazmasın).
                    app.DataAvailable += (st, chat) => { if (Running && ReferenceEquals(_appGame, app)) PushGame(st, chat); };
                    app.Failed += why => new Thread(() => FallBackToDeviceLoopback(gameDev.ID, why)) { IsBackground = true }.Start();
                }
                else
                {
                    if (excluded.Length > 0)
                        _log($"Not: Uygulama hariç tutma ({string.Join(", ", excluded)}) Windows 11 ister; bu Windows'ta oyun sesi cihazının tamamı yayına gidiyor. " +
                             "Spotify'ı yayından çıkarmak için Windows ses ayarlarında onu başka bir çıkışa yönlendirin.");
                    _log($"Oyun sesi: {gameDev.FriendlyName} (loopback)");
                    StartDeviceLoopback(gameDev);
                }
            }

            _out = new WasapiOut(outDev, AudioClientShareMode.Shared, true, 50);
            _out.Init(new MixProvider(this));
            _out.PlaybackStopped += (_, e) => OnDeviceStopped(this, new StoppedEventArgs(e.Exception));

            Running = true;
            _mic.StartRecording();
            _game?.StartRecording();
            _appGame?.Start();
            _out.Play();
            var mode = _cfg.GameAudio ? "oyun sesi de gecikmeli" : "yalnızca mikrofon";
            _log($"Ses çalışıyor. Gecikme: {_cfg.DelayMs} ms ({mode}).");
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// <summary>
    /// Tanıyıcı oluşturur. Kelime zamanları tanıyıcının ilk örneğinden sayılır; <paramref name="clock"/>
    /// takıldığı anın yayın zamanını tutar ve olaylara eklenir (yayın ortasında takılan yedek için).
    /// </summary>
    private ISpotter NewSpotter(string engine, bool game, out SpotClock clock)
    {
        var c = clock = new SpotClock();
        Action<string, double, double> hit = game
            ? (w, s, e) => OnGameHit(w, s + c.Offset, e + c.Offset)
            : (w, s, e) => OnHit(w, s + c.Offset, e + c.Offset);
        Action<double, double> grew = game
            ? (s, e) => GameCensorRaw(s + c.Offset, e + c.Offset)
            : (s, e) => CensorRaw(s + c.Offset, e + c.Offset);
        Action<string> log = game ? m => _log(LogTag.Insert(m, "[Hoparlör]")) : _log;
        ISpotter sp = engine switch
        {
            "vosk" => new VoskSpotter(_cfg.ModelPath, _words, _cfg.GrammarMode, hit, log),
            "evren" => new EvrenSpotter(_evrenKey, _cfg.WordsFile, _cfg.AllowFile, hit, log, _cfg.LogTranscript),
            // Ayrı işlemde: ekran kartı sürücüsü/whisper.cpp çökerse program kapanmaz, Whisper yeniden başlar.
            _ => new RemoteWhisperSpotter(WhisperModels.PathFor(AppContext.BaseDirectory, _cfg.WhisperModel), _cfg.WordsFile,
                                          _cfg.AllowFile, _cfg.WhisperGpu, hit, log, logTranscript: _cfg.LogTranscript),
        };
        // Aynı küfrün genişleyen aralığı: sansürle ama bip sayma.
        if (sp is RemoteWhisperSpotter w) w.Extended += grew;
        if (sp is EvrenSpotter ev) ev.Extended += grew;
        return sp;
    }

    /// <summary>Mikrofon tanıyıcısını takar; öncekini döndürür (çağıran kapatır).</summary>
    private ISpotter? AttachMic(ISpotter spotter, SpotClock clock)
    {
        _log($"Konuşma tanıma: {spotter.Description}");
        spotter.Failed += msg => OnSpotterFailed(spotter, msg);
        return _micSpot.Swap(spotter, o => clock.Offset = o);
    }

    /// <summary>
    /// Değiştirilen tanıyıcıyı birkaç saniye sonra kapatır: elindeki son sesi bitirsin, değişim
    /// anında söylenen küfür kaçmasın (artık beslenmez; zamanları kendi saatiyle doğru düşer).
    /// </summary>
    private static void Retire(ISpotter? old)
    {
        if (old is null) return;
        Task.Delay(3000).ContinueWith(_ => { try { old.Dispose(); } catch { } });
    }

    /// <summary>
    /// Hoparlör sesini de dinleyen ikinci tanıyıcı (mikrofonla aynı motor). Başlamazsa yayın
    /// durmaz; yalnız hoparlör sesi sansürsüz gider ve kayda yazılır.
    /// </summary>
    private void StartGameSpotter(string engine)
    {
        try
        {
            var sp = NewSpotter(engine, game: true, out var clock);
            sp.Failed += msg => OnGameSpotterFailed(sp, msg);
            Retire(_gameSpot.Swap(sp, o => clock.Offset = o));
            if (!Running && _gameSpot.Clear(sp)) { sp.Dispose(); return; } // bu arada Durdur'a basıldı
            _log($"Hoparlör sesi de sansürleniyor: {sp.Description}");
        }
        catch (Exception e)
        {
            _log($"UYARI: Hoparlör sansürü başlatılamadı ({e.Message}); yalnız mikrofon sansürleniyor.");
        }
    }

    private void OnGameSpotterFailed(ISpotter failed, string msg)
    {
        if (!_gameSpot.Clear(failed)) return; // zaten değiştirildi
        new Thread(failed.Dispose) { IsBackground = true }.Start(); // olay tanıyıcının kendi iş parçacığında gelir
        if (failed is EvrenSpotter && Running && WhisperModels.IsDownloaded(AppContext.BaseDirectory, _cfg.WhisperModel))
        {
            // Mikrofondaki gibi: hoparlör sansürü de durmasın, yerel Whisper'a geçsin.
            _log($"UYARI: Hoparlör sansürü: EVREN durdu ({msg}); yerel Whisper'a geçiliyor…");
            new Thread(() => { if (Running) StartGameSpotter("whisper"); }) { IsBackground = true, Name = "whisper-yedek-hoparlor" }.Start();
            return;
        }
        _log($"UYARI: Hoparlör sansürü durdu ({msg}); hoparlör sesi sansürsüz gidiyor. Yeniden denemek için Durdur → Başlat.");
    }

    private void OnGameHit(string word, double startS, double endS)
    {
        var (_, b) = GameCensorRaw(startS, endS);
        Interlocked.Increment(ref _beeps);
        var msg = $"[BİP] (hoparlör) {word}  ({startS:0.00}-{endS:0.00} sn)";
        long aired = _gameFifo.HeadIndex;
        if (b <= aired) msg += "  !! GEÇ KALINDI: hoparlördeki kelime yayına çıktı";
        else if ((long)(startS * _rate) < aired) msg += "  !! KISMEN GEÇ: kelimenin başı yayına çıktı";
        _log(msg);
    }

    private (long A, long B) GameCensorRaw(double startS, double endS)
    {
        var pad = _gameSpot.Current?.ExtraPadSec ?? (0, 0);
        return _gameCensor.AddSeconds(Math.Max(0, startS - pad.Before), endS + pad.After);
    }

    private void OnSpotterFailed(ISpotter failed, string msg)
    {
        if (!ReferenceEquals(_micSpot.Current, failed)) return; // zaten değiştirildi (ör. EVREN'e dönüldü)
        // Sansür çalışmıyorsa sansürsüz ses gitmesin: mikrofonu sustur.
        if (failed is EvrenSpotter && WhisperModels.IsDownloaded(AppContext.BaseDirectory, _cfg.WhisperModel))
        {
            _safety.Mute(_micFifo.HeadIndex);
            _log($"UYARI: EVREN durdu ({msg}). Mikrofon geçici olarak susturuldu; yerel Whisper'a geçiliyor…");
            new Thread(() => FallBackToWhisper(failed)) { IsBackground = true, Name = "whisper-yedek" }.Start();
            return;
        }
        _mute.Mute(_micFifo.HeadIndex);
        // Ölü tanıyıcı yuvada kalmasın: EVREN seçiliyse "EVREN'e dön" görünsün ve çalışsın.
        if (_micSpot.Clear(failed)) new Thread(failed.Dispose) { IsBackground = true }.Start();
        _log($"HATA: Konuşma tanıma durdu ({msg}). Güvenlik için mikrofon SUSTURULDU; " +
             (_cfg.AsrEngine == "evren" ? "internet/kredi düzelince \"EVREN'e dön\" ya da Durdur → Başlat." : "Durdur → Başlat yapın."));
    }

    /// <summary>EVREN kullanılamayınca (internet, kredi, anahtar) yayın durmadan yerel Whisper'a geçer.</summary>
    private void FallBackToWhisper(ISpotter failed)
    {
        try
        {
            if (_cfg.WhisperGpu) VulkanCompat.ApplyIfAmd(_log);
            var whisper = NewSpotter("whisper", game: false, out var clock);
            if (!Running) { whisper.Dispose(); return; }
            var old = AttachMic(whisper, clock);
            if (old is not null && !ReferenceEquals(old, failed)) Retire(old);
            failed.Dispose();
            if (!Running) { if (_micSpot.Clear(whisper)) whisper.Dispose(); return; } // bu arada Durdur'a basıldı
            _safety.Unmute(CaptureNow);
            _log("Yerel Whisper çalışıyor; mikrofon yeniden açıldı. İnternet/kredi düzelince \"EVREN'e dön\" ile geri geçebilirsiniz.");
        }
        catch (Exception e)
        {
            _mute.Mute(_micFifo.HeadIndex);
            if (_micSpot.Clear(failed)) failed.Dispose(); // "EVREN'e dön" ile kurtarılabilsin
            _log($"HATA: Yerel Whisper da başlatılamadı ({e.Message}). Güvenlik için mikrofon SUSTURULDU; " +
                 "internet/kredi düzelince \"EVREN'e dön\" ya da Durdur → Başlat.");
        }
    }

    /// <summary>
    /// Yayın durmadan uygulanabilen ayarları uygular: ses seviyeleri, sansür sesi, yayına giden
    /// uygulamalar, (EVREN seçiliyken) yedek Whisper modeli. Yayının yeniden başlatılması
    /// gerekiyorsa false (uygulama listesi değişti ama yayın uygulama uygulama yakalamadan başladı).
    /// </summary>
    public bool ApplyLive(AppConfig c)
    {
        _cfg.MicVolume = c.MicVolume; // Fill her çağrıda okur
        _cfg.GameVolume = c.GameVolume;
        if (_cfg.AsrEngine == "evren") { _cfg.WhisperModel = c.WhisperModel; _cfg.WhisperGpu = c.WhisperGpu; } // yedek için
        if (LiveSettings.CensorStyleChanged(_cfg, c))
        {
            _cfg.CensorMode = c.CensorMode;
            _cfg.CensorSound = c.CensorSound;
            _cfg.BeepHz = c.BeepHz;
            _cfg.BeepVolume = c.BeepVolume;
            _cfg.PadMs = c.PadMs;
            _censor.TakeStyle(CensorFactory.Create(_cfg, _log));
            _gameCensor.TakeStyle(CensorFactory.Create(_cfg, _ => { }));
        }
        if (c.ExcludeApps == _cfg.ExcludeApps) return true;
        _cfg.ExcludeApps = c.ExcludeApps;
        if (!Running || !_cfg.GameAudio) return true;
        if (_appGame is { } app) { app.SetExcluded(AppAudioPlan.ParseNames(c.ExcludeApps)); return true; }
        return !AppLoopback.Supported; // Windows 10: zaten cihazın tamamı gidiyor, yeniden başlatmak bir şey değiştirmez
    }

    /// <summary>Oyun sesi uygulama uygulama mı yakalanıyor (false: cihazın tamamı ya da oyun sesi kapalı).</summary>
    public bool AppCaptureActive => Running && _appGame is not null;

    /// <summary>EVREN seçiliyken mikrofon ya da hoparlör yedek Whisper'da (veya durmuş) mı.</summary>
    public bool OnBackup =>
        Running && _cfg.AsrEngine == "evren" &&
        (_micSpot.Current is not EvrenSpotter || (_cfg.GameAudio && _cfg.CensorGameAudio && _gameSpot.Current is not EvrenSpotter));

    /// <summary>
    /// Yedek Whisper'dan EVREN'e döner (tek tuş). EVREN'e ulaşılamazsa Whisper'la devam eder.
    /// Arka planda çalışır; sonuç kayda yazılır.
    /// </summary>
    public void ReturnToEvren()
    {
        if (!Running || _cfg.AsrEngine != "evren") return;
        bool mic = _micSpot.Current is not EvrenSpotter;
        bool game = _cfg.GameAudio && _cfg.CensorGameAudio && _gameSpot.Current is not EvrenSpotter;
        if (!mic && !game) { _log("Zaten EVREN çalışıyor."); return; }
        if (Interlocked.Exchange(ref _returning, 1) == 1) return;
        _log("EVREN'e dönülüyor…");
        new Thread(() =>
        {
            try
            {
                if (mic)
                {
                    var sp = NewSpotter("evren", game: false, out var clock); // ulaşılamazsa burada hata
                    if (!Running) { sp.Dispose(); return; }
                    Retire(AttachMic(sp, clock));
                    if (!Running) { if (_micSpot.Clear(sp)) sp.Dispose(); return; }
                    _safety.Unmute(CaptureNow); // yedeğe geçişte konan güvenlik susturması (gözcü gerekirse yeniden kapatır)
                    if (_mute.Muted) _log("Not: Mikrofon hâlâ susturulmuş (panik tuşu); açmak için Sustur düğmesine basın.");
                }
                if (game) StartGameSpotter("evren");
                _log("EVREN'e dönüldü.");
            }
            catch (Exception e)
            {
                _log($"UYARI: EVREN'e dönülemedi ({e.Message}); yedek Whisper'la devam ediliyor.");
            }
            finally { Volatile.Write(ref _returning, 0); }
        }) { IsBackground = true, Name = "evren-donus" }.Start();
    }

    private LinearResampler? MakeResampler(WaveFormat f, int channels) =>
        f.SampleRate == _rate ? null : new LinearResampler(f.SampleRate, _rate, channels);

    private static float[] Decode(WaveFormat f, byte[] buffer, int count, int dstChannels)
    {
        bool isFloat = f.Encoding == WaveFormatEncoding.IeeeFloat ||
                       (f is WaveFormatExtensible ext && ext.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        var x = PcmConvert.ToFloat(buffer.AsSpan(0, count), f.BitsPerSample, isFloat);
        // Mikrofon: ölü kanalı yok sayan mono; oyun sesi: 5.1/7.1 dahil stereoya karıştırma.
        return dstChannels == 1 ? PcmConvert.MicToMono(x, f.Channels) : PcmConvert.Remix(x, f.Channels, dstChannels);
    }

    private void OnMicData(object? sender, WaveInEventArgs e)
    {
        if (!Running || e.BytesRecorded == 0) return;
        var mono = Decode(_mic!.WaveFormat, e.Buffer, e.BytesRecorded, 1);
        if (_micResampler is not null) mono = _micResampler.Process(mono);
        if (mono.Length == 0) return;
        float peak = 0;
        foreach (var v in mono) peak = Math.Max(peak, Math.Abs(v));
        MicLevel = peak;
        _micFifo.Push(mono);
        // 48 kHz -> 16 kHz (alçak geçiren süzgeçle) -> konuşma tanıma
        _micSpot.Feed(_decimator.Process(mono), static (sp, x) => sp.Feed(x));
        double backlog = _micSpot.Current?.BacklogSeconds ?? 0;
        switch (_watchdog.Update(backlog, _cfg.DelayMs / 1000.0))
        {
            case WatchdogAction.Mute:
                // Çalınmakta olan yerden itibaren sessiz: yakalanamayacak küfür yayına çıkmasın.
                _safety.Mute(_micFifo.HeadIndex);
                _log($"HATA: Konuşma tanıma {backlog:0.0} sn geride kaldı; küfür zamanında yakalanamayacağı için mikrofon geçici olarak SUSTURULDU. " +
                     "Sık oluyorsa gecikmeyi artırın veya daha hızlı Whisper modeli seçin.");
                break;
            case WatchdogAction.Unmute:
                _safety.Unmute(_micFifo.HeadIndex + _micFifo.Size);
                _log("Konuşma tanıma yetişti; mikrofon yeniden açıldı.");
                break;
        }
    }

    private void StartDeviceLoopback(MMDevice gameDev)
    {
        _game = new WasapiLoopbackCapture(gameDev);
        _gameResampler = MakeResampler(_game.WaveFormat, 2);
        _game.DataAvailable += OnGameData;
        _game.RecordingStopped += OnDeviceStopped;
    }

    /// <summary>Uygulama sesi yakalama bu bilgisayarda çalışmadı: cihazın tamamına dön (yayın durmaz).</summary>
    private void FallBackToDeviceLoopback(string deviceId, string why)
    {
        var app = _appGame;
        _appGame = null;
        app?.Dispose();
        if (_chatOnly)
        {
            _chatOnly = false; // Discord artık ayrı gelmiyor: bütün hoparlör sesi sansürlensin
            _log("Hoparlör sansürü bütün hoparlör sesine geçti (Discord ayrı alınamıyor).");
        }
        if (!Running) return;
        try
        {
            using var en = new MMDeviceEnumerator();
            StartDeviceLoopback(en.GetDevice(deviceId));
            _game!.StartRecording();
            _log($"UYARI: Uygulama hariç tutma çalışmadı ({why}); oyun sesi cihazının tamamı yayına gidiyor (Spotify dahil).");
        }
        catch (Exception e)
        {
            _log($"HATA: Oyun sesi yakalanamadı ({e.Message}). Durdur → Başlat yapın.");
        }
    }

    private void OnGameData(object? sender, WaveInEventArgs e)
    {
        if (!Running || e.BytesRecorded == 0 || sender is not WasapiLoopbackCapture cap || !ReferenceEquals(cap, _game)) return;
        var st = Decode(cap.WaveFormat, e.Buffer, e.BytesRecorded, 2);
        if (_gameResampler is not null) st = _gameResampler.Process(st);
        PushGame(st);
    }

    /// <summary>Gecikme kuyruğuna ve (açıksa) hoparlör tanıyıcısına oyun sesi (iç içe stereo, programın hızında).</summary>
    private void PushGame(float[] st, float[]? chat = null)
    {
        _gameFifo.Push(st);
        if (chat is not null) _chatFifo.Push(chat); // aynı uzunlukta: iki kuyruğun kare sırası aynı kalır
        if (_cfg.CensorGameAudio)
        {
            // Stereo → mono → 16 kHz; her kare beslenir ki tanıyıcının zamanı kuyruğun kare sırasıyla aynı olsun.
            // "Yalnız Discord": tanıyıcı yalnız Discord'u duyar (müzik/efekt yanlış bip'i ve yük düşer).
            var src = _chatOnly && chat is not null ? chat : st;
            int frames = src.Length / 2;
            if (_gameMono.Length != frames) _gameMono = new float[frames];
            for (int i = 0; i < frames; i++) _gameMono[i] = 0.5f * (src[2 * i] + src[2 * i + 1]);
            // Tanıyıcı yokken de sayılır: sonradan takılan yedeğin zamanı kuyrukla aynı kalsın.
            _gameSpot.Feed(_gameDecimator.Process(_gameMono), static (sp, x) => sp.Feed(x));
            WatchGameBacklog();
        }
    }

    /// <summary>
    /// Hoparlör tanıyıcısı gecikmeye yetişemiyorsa küfür sansürsüz çıkar: mikrofondaki gibi
    /// sansürlenen hoparlör sesini (ya da "Yalnız Discord"da yalnız Discord'u) geçici olarak kıs.
    /// </summary>
    private void WatchGameBacklog()
    {
        double backlog = _gameSpot.Current?.BacklogSeconds ?? 0;
        var fifo = _chatOnly ? _chatFifo : _gameFifo;
        switch (_gameWatchdog.Update(backlog, _cfg.DelayMs / 1000.0))
        {
            case WatchdogAction.Mute:
                _gameSafety.Mute(fifo.HeadIndex);
                _log($"UYARI: Hoparlör sansürü {backlog:0.0} sn geride kaldı; küfür zamanında yakalanamayacağı için " +
                     (_chatOnly ? "Discord sesi" : "hoparlör sesi") + " geçici olarak KISILDI. Sık oluyorsa gecikmeyi artırın.");
                break;
            case WatchdogAction.Unmute:
                _gameSafety.Unmute(fifo.HeadIndex + fifo.Size);
                _log("Hoparlör sansürü yetişti; hoparlör sesi yeniden açıldı.");
                break;
        }
    }

    private void OnDeviceStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null && Running)
        {
            _log($"HATA: Ses cihazı durdu: {e.Exception.Message}");
            // Bu olay cihazın kendi iş parçacığında gelebilir; orada Dispose kendini bekler.
            Task.Run(Stop);
        }
    }

    /// <summary>Çıkış cihazının istediği kadar gecikmiş, sansürlenmiş, karıştırılmış ses üretir.</summary>
    private void Fill(Span<float> stereo)
    {
        int frames = stereo.Length / 2;
        // Fill yalnızca çıkış cihazının iş parçacığından çağrılır; tamponlar her çağrıda yeniden ayrılmaz.
        if (_fillMic.Length < frames) _fillMic = new float[frames];
        if (_fillGame.Length < frames * 2) _fillGame = new float[frames * 2];
        var mic = _fillMic.AsSpan(0, frames);
        int real = _micFifo.Pop(mic, out long start);
        _censor.Apply(mic, start, real);
        _mute.Apply(mic, start, real);
        _safety.Apply(mic, start, real);
        _holdMute.Apply(mic, start, real);
        float mg = (float)_cfg.MicVolume, gg = (float)_cfg.GameVolume;
        if (_cfg.GameAudio)
        {
            var game = _fillGame.AsSpan(0, frames * 2);
            int realGame = _gameFifo.Pop(game, out long gameStart);
            bool chatOnly = _chatOnly;
            if (!chatOnly)
            {
                _gameCensor.ApplyStereo(game, gameStart, realGame);
                _gameSafety.ApplyStereo(game, gameStart, realGame);
            }
            // "Yalnız Discord": bip yalnız Discord'a; oyun sesi kesilmeden altta sürer. Bütün hoparlör
            // sesine dönüldüyse kuyrukta kalan Discord sesi de sonuna kadar çalınır (kaybolmasın).
            if (chatOnly || _chatFifo.Size > 0)
            {
                if (_fillChat.Length < frames * 2) _fillChat = new float[frames * 2];
                var chat = _fillChat.AsSpan(0, frames * 2);
                int realChat = _chatFifo.Pop(chat, out long chatStart);
                _gameCensor.ApplyStereo(chat, chatStart, realChat);
                _gameSafety.ApplyStereo(chat, chatStart, realChat);
                for (int i = 0; i < frames * 2; i++) game[i] += chat[i];
            }
            for (int i = 0; i < frames; i++)
            {
                float m = mic[i] * mg;
                stereo[2 * i] = Math.Clamp(m + game[2 * i] * gg, -1f, 1f);
                stereo[2 * i + 1] = Math.Clamp(m + game[2 * i + 1] * gg, -1f, 1f);
            }
        }
        else
        {
            for (int i = 0; i < frames; i++)
            {
                float m = Math.Clamp(mic[i] * mg, -1f, 1f);
                stereo[2 * i] = m;
                stereo[2 * i + 1] = m;
            }
        }
    }

    private float[] _fillMic = Array.Empty<float>();
    private float[] _fillGame = Array.Empty<float>();
    private float[] _fillChat = Array.Empty<float>();

    private sealed class MixProvider : IWaveProvider
    {
        private readonly AudioEngine _e;
        public MixProvider(AudioEngine e)
        {
            _e = e;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(e._rate, 2);
        }
        public WaveFormat WaveFormat { get; }

        public int Read(byte[] buffer, int offset, int count)
        {
            count -= count % 8;
            var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer.AsSpan(offset, count));
            if (_e.Running) _e.Fill(span);
            else span.Clear();
            return count;
        }
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopping, 1) == 1) return;
        bool wasRunning = Running;
        Running = false;
        try { _mic?.StopRecording(); } catch { }
        try { _game?.StopRecording(); } catch { }
        try { _appGame?.Dispose(); } catch { }
        _appGame = null;
        try { _out?.Stop(); } catch { }
        _mic?.Dispose(); _mic = null;
        _game?.Dispose(); _game = null;
        _out?.Dispose(); _out = null;
        _micSpot.Swap(null)?.Dispose();
        _gameSpot.Swap(null)?.Dispose();
        MicLevel = 0;
        if (wasRunning) _log($"Ses durduruldu. Toplam bip: {Beeps}");
        Stopped?.Invoke();
    }

    public void Dispose() => Stop();
}
