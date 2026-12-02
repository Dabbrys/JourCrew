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

    public SlidingWindow(int rate, double windowSec, double silenceRms = 0.005)
    {
        Rate = rate;
        _ring = new float[Math.Max(1, (int)(rate * windowSec))];
        _silenceRms = silenceRms;
    }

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
        double sum = 0;
        foreach (var v in window) sum += v * (double)v;
        return window.Length > 0 && Math.Sqrt(sum / window.Length) >= _silenceRms;
    }
}
