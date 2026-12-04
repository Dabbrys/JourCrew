namespace JourCensored.Core.Whisper;

/// <summary>Bulut tanıma için ses parçasını 16 bit mono WAV dosyasına çevirir.</summary>
public static class WavEncoder
{
    public static byte[] Pcm16(ReadOnlySpan<float> x, int rate)
    {
        var b = new byte[44 + x.Length * 2];
        var s = new MemoryStream(b);
        using var w = new BinaryWriter(s);
        w.Write("RIFF"u8);
        w.Write(36 + x.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);       // PCM
        w.Write((short)1);       // mono
        w.Write(rate);
        w.Write(rate * 2);       // bayt/sn
        w.Write((short)2);       // blok
        w.Write((short)16);      // bit
        w.Write("data"u8);
        w.Write(x.Length * 2);
        foreach (var v in x) w.Write((short)Math.Round(Math.Clamp(v, -1f, 1f) * short.MaxValue));
        return b;
    }
}
