namespace JourCensored.Core.Audio;

/// <summary>
/// Bir ses kaynağını sabit süre geciktiren tampon (kanallar iç içe, float).
///
/// Giriş ve çıkış cihazlarının saatleri birebir aynı değildir; uzun yayında
/// tampon yavaşça büyür veya küçülür. Bunu düzeltmek için:
/// <list type="bullet">
/// <item>Seviye <c>target + tolerance</c> üstüne çıkarsa fazlalık atılır.</item>
/// <item>Tampon boşalırsa (ör. oyun sustuğunda Windows loopback veri göndermez)
/// kaynak, tampon tekrar <c>target</c> seviyesine dolana kadar sessiz çalınır.
/// Böylece ses geri geldiğinde de aynı gecikmeyle gelir.</item>
/// </list>
/// Her karenin yakalama sırası (<see cref="HeadIndex"/>) takip edilir; sansür
/// aralıkları bu sıraya göre uygulanır.
/// </summary>
public sealed class DelayFifo
{
    private readonly object _lock = new();
    private float[] _buf;
    private int _read;   // örnek (float) konumu
    private int _size;   // kare sayısı
    private bool _refilling = true;
    private bool _trim; // gecikme düşürüldü: sonraki Pop fazlayı atar

    public int Channels { get; }
    public int Target { get; private set; }
    public int Tolerance { get; }

    /// <summary>Kuyruğun başındaki karenin yakalama sırası.</summary>
    public long HeadIndex { get; private set; }
    public long Dropped { get; private set; }
    public int Underruns { get; private set; }

    public int Size { get { lock (_lock) return _size; } }

    /// <summary>
    /// Şu an çıkışa giden sesin ne kadar geriden geldiği (kare). Kayma düzeltmesi yüzünden
    /// hedef ile hedef + tolerans arasında oynar; görüntü gecikmesi bunu izler.
    /// </summary>
    public int CurrentDelayFrames { get { lock (_lock) return Math.Clamp(_size, Target, Target + Tolerance); } }

    public DelayFifo(int channels, int target, int tolerance)
    {
        if (channels < 1) throw new ArgumentOutOfRangeException(nameof(channels));
        Channels = channels;
        Target = target;
        Tolerance = tolerance;
        _buf = new float[Math.Max(1024, (target + tolerance) * 2) * channels];
    }

    /// <summary>
    /// Gecikmeyi yayın sürerken değiştirir. Düşürülünce aradaki ses atlanır (hiç yayına çıkmaz);
    /// artırılınca tampon yeni hedefe dolana kadar sessizlik çalınır.
    /// </summary>
    public void SetTarget(int target)
    {
        lock (_lock)
        {
            Target = target;
            if (_size > target) _trim = true;
            else if (_size < target) _refilling = true;
        }
    }

    public void Push(ReadOnlySpan<float> interleaved)
    {
        int frames = interleaved.Length / Channels;
        if (frames == 0) return;
        var data = interleaved[..(frames * Channels)];
        lock (_lock)
        {
            int need = (_size + frames) * Channels;
            if (need > _buf.Length) Grow(need);
            int write = (_read + _size * Channels) % _buf.Length;
            int first = Math.Min(data.Length, _buf.Length - write);
            data[..first].CopyTo(_buf.AsSpan(write));
            data[first..].CopyTo(_buf.AsSpan(0));
            _size += frames;
        }
    }

    private void Grow(int need)
    {
        var nb = new float[Math.Max(need, _buf.Length * 2)];
        int count = _size * Channels;
        int first = Math.Min(count, _buf.Length - _read);
        _buf.AsSpan(_read, first).CopyTo(nb);
        _buf.AsSpan(0, count - first).CopyTo(nb.AsSpan(first));
        _buf = nb;
        _read = 0;
    }

    private void Take(int frames, Span<float> dest)
    {
        int count = frames * Channels;
        int first = Math.Min(count, _buf.Length - _read);
        if (!dest.IsEmpty)
        {
            _buf.AsSpan(_read, first).CopyTo(dest);
            _buf.AsSpan(0, count - first).CopyTo(dest[first..]);
        }
        _read = (_read + count) % _buf.Length;
        _size -= frames;
        HeadIndex += frames;
    }

    /// <summary>
    /// <paramref name="dest"/> uzunluğu kadar kare doldurur (kanallar iç içe).
    /// Dönüş: gerçek kare sayısı; gerçek kareler baştadır, kalanı sessizliktir.
    /// <paramref name="start"/>: ilk karenin yakalama sırası.
    /// </summary>
    public int Pop(Span<float> dest, out long start)
    {
        int n = dest.Length / Channels;
        lock (_lock)
        {
            if (_size > Target + Tolerance || (_trim && _size > Target))
            {
                int drop = _size - Target;
                Take(drop, Span<float>.Empty);
                Dropped += drop;
            }
            _trim = false;
            start = HeadIndex;
            if (_refilling)
            {
                if (_size < Target)
                {
                    dest.Clear();
                    return 0;
                }
                _refilling = false;
            }
            int real = Math.Min(n, _size);
            Take(real, dest);
            if (real < n)
            {
                Underruns++;
                _refilling = true;
                dest[(real * Channels)..].Clear();
            }
            return real;
        }
    }
}
