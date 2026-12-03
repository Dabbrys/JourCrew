namespace JourCensored.Core.Audio;

/// <summary>
/// Örnekleme hızını tam sayı katına böler (ör. 48 kHz → 16 kHz).
///
/// Basit ortalama almak yüksek frekansları konuşma bandına katlar (aliasing)
/// ve tanımayı bozar. Burada önce alçak geçiren bir FIR süzgeç uygulanır,
/// sonra her <c>factor</c>'üncü örnek alınır. Bloklar arasında durum saklanır;
/// akış hangi boyutta bloklara bölünürse bölünsün sonuç aynıdır.
/// </summary>
public sealed class Decimator
{
    private readonly float[] _h;
    private readonly float[] _hist;   // son (taps-1) giriş örneği
    private int _phase;

    public int Factor { get; }

    public Decimator(int factor, int? taps = null)
    {
        if (factor < 1) throw new ArgumentOutOfRangeException(nameof(factor));
        Factor = factor;
        int n = taps ?? 32 * factor + 1;
        // Kesim: yeni Nyquist'in %90'ı (16 kHz için ~7,2 kHz). Blackman pencereli sinc.
        double cutoff = 0.45 / factor;
        var h = new double[n];
        for (int i = 0; i < n; i++)
        {
            double m = i - (n - 1) / 2.0;
            double x = 2 * cutoff * m;
            double sinc = x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
            double win = n == 1 ? 1 : 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)) + 0.08 * Math.Cos(4 * Math.PI * i / (n - 1));
            h[i] = 2 * cutoff * sinc * win;
        }
        double sum = h.Sum();
        _h = h.Select(v => (float)(v / sum)).ToArray();
        _hist = new float[n - 1];
    }

    public float[] Process(ReadOnlySpan<float> x)
    {
        if (Factor == 1) return x.ToArray();
        int histLen = _hist.Length;
        var buf = new float[histLen + x.Length];
        _hist.CopyTo(buf, 0);
        x.CopyTo(buf.AsSpan(histLen));

        // y[i] = sum_k h[k] * buf[i + histLen - k]; yalnızca alınacak örnekler hesaplanır.
        int count = _phase < x.Length ? (x.Length - _phase + Factor - 1) / Factor : 0;
        var y = new float[count];
        for (int j = 0; j < count; j++)
        {
            int i = _phase + j * Factor + histLen;
            float acc = 0;
            for (int k = 0; k < _h.Length; k++) acc += _h[k] * buf[i - k];
            y[j] = acc;
        }
        buf.AsSpan(buf.Length - histLen).CopyTo(_hist);
        _phase = ((_phase - x.Length) % Factor + Factor) % Factor;
        return y;
    }
}
