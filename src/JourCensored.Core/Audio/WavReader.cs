using System.Buffers.Binary;
using System.Text;

namespace JourCensored.Core.Audio;

/// <summary>WAV dosyasını mono float olarak okur (sansür sesi için).</summary>
public static class WavReader
{
    /// <summary>
    /// 8/16/24/32 bit PCM ve 32 bit float desteklenir. Kanallar ortalanır,
    /// <paramref name="rate"/> hızına doğrusal ara değerlemeyle getirilir.
    /// </summary>
    /// <exception cref="InvalidDataException">Dosya WAV değilse, boşsa veya biçim desteklenmiyorsa.</exception>
    public static float[] Load(string path, int rate)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" ||
            Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            throw new InvalidDataException("Dosya bir WAV dosyası değil");

        int format = 0, channels = 0, srcRate = 0, bits = 0;
        ReadOnlySpan<byte> data = default;
        bool haveData = false;
        int pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, pos, 4);
            // Akış olarak yazılan WAV'larda boyut 0xFFFFFFFF olur: "dosyanın geri kalanı".
            uint rawLen = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos + 4));
            int body = pos + 8;
            int len = (int)Math.Min(rawLen, (uint)(bytes.Length - body));
            if (id == "fmt " && len >= 16)
            {
                var f = bytes.AsSpan(body);
                format = BinaryPrimitives.ReadUInt16LittleEndian(f);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(f[2..]);
                srcRate = BinaryPrimitives.ReadInt32LittleEndian(f[4..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(f[14..]);
                if (format == 0xFFFE && len >= 26)
                    format = BinaryPrimitives.ReadUInt16LittleEndian(f[24..]); // alt biçim GUID'inin ilk 2 baytı
            }
            else if (id == "data")
            {
                data = bytes.AsSpan(body, len);
                haveData = true;
            }
            pos = body + len + (len & 1);
        }

        if (!haveData || channels < 1 || srcRate < 1)
            throw new InvalidDataException("WAV dosyası eksik veya bozuk");
        int width = bits / 8;
        bool pcm = format == 1 && width is >= 1 and <= 4 && bits % 8 == 0;
        bool flt = format == 3 && bits == 32;
        if (!pcm && !flt)
            throw new InvalidDataException($"Desteklenmeyen WAV biçimi (biçim {format}, {bits} bit)");
        int frames = data.Length / (width * channels);
        if (frames == 0) throw new InvalidDataException("WAV dosyası boş");

        var mono = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++)
            {
                var s = data.Slice((i * channels + c) * width, width);
                sum += flt ? BinaryPrimitives.ReadSingleLittleEndian(s) : width switch
                {
                    1 => (s[0] - 128) / 128.0,
                    2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768.0,
                    3 => ((s[0] | (s[1] << 8) | (s[2] << 16)) << 8 >> 8) / 8388608.0,
                    _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648.0,
                };
            }
            mono[i] = (float)(sum / channels);
        }
        var result = srcRate == rate ? mono : Resample(mono, srcRate, rate);
        if (result.Length == 0) throw new InvalidDataException("WAV dosyası çok kısa");
        return result;
    }

    private static float[] Resample(float[] x, int src, int dst)
    {
        int n = (int)((long)x.Length * dst / src);
        var y = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i * src / dst;
            int a = (int)t;
            if (a >= x.Length - 1) { y[i] = x[^1]; continue; }
            double f = t - a;
            y[i] = (float)(x[a] * (1 - f) + x[a + 1] * f);
        }
        return y;
    }
}
