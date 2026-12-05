namespace JourCensored.Core.Audio;

/// <summary>
/// Ayrı ayrı yakalanan uygulama seslerini (stereo, aynı örnekleme hızı) tek akışa karıştırır.
/// Her akışın kendi kuyruğu vardır; eksik kalan akış o an için sessiz sayılır. Bir akış
/// <c>maxBufferedFrames</c>'ten fazla birikirse en eski kareleri atılır: gecikme büyümesin.
/// Kilitlidir: yakalama ve karıştırma farklı iş parçacıklarından çağrılabilir.
/// </summary>
public sealed class StreamMixer
{
    private readonly int _max;
    private readonly Dictionary<int, Queue<(float L, float R)>> _streams = new();
    private readonly object _lock = new();

    public StreamMixer(int maxBufferedFrames) => _max = Math.Max(1, maxBufferedFrames);

    public void Push(int id, ReadOnlySpan<float> stereo)
    {
        lock (_lock)
        {
            if (!_streams.TryGetValue(id, out var q)) _streams[id] = q = new Queue<(float, float)>();
            for (int i = 0; i + 1 < stereo.Length; i += 2) q.Enqueue((stereo[i], stereo[i + 1]));
            while (q.Count > _max) q.Dequeue();
        }
    }

    public void Remove(int id)
    {
        lock (_lock) _streams.Remove(id);
    }

    /// <summary>Bekleyen en büyük kare sayısı (karıştırma temposunu ayarlamak için).</summary>
    public int MaxBuffered
    {
        get { lock (_lock) return _streams.Count == 0 ? 0 : _streams.Values.Max(q => q.Count); }
    }

    /// <summary>
    /// Sohbet akışlarını (<paramref name="chatIds"/>) ayrı karıştırır: yalnız onlar sansürlenebilsin.
    /// İki çıkış aynı kareleri kapsar; toplamları <see cref="Mix(int)"/> ile aynıdır.
    /// </summary>
    public float[] Mix(int frames, IReadOnlySet<int> chatIds, out float[] chat)
    {
        var outp = new float[frames * 2];
        chat = new float[frames * 2];
        lock (_lock)
        {
            foreach (var (id, q) in _streams)
            {
                var dst = chatIds.Contains(id) ? chat : outp;
                Trim(q, frames);
                int n = Math.Min(frames, q.Count);
                for (int i = 0; i < n; i++)
                {
                    var (l, r) = q.Dequeue();
                    dst[2 * i] += l;
                    dst[2 * i + 1] += r;
                }
            }
        }
        return outp;
    }

    /// <summary>
    /// Uygulamanın ses saati karıştırma saatinden biraz hızlıysa kuyruk yavaşça dolar; tavana
    /// çarpınca blok halinde atılırsa tık duyulur. Payın yarısını aşınca her karıştırmada tek kare
    /// atılır (duyulmaz) ve kuyruk tavana varmadan dengelenir.
    /// </summary>
    private void Trim(Queue<(float L, float R)> q, int frames)
    {
        if (q.Count > frames + _max / 2) q.Dequeue();
    }

    public float[] Mix(int frames)
    {
        var outp = new float[frames * 2];
        lock (_lock)
        {
            foreach (var q in _streams.Values)
            {
                Trim(q, frames);
                int n = Math.Min(frames, q.Count);
                for (int i = 0; i < n; i++)
                {
                    var (l, r) = q.Dequeue();
                    outp[2 * i] += l;
                    outp[2 * i + 1] += r;
                }
            }
        }
        return outp;
    }
}
