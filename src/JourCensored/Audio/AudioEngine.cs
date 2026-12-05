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

    private volatile ISpotter? _spotter;
    // Hoparlör sesi (oyun, Discord, müzik) için ikinci tanıyıcı ve ayrı sansür (kare indeksiyle).
    private volatile ISpotter? _gameSpotter;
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
        var pad = _spotter?.ExtraPadSec ?? (0, 0);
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
        Attach(_cfg.AsrEngine switch
        {
            "vosk" => new VoskSpotter(_cfg.ModelPath, _words, _cfg.GrammarMode, OnHit, _log),
            "evren" => new EvrenSpotter(_evrenKey, _cfg.WordsFile, _cfg.AllowFile, OnHit, _log, _cfg.LogTranscript),
            _ => NewWhisper(),
        });
        if (_cfg.GameAudio && _cfg.CensorGameAudio) StartGameSpotter();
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
                    _appGame = new FilteredGameCapture(gameDev.ID, excluded, _rate, _log, splitChat: _chatOnly);
                    _appGame.DataAvailable += (st, chat) => { if (Running) PushGame(st, chat); };
                    _appGame.Failed += why => new Thread(() => FallBackToDeviceLoopback(gameDev.ID, why)) { IsBackground = true }.Start();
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
    /// Hoparlör sesini de dinleyen ikinci tanıyıcı (mikrofonla aynı motor). Başlamazsa yayın
    /// durmaz; yalnız hoparlör sesi sansürsüz gider ve kayda yazılır.
    /// </summary>
    private void StartGameSpotter()
    {
        void Log(string m) => _log(LogTag.Insert(m, "[Hoparlör]"));
        try
        {
            ISpotter sp = _cfg.AsrEngine switch
            {
                "vosk" => new VoskSpotter(_cfg.ModelPath, _words, _cfg.GrammarMode, OnGameHit, Log),
                "evren" => new EvrenSpotter(_evrenKey, _cfg.WordsFile, _cfg.AllowFile, OnGameHit, Log, _cfg.LogTranscript),
                _ => new RemoteWhisperSpotter(WhisperModels.PathFor(AppContext.BaseDirectory, _cfg.WhisperModel), _cfg.WordsFile,
                                              _cfg.AllowFile, _cfg.WhisperGpu, OnGameHit, Log, logTranscript: _cfg.LogTranscript),
            };
            if (sp is RemoteWhisperSpotter w) w.Extended += (a, b) => GameCensorRaw(a, b);
            if (sp is EvrenSpotter ev) ev.Extended += (a, b) => GameCensorRaw(a, b);
            sp.Failed += msg =>
            {
                if (!ReferenceEquals(_gameSpotter, sp)) return;
                _gameSpotter = null;
                _log($"UYARI: Hoparlör sansürü durdu ({msg}); hoparlör sesi sansürsüz gidiyor. Yeniden denemek için Durdur → Başlat.");
                new Thread(sp.Dispose) { IsBackground = true }.Start(); // olay tanıyıcının kendi iş parçacığında gelir
            };
            _gameSpotter = sp;
            _log($"Hoparlör sesi de sansürleniyor: {sp.Description}");
        }
        catch (Exception e)
        {
            _log($"UYARI: Hoparlör sansürü başlatılamadı ({e.Message}); yalnız mikrofon sansürleniyor.");
        }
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
        var pad = _gameSpotter?.ExtraPadSec ?? (0, 0);
        return _gameCensor.AddSeconds(Math.Max(0, startS - pad.Before), endS + pad.After);
    }

    /// <summary>Ayrı işlemde: ekran kartı sürücüsü/whisper.cpp çökerse program kapanmaz, Whisper yeniden başlar.</summary>
    private RemoteWhisperSpotter NewWhisper() =>
        new(WhisperModels.PathFor(AppContext.BaseDirectory, _cfg.WhisperModel), _cfg.WordsFile, _cfg.AllowFile,
            _cfg.WhisperGpu, OnHit, _log, logTranscript: _cfg.LogTranscript);

    private void Attach(ISpotter spotter)
    {
        _log($"Konuşma tanıma: {spotter.Description}");
        // Aynı küfrün genişleyen aralığı: sansürle ama bip sayma.
        if (spotter is RemoteWhisperSpotter whisper) whisper.Extended += (s, e) => CensorRaw(s, e);
        if (spotter is EvrenSpotter evren) evren.Extended += (s, e) => CensorRaw(s, e);
        spotter.Failed += msg => OnSpotterFailed(spotter, msg);
        _spotter = spotter;
    }

    private void OnSpotterFailed(ISpotter failed, string msg)
    {
        // Sansür çalışmıyorsa sansürsüz ses gitmesin: mikrofonu sustur.
        if (failed is EvrenSpotter && WhisperModels.IsDownloaded(AppContext.BaseDirectory, _cfg.WhisperModel))
        {
            _safety.Mute(_micFifo.HeadIndex);
            _log($"UYARI: EVREN durdu ({msg}). Mikrofon geçici olarak susturuldu; yerel Whisper'a geçiliyor…");
            new Thread(() => FallBackToWhisper(failed)) { IsBackground = true, Name = "whisper-yedek" }.Start();
            return;
        }
        _mute.Mute(_micFifo.HeadIndex);
        _log($"HATA: Konuşma tanıma durdu ({msg}). Güvenlik için mikrofon SUSTURULDU; Durdur → Başlat yapın.");
    }

    /// <summary>EVREN kullanılamayınca (internet, kredi, anahtar) yayın durmadan yerel Whisper'a geçer.</summary>
    private void FallBackToWhisper(ISpotter failed)
    {
        try
        {
            if (_cfg.WhisperGpu) VulkanCompat.ApplyIfAmd(_log);
            var whisper = NewWhisper();
            if (!Running) { whisper.Dispose(); return; }
            Attach(whisper);
            if (!Running) { whisper.Dispose(); return; } // bu arada Durdur'a basıldı
            failed.Dispose();
            _safety.Unmute(CaptureNow);
            _log("Yerel Whisper çalışıyor; mikrofon yeniden açıldı. EVREN'e dönmek için Durdur → Başlat yapın.");
        }
        catch (Exception e)
        {
            _mute.Mute(_micFifo.HeadIndex);
            _log($"HATA: Yerel Whisper da başlatılamadı ({e.Message}). Güvenlik için mikrofon SUSTURULDU; Durdur → Başlat yapın.");
        }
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
        _spotter?.Feed(_decimator.Process(mono));
        double backlog = _spotter?.BacklogSeconds ?? 0;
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
        if (!Running || e.BytesRecorded == 0 || sender is not WasapiLoopbackCapture cap) return;
        var st = Decode(cap.WaveFormat, e.Buffer, e.BytesRecorded, 2);
        if (_gameResampler is not null) st = _gameResampler.Process(st);
        PushGame(st);
    }

    /// <summary>Gecikme kuyruğuna ve (açıksa) hoparlör tanıyıcısına oyun sesi (iç içe stereo, programın hızında).</summary>
    private void PushGame(float[] st, float[]? chat = null)
    {
        _gameFifo.Push(st);
        if (chat is not null) _chatFifo.Push(chat); // aynı uzunlukta: iki kuyruğun kare sırası aynı kalır
        if (_gameSpotter is { } sp)
        {
            // Stereo → mono → 16 kHz; her kare beslenir ki tanıyıcının zamanı kuyruğun kare sırasıyla aynı olsun.
            // "Yalnız Discord": tanıyıcı yalnız Discord'u duyar (müzik/efekt yanlış bip'i ve yük düşer).
            var src = _chatOnly && chat is not null ? chat : st;
            int frames = src.Length / 2;
            if (_gameMono.Length != frames) _gameMono = new float[frames];
            for (int i = 0; i < frames; i++) _gameMono[i] = 0.5f * (src[2 * i] + src[2 * i + 1]);
            sp.Feed(_gameDecimator.Process(_gameMono));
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
            if (_chatOnly)
            {
                // Bip yalnız Discord'a; oyun sesi kesilmeden altta sürer.
                if (_fillChat.Length < frames * 2) _fillChat = new float[frames * 2];
                var chat = _fillChat.AsSpan(0, frames * 2);
                int realChat = _chatFifo.Pop(chat, out long chatStart);
                _gameCensor.ApplyStereo(chat, chatStart, realChat);
                for (int i = 0; i < frames * 2; i++) game[i] += chat[i];
            }
            else _gameCensor.ApplyStereo(game, gameStart, realGame);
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
        _spotter?.Dispose(); _spotter = null;
        var gs = _gameSpotter;
        _gameSpotter = null;
        gs?.Dispose();
        MicLevel = 0;
        if (wasRunning) _log($"Ses durduruldu. Toplam bip: {Beeps}");
        Stopped?.Invoke();
    }

    public void Dispose() => Stop();
}
