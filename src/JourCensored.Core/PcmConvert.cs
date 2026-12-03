using System.Buffers.Binary;

namespace JourCensored.Core;

/// <summary>Ses cihazlarından gelen bayt verisini float'a ve istenen kanal sayısına çevirir.</summary>
public static class PcmConvert
{
    /// <summary>İç içe kanallı bayt verisini float'a çevirir (8/16/24/32 bit PCM veya 32 bit float).</summary>
    public static float[] ToFloat(ReadOnlySpan<byte> data, int bits, bool isFloat)
    {
        int width = bits / 8;
        if (width < 1 || width > 4 || (isFloat && bits != 32))
            throw new NotSupportedException($"Desteklenmeyen ses biçimi: {bits} bit");
        var y = new float[data.Length / width];
        for (int i = 0; i < y.Length; i++)
        {
            var s = data.Slice(i * width, width);
            y[i] = isFloat ? BinaryPrimitives.ReadSingleLittleEndian(s) : width switch
            {
                1 => (s[0] - 128) / 128f,
                2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                3 => ((s[0] | (s[1] << 8) | (s[2] << 16)) << 8 >> 8) / 8388608f,
                _ => (float)(BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648.0),
            };
        }
        return y;
    }

    /// <summary>
    /// Mikrofon için mono: ses taşıyan kanalların ortalaması. Stereo mikrofonlarda bir kanal
    /// ölüyse (bu bloktaki enerjisi diğerinin %10'undan azsa) yok sayılır; ses yarıya düşmez.
    /// </summary>
    public static float[] MicToMono(float[] x, int channels)
    {
        if (channels == 1) return x;
        int frames = x.Length / channels;
        var energy = new double[channels];
        for (int i = 0; i < frames * channels; i++) energy[i % channels] += x[i] * (double)x[i];
        double max = energy.Max();
        var live = Enumerable.Range(0, channels).Where(c => max == 0 || energy[c] >= max * 0.01).ToArray(); // %10 genlik = %1 enerji
        var y = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            foreach (int c in live) sum += x[f * channels + c];
            y[f] = sum / live.Length;
        }
        return y;
    }

    private const float Minus3dB = 0.7071f;

    /// <summary>
    /// Çok kanallı düzeni stereoya indirmek için her kanalın (sol, sağ) ağırlığı (WAVE kanal sırası).
    /// Orta kanal (diyaloglar) iki tarafa da gider; LFE atılır; arka/yan kanallar kendi tarafına.
    /// </summary>
    private static (float L, float R)[] StereoWeights(int channels)
    {
        (float, float) fl = (1, 0), fr = (0, 1), fc = (Minus3dB, Minus3dB), lfe = (0, 0),
                       bl = (Minus3dB, 0), br = (0, Minus3dB), bc = (0.5f, 0.5f);
        return channels switch
        {
            3 => new[] { fl, fr, fc },
            4 => new[] { fl, fr, bl, br },
            5 => new[] { fl, fr, fc, bl, br },
            6 => new[] { fl, fr, fc, lfe, bl, br },
            7 => new[] { fl, fr, fc, lfe, bc, bl, br },
            8 => new[] { fl, fr, fc, lfe, bl, br, bl, br },
            _ => Enumerable.Range(0, channels).Select(c => c == 0 ? fl : c == 1 ? fr : lfe).ToArray(),
        };
    }

    /// <summary>
    /// Kanal sayısını değiştirir: 1'e indirirken ortalama alır; 2'ye çıkarırken monoyu
    /// çoğaltır; çok kanallıdan (5.1, 7.1...) 2'ye inerken orta ve arka kanalları karıştırır.
    /// </summary>
    public static float[] Remix(float[] x, int srcChannels, int dstChannels)
    {
        if (srcChannels == dstChannels) return x;
        int frames = x.Length / srcChannels;
        var y = new float[frames * dstChannels];
        var weights = dstChannels == 2 && srcChannels > 2 ? StereoWeights(srcChannels) : null;
        for (int f = 0; f < frames; f++)
        {
            int si = f * srcChannels;
            if (dstChannels == 1)
            {
                float sum = 0;
                for (int c = 0; c < srcChannels; c++) sum += x[si + c];
                y[f] = sum / srcChannels;
            }
            else if (weights is not null)
            {
                float l = 0, r = 0;
                for (int c = 0; c < srcChannels; c++)
                {
                    l += x[si + c] * weights[c].L;
                    r += x[si + c] * weights[c].R;
                }
                y[2 * f] = l;
                y[2 * f + 1] = r;
            }
            else
            {
                for (int c = 0; c < dstChannels; c++)
                    y[f * dstChannels + c] = x[si + (srcChannels == 1 ? 0 : Math.Min(c, srcChannels - 1))];
            }
        }
        return y;
    }
}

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
