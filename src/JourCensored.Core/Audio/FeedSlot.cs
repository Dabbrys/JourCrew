namespace JourCensored.Audio;

/// <summary>
/// Yayın sürerken değiştirilebilen tanıyıcı yuvası. Tanıyıcılar kelime zamanlarını kendilerine
/// verilen ilk örnekten sayar; yayının ortasında takılan (ör. EVREN düşünce yedek Whisper)
/// tanıyıcının zamanlarına, takıldığı ana kadar beslenen ses süresi eklenmelidir, yoksa bip
/// yayının başına, yani çoktan çalınmış sese düşer. Besleme ile değiştirme aynı kilitte
/// olduğundan kayma tam örnek doğruluğundadır.
/// </summary>
public sealed class FeedSlot<T> where T : class
{
    private readonly object _lock = new();
    private readonly int _rate;
    private long _fed;
    private volatile T? _current;

    public FeedSlot(int rate) => _rate = rate;

    public T? Current => _current;

    /// <summary>Şu ana kadar beslenen ses (yuvada tanıyıcı yokken gelenler de sayılır).</summary>
    public double FedSeconds
    {
        get { lock (_lock) return _fed / (double)_rate; }
    }

    /// <summary>Sesi o anki tanıyıcıya verir ve sayar.</summary>
    public void Feed(float[] x, Action<T, float[]> feed)
    {
        lock (_lock)
        {
            if (_current is { } c) feed(c, x);
            _fed += x.Length;
        }
    }

    /// <summary>
    /// Yeni tanıyıcıyı takar. <paramref name="offset"/>, ilk besleme başlamadan (kilit içinde)
    /// tanıyıcının sıfır anının yayın sesindeki yeriyle (sn) çağrılır.
    /// </summary>
    public T? Swap(T? next, Action<double>? offset = null)
    {
        lock (_lock)
        {
            offset?.Invoke(_fed / (double)_rate);
            var old = _current;
            _current = next;
            return old;
        }
    }

    /// <summary>Yalnız <paramref name="expected"/> hâlâ takılıysa çıkarır (eski tanıyıcının geç gelen olayı yenisini sökmesin).</summary>
    public bool Clear(T expected)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(_current, expected)) return false;
            _current = null;
            return true;
        }
    }
}

/// <summary>Bir tanıyıcının sıfır anı (sn); olaylar başka iş parçacığından okur.</summary>
public sealed class SpotClock
{
    private double _offset;
    public double Offset
    {
        get => Volatile.Read(ref _offset);
        set => Volatile.Write(ref _offset, value);
    }
}
