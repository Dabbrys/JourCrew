namespace YayinSansuru.Core.Whisper;

/// <summary>
/// Whisper için kayan pencere: son <c>windowSec</c> saniyelik sesi tutar. Tanıma geride
/// kalırsa eski pencereler atlanır, her zaman en yeni pencere verilir (kuyruk birikmez).
/// Sessiz pencereler verilmez: ekran kartı boşa çalışmaz, Whisper sessizlikte uydurmaz.
/// </summary>
public sealed class SlidingWindow
{
    private readonly object _lock = new();
    private readonly float[] _ring;
    private readonly double _silenceRms;
    private long _total;
    private long _lastTaken;

    public int Rate { get; }
    public int WindowSamples => _ring.Length;

    /// <param name="silenceRms">
    /// Pencerenin en gürültülü 30 ms'lik diliminin RMS'i bunun altındaysa pencere sessizdir.
    /// Bütün pencerenin ortalamasına bakılmaz: kısık mikrofonda 3 sn içindeki kısa bir küfür
    /// ortalamayı eşiğin altında bırakıp atlanırdı.
    /// </param>
    public SlidingWindow(int rate, double windowSec, double silenceRms = 0.01)
    {
        Rate = rate;
        _ring = new float[Math.Max(1, (int)(rate * windowSec))];
        _silenceRms = silenceRms;
    }

    /// <summary>Son alınan (işlenen veya sessiz diye atlanan) pencerenin bittiği örnek sırası.</summary>
    public long LastTakenEnd { get { lock (_lock) return _lastTaken; } }

    /// <summary>Şimdiye kadar eklenen örnek sayısı (yakalama sırası).</summary>
    public long TotalSamples { get { lock (_lock) return _total; } }

    public void Push(ReadOnlySpan<float> x)
    {
        lock (_lock)
        {
            long newTotal = _total + x.Length;
            if (x.Length >= _ring.Length) x = x[^_ring.Length..]; // yalnızca son pencere tutulur
            int pos = (int)((newTotal - x.Length) % _ring.Length);
            int first = Math.Min(x.Length, _ring.Length - pos);
            x[..first].CopyTo(_ring.AsSpan(pos));
            x[first..].CopyTo(_ring.AsSpan(0));
            _total = newTotal;
        }
    }

    /// <summary>
    /// Son pencereyi verir. Son alınandan beri en az <paramref name="minNewSamples"/> yeni örnek
    /// yoksa veya pencere sessizse false (sessiz pencere yine de tüketilir).
    /// </summary>
    public bool TryTake(long minNewSamples, out float[] window, out long startIndex)
    {
        lock (_lock)
        {
            window = Array.Empty<float>();
            startIndex = 0;
            if (_total - _lastTaken < minNewSamples) return false;
            int len = (int)Math.Min(_ring.Length, _total);
            startIndex = _total - len;
            window = new float[len];
            for (int i = 0; i < len; i++) window[i] = _ring[(int)((startIndex + i) % _ring.Length)];
            _lastTaken = _total;
        }
        return window.Length > 0 && LoudestFrameRms(window, Math.Max(1, Rate * 30 / 1000)) >= _silenceRms;
    }

    private static double LoudestFrameRms(float[] x, int frame)
    {
        double best = 0;
        for (int s = 0; s < x.Length; s += frame)
        {
            int n = Math.Min(frame, x.Length - s);
            double sum = 0;
            for (int i = s; i < s + n; i++) sum += x[i] * (double)x[i];
            best = Math.Max(best, Math.Sqrt(sum / n));
        }
        return best;
    }
}
