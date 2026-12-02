using NAudio.CoreAudioApi;
using NAudio.Wave;
using YayinSansuru.Core;

namespace YayinSansuru.Audio;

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
    private readonly Censor _censor;
    private readonly Decimator _decimator;
    private readonly WordList _words;

    private ISpotter? _spotter;
    private WasapiCapture? _mic;
    private WasapiLoopbackCapture? _game;
    private WasapiOut? _out;
    private LinearResampler? _micResampler, _gameResampler;
    private int _stopping;
    private readonly MuteGate _mute = new();
    private long _lastBacklogWarn;

    public bool Running { get; private set; }
    /// <summary>
    /// Panik tuşu: mikrofon çıkışını tamamen kapatır. Ses geciktiği için basıldığı
    /// anda son <c>delay_ms</c> içinde söylenenler de yayına çıkmaz.
    /// </summary>
    public bool Muted => _mute.Muted;
    public int Beeps { get; private set; }
    public float MicLevel { get; private set; }
    /// <summary>Yayına giden sesin o anki gecikmesi (ms); görüntü gecikmesi bunu izler.</summary>
    public double CurrentDelayMs => _micFifo.CurrentDelayFrames * 1000.0 / _rate;
    public event Action? Stopped;

    public AudioEngine(AppConfig cfg, Action<string> log)
    {
        _cfg = cfg;
        _log = log;
        _rate = cfg.SampleRate;
        if (_rate % ISpotter.Rate != 0) throw new ArgumentException("sample_rate 16000'in katı olmalı (ör. 48000).");
        int target = _rate * cfg.DelayMs / 1000;
        int tol = _rate * cfg.DriftToleranceMs / 1000;
        _micFifo = new DelayFifo(1, target, tol);
        _gameFifo = new DelayFifo(2, target, tol);
        _censor = CensorFactory.Create(cfg, log);
        _decimator = new Decimator(_rate / ISpotter.Rate);
        _words = WordList.FromFile(cfg.WordsFile);
        if (_words.Count == 0) throw new InvalidOperationException("Yasaklı kelime listesi boş.");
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

    /// <summary>Şu an söylenen sesi sansürle: gecikme sonunda yayında sansür sesi duyulmalı.</summary>
    public void TestBeep(double seconds = 0.5)
    {
        long now = _micFifo.HeadIndex + _micFifo.Size;
        _censor.AddSamples(now, now + (long)(_rate * seconds));
        _log($"Test: {_cfg.DelayMs} ms sonra yayında sansür sesi duyulmalı.");
    }

    private void OnHit(string word, double startS, double endS)
    {
        var (a, b) = _censor.AddSeconds(startS, endS);
        Beeps++;
        var msg = $"[BİP] {word}  ({startS:0.00}-{endS:0.00} sn)";
        long aired = _micFifo.HeadIndex;
        if (b <= aired) msg += "  !! GEÇ KALINDI: kelime yayına çıktı, gecikmeyi artırın";
        else if (a < aired) msg += "  !! KISMEN GEÇ: kelimenin başı yayına çıktı, gecikmeyi artırın";
        _log(msg);
    }

    public void Start()
    {
        _log($"Yasaklı kayıt sayısı: {_words.Count}");
        _log("Konuşma tanıma modeli yükleniyor...");
        _spotter = _cfg.AsrEngine == "vosk"
            ? new VoskSpotter(_cfg.ModelPath, _words, _cfg.GrammarMode, OnHit, _log)
            : new WhisperSpotter(WhisperModels.PathFor(AppContext.BaseDirectory, _cfg.WhisperModel), _words,
                                 _cfg.WhisperGpu, OnHit, _log, delayMs: _cfg.DelayMs);
        _log($"Konuşma tanıma: {_spotter.Description}");
        _spotter.Failed += msg =>
        {
            // Sansür çalışmıyorsa sansürsüz ses gitmesin: mikrofonu sustur.
            _mute.Mute(_micFifo.HeadIndex);
            _log($"HATA: Konuşma tanıma durdu ({msg}). Güvenlik için mikrofon SUSTURULDU; Durdur → Başlat yapın.");
        };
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
                _log($"Oyun sesi: {gameDev.FriendlyName} (loopback)");
                _game = new WasapiLoopbackCapture(gameDev);
                _gameResampler = MakeResampler(_game.WaveFormat, 2);
                _game.DataAvailable += OnGameData;
                _game.RecordingStopped += OnDeviceStopped;
            }

            _out = new WasapiOut(outDev, AudioClientShareMode.Shared, true, 50);
            _out.Init(new MixProvider(this));
            _out.PlaybackStopped += (_, e) => OnDeviceStopped(this, new StoppedEventArgs(e.Exception));

            Running = true;
            _mic.StartRecording();
            _game?.StartRecording();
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
        if (backlog > _cfg.DelayMs / 1000.0 * 0.7 && Environment.TickCount64 - _lastBacklogWarn > 10_000)
        {
            _lastBacklogWarn = Environment.TickCount64;
            _log($"UYARI: Konuşma tanıma {backlog:0.0} sn geride; işlemci yetişmiyor, kelimeler geç yakalanabilir. Gecikmeyi artırın veya oyun ayarlarını düşürün.");
        }
    }

    private void OnGameData(object? sender, WaveInEventArgs e)
    {
        if (!Running || e.BytesRecorded == 0) return;
        var st = Decode(_game!.WaveFormat, e.Buffer, e.BytesRecorded, 2);
        if (_gameResampler is not null) st = _gameResampler.Process(st);
        _gameFifo.Push(st);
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
        var mic = new float[frames];
        int real = _micFifo.Pop(mic, out long start);
        _censor.Apply(mic, start, real);
        _mute.Apply(mic, start, real);
        float mg = (float)_cfg.MicVolume, gg = (float)_cfg.GameVolume;
        float[]? game = null;
        if (_cfg.GameAudio)
        {
            game = new float[frames * 2];
            _gameFifo.Pop(game, out _);
        }
        for (int i = 0; i < frames; i++)
        {
            float m = mic[i] * mg;
            stereo[2 * i] = Math.Clamp(m + (game is null ? 0 : game[2 * i] * gg), -1f, 1f);
            stereo[2 * i + 1] = Math.Clamp(m + (game is null ? 0 : game[2 * i + 1] * gg), -1f, 1f);
        }
    }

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
        try { _out?.Stop(); } catch { }
        _mic?.Dispose(); _mic = null;
        _game?.Dispose(); _game = null;
        _out?.Dispose(); _out = null;
        _spotter?.Dispose(); _spotter = null;
        MicLevel = 0;
        if (wasRunning) _log($"Ses durduruldu. Toplam bip: {Beeps}");
        Stopped?.Invoke();
    }

    public void Dispose() => Stop();
}
