namespace JourCensored.Core.Audio;

/// <summary>
/// Durumlu doğrusal yeniden örnekleyici (ör. 44,1 kHz cihaz → 48 kHz). Bloklar arası
/// konum saklanır; uzun yayında süre kaymaz.
/// </summary>
public sealed class LinearResampler
{
    private readonly int _channels;
    private readonly double _step;
    private float[]? _prev;   // önceki bloğun son karesi
    private double _t;        // genişletilmiş dizideki konum (0 = _prev)

    public LinearResampler(int srcRate, int dstRate, int channels)
    {
        _channels = channels;
        _step = (double)srcRate / dstRate;
    }

    public float[] Process(float[] x)
    {
        int ch = _channels;
        int frames = x.Length / ch;
        if (frames == 0) return Array.Empty<float>();
        if (_step == 1.0) return x;
        int off = _prev is null ? 0 : 1;
        int extLen = frames + off;
        float At(int i, int c) => i < off ? _prev![c] : x[(i - off) * ch + c];

        var y = new List<float>((int)(frames / _step + 2) * ch);
        while (_t <= extLen - 1)
        {
            int i = (int)_t;
            double f = _t - i;
            if (f > 0 && i + 1 >= extLen) break;
            for (int c = 0; c < ch; c++)
                y.Add(f == 0 ? At(i, c) : (float)(At(i, c) * (1 - f) + At(i + 1, c) * f));
            _t += _step;
        }
        _prev = x[((frames - 1) * ch)..(frames * ch)];
        _t -= extLen - 1;
        return y.ToArray();
    }
}
