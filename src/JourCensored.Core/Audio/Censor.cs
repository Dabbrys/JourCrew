namespace JourCensored.Core.Audio;

public enum CensorMode { Beep, Silence, Sound }

/// <summary>
/// Algılanan kelimelerin olduğu aralıkları bip, sessizlik veya bir ses dosyasıyla değiştirir.
/// Aralıklar mikrofonun yakalama sırasına (örnek indeksine) göre tutulur.
/// </summary>
public sealed class Censor
{
    private readonly object _lock = new();
    private readonly List<(long A, long B)> _intervals = new();
    private readonly int _fade;
    // Sansür sesi yayın sürerken değiştirilebilir (bekleyen aralıklar korunur): tek nesne, birlikte değişir.
    private sealed record Style(int Pad, double BeepHz, float Gain, CensorMode Mode, float[]? Sound);
    private volatile Style _style;

    public int Rate { get; }
    public double BeepHz => _style.BeepHz;
    /// <summary>Bip ve ses dosyasının seviyesi.</summary>
    public float Gain => _style.Gain;
    public CensorMode Mode => _style.Mode;

    public Censor(int rate, double padMs = 80, double beepHz = 1000, float gain = 0.25f,
                  double fadeMs = 5, CensorMode mode = CensorMode.Beep, float[]? sound = null)
    {
        if (mode == CensorMode.Sound && (sound is null || sound.Length == 0))
            throw new ArgumentException("Ses dosyası modu için ses verisi gerekli", nameof(sound));
        Rate = rate;
        _style = new Style((int)(rate * padMs / 1000), beepHz, gain, mode, sound);
        _fade = Math.Max(1, (int)(rate * fadeMs / 1000));
    }

    /// <summary>
    /// Sansür sesini (mod, bip sıklığı/seviyesi, ses dosyası, pay) <paramref name="from"/>'dan alır;
    /// bekleyen aralıklar korunur. Yayın sürerken ayar değişince çağrılır.
    /// </summary>
    public void TakeStyle(Censor from)
    {
        if (from.Rate != Rate) throw new ArgumentException("Örnekleme hızları farklı", nameof(from));
        _style = from._style;
    }

    public int PendingCount { get { lock (_lock) return _intervals.Count; } }

    /// <summary>Yakalama sırasına göre [a, b) aralığını sansürle.</summary>
    public (long A, long B) AddSamples(long a, long b)
    {
        lock (_lock) _intervals.Add((a, b));
        return (a, b);
    }

    /// <summary>Açık uçlu aralık başlat (ör. basılı tutunca bip): <see cref="Close"/> çağrılana kadar sürer.</summary>
    public void Open(long a) => AddSamples(a, long.MaxValue);

    /// <summary><see cref="Open"/> ile başlatılan aralığı <paramref name="b"/>'de bitir.</summary>
    public void Close(long a, long b)
    {
        lock (_lock)
        {
            int i = _intervals.FindIndex(iv => iv.A == a && iv.B == long.MaxValue);
            if (i >= 0) _intervals[i] = (a, Math.Max(a, b));
        }
    }

    public (long A, long B) AddSeconds(double startS, double endS) =>
        AddSamples(Math.Max(0, (long)(startS * Rate) - _style.Pad), (long)(endS * Rate) + _style.Pad);

    private float Replacement(Style st, long idx) => st.Mode switch
    {
        CensorMode.Silence => 0f,
        CensorMode.Sound => st.Gain * st.Sound![(int)(idx % st.Sound.Length)],
        _ => (float)(st.Gain * Math.Sin(2 * Math.PI * st.BeepHz * idx / Rate)),
    };

    /// <summary>
    /// <c>mono[..real]</c> üzerinde (yerinde) sansür uygular. Sansürlenen örnek sayısını döndürür.
    /// </summary>
    public int Apply(Span<float> mono, long start, int real) => ApplyFrames(mono, 1, start, real);

    /// <summary>
    /// Sol/sağ sıralı stereo <c>interleaved[..2·realFrames]</c> üzerinde sansür (hoparlör sesi);
    /// aralıklar kare indeksiyle tutulur. Sansürlenen kare sayısını döndürür.
    /// </summary>
    public int ApplyStereo(Span<float> interleaved, long start, int realFrames) => ApplyFrames(interleaved, 2, start, realFrames);

    private int ApplyFrames(Span<float> buf, int channels, long start, int real)
    {
        if (real <= 0) return 0;
        long end = start + real;
        (long A, long B)[] hits;
        lock (_lock)
        {
            // Artık geçmişte kalan aralıkları at.
            _intervals.RemoveAll(iv => iv.B <= start);
            hits = _intervals.Where(iv => iv.A < end).ToArray();
        }
        if (hits.Length == 0) return 0;
        var st = _style;
        int count = 0;
        for (int i = 0; i < real; i++)
        {
            long idx = start + i;
            double m = 0;
            foreach (var (a, b) in hits)
            {
                // Kenarlarda kısa yumuşak geçiş: tık sesi olmasın.
                double ramp = Math.Clamp(Math.Min(idx - a, (double)b - idx) / _fade, 0, 1);
                if (ramp > m) m = ramp;
            }
            if (m <= 0) continue;
            float r = Replacement(st, idx);
            for (int ch = 0; ch < channels; ch++)
            {
                int j = i * channels + ch;
                buf[j] = (float)(buf[j] * (1 - m) + r * m);
            }
            count++;
        }
        return count;
    }
}

/// <summary>Ayarlardan <see cref="Censor"/> üretir; hatalı ayarda bip'e döner.</summary>
public static class CensorFactory
{
    public static Censor Create(AppConfig cfg, Action<string> log)
    {
        var mode = cfg.CensorMode switch
        {
            "beep" => CensorMode.Beep,
            "silence" => CensorMode.Silence,
            "sound" => CensorMode.Sound,
            _ => (CensorMode?)null,
        };
        float[]? sound = null;
        if (mode is null)
        {
            log($"UYARI: Bilinmeyen sansür modu '{cfg.CensorMode}'. Bip kullanılacak.");
            mode = CensorMode.Beep;
        }
        else if (mode == CensorMode.Sound)
        {
            try { sound = WavReader.Load(cfg.CensorSound, cfg.SampleRate); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                log($"UYARI: Sansür ses dosyası okunamadı ({e.Message}). Bip kullanılacak.");
                mode = CensorMode.Beep;
            }
        }
        return new Censor(cfg.SampleRate, cfg.PadMs, cfg.BeepHz, (float)cfg.BeepVolume, mode: mode.Value, sound: sound);
    }
}
