namespace JourCensored.Core.Audio;

/// <summary>
/// Panik tuşu. Susturulduğu an çalınmakta olan yerden, açıldığı an yakalanmış olan yere
/// kadar her şey sessizdir: gecikme tamponunda bekleyen konuşma açılınca yayına çıkmaz.
/// </summary>
public sealed class MuteGate
{
    private readonly object _lock = new();
    private readonly List<(long A, long B)> _intervals = new();
    private long _openStart = -1;

    public bool Muted { get { lock (_lock) return _openStart >= 0; } }

    /// <param name="outputHead">O an çıkışa giden ilk örneğin yakalama sırası.</param>
    public void Mute(long outputHead) { lock (_lock) if (_openStart < 0) _openStart = outputHead; }

    /// <param name="captureIndex">O ana kadar yakalanmış örnek sayısı.</param>
    public void Unmute(long captureIndex)
    {
        lock (_lock)
        {
            if (_openStart < 0) return;
            _intervals.Add((_openStart, Math.Max(_openStart, captureIndex)));
            _openStart = -1;
        }
    }

    public void Apply(Span<float> mono, long start, int real) => ApplyFrames(mono, 1, start, real);

    /// <summary>İç içe stereo üzerinde (aralıklar kare indeksiyle).</summary>
    public void ApplyStereo(Span<float> interleaved, long start, int realFrames) => ApplyFrames(interleaved, 2, start, realFrames);

    private void ApplyFrames(Span<float> buf, int ch, long start, int real)
    {
        if (real <= 0) return;
        long end = start + real;
        lock (_lock)
        {
            _intervals.RemoveAll(iv => iv.B <= start);
            var all = _openStart >= 0 ? _intervals.Append((_openStart, long.MaxValue)) : _intervals;
            foreach (var (a, b) in all)
            {
                long s = Math.Max(a, start), e = Math.Min(b, end);
                if (s < e) buf.Slice((int)(s - start) * ch, (int)(e - s) * ch).Clear();
            }
        }
    }
}
