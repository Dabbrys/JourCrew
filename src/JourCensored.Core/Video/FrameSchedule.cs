namespace JourCensored.Core.Video;

/// <summary>
/// Görüntü gecikmesi için kare halkasının zamanlama mantığı (GPU'dan bağımsız).
/// Yakalayıcı <see cref="BeginWrite"/> ile bir yuva alır, kareyi o yuvaya kopyalar,
/// <see cref="EndWrite"/> ile zamanını yazar. Çizici <see cref="SlotToShow"/> ile
/// <c>şimdi − gecikme</c>'den önceki en yeni kareyi alır. Yazılan yuva hiçbir zaman
/// o an gösterilen yuva olmaz.
/// </summary>
public sealed class FrameSchedule
{
    private readonly object _lock = new();
    private readonly long[] _times;   // -1 = boş veya yazılıyor
    private readonly long _interval;  // kareler arası en kısa süre (tick)
    private long _nextDue = long.MinValue;
    private int _writing = -1;
    private int _shown = -1;

    public int SlotCount => _times.Length;

    /// <summary>Halka boyutu: gecikme + en büyük ince ayar kadar kare + 4 yedek.</summary>
    public static int Capacity(int fps, int delayMs, int maxOffsetMs = AppConfig.MaxOffsetMs) =>
        (int)Math.Ceiling((delayMs + maxOffsetMs) * fps / 1000.0) + 4;

    /// <summary>BGRA dokular için tahmini ekran kartı belleği (bayt).</summary>
    public static long VramBytes(int width, int height, int fps, int delayMs) =>
        (long)width * height * 4 * Capacity(fps, delayMs);

    public FrameSchedule(int capacity, int fps, long ticksPerSecond)
    {
        if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (fps < 1) throw new ArgumentOutOfRangeException(nameof(fps));
        _times = Enumerable.Repeat(-1L, capacity).ToArray();
        _interval = ticksPerSecond / fps;
    }

    /// <summary>
    /// Yeni kare için yuva verir; kare fps aralığından erken geldiyse null (kare atlanır).
    /// </summary>
    public int? BeginWrite(long nowTicks)
    {
        lock (_lock)
        {
            // Çeyrek kare tolerans: kaynak ile hedef fps eşitken titreşim yüzünden kare kaçmasın.
            if (_nextDue != long.MinValue && nowTicks < _nextDue - _interval / 4) return null;
            _nextDue = _nextDue == long.MinValue || _nextDue + _interval < nowTicks - _interval
                ? nowTicks + _interval
                : _nextDue + _interval;

            int best = -1;
            for (int i = 0; i < _times.Length; i++)
            {
                if (i == _shown) continue;
                if (_times[i] < 0) { best = i; break; }           // boş yuva
                if (best < 0 || _times[i] < _times[best]) best = i; // en eski
            }
            _times[best] = -1;
            _writing = best;
            return best;
        }
    }

    public void EndWrite(int slot, long captureTicks)
    {
        lock (_lock)
        {
            _times[slot] = captureTicks;
            if (_writing == slot) _writing = -1;
        }
    }

    /// <summary>Zamanı <c>now − delay</c>'den eski olan en yeni yazılmış yuva; yoksa null.</summary>
    public int? SlotToShow(long nowTicks, long delayTicks)
    {
        lock (_lock)
        {
            long limit = nowTicks - delayTicks;
            int best = -1;
            for (int i = 0; i < _times.Length; i++)
            {
                if (i == _writing || _times[i] < 0 || _times[i] > limit) continue;
                if (best < 0 || _times[i] > _times[best]) best = i;
            }
            _shown = best;
            return best < 0 ? null : best;
        }
    }

    public long SlotTime(int slot) { lock (_lock) return _times[slot]; }

    public void Reset()
    {
        lock (_lock)
        {
            Array.Fill(_times, -1L);
            _nextDue = long.MinValue;
            _writing = _shown = -1;
        }
    }
}
