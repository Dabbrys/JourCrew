using YayinSansuru.Core;

namespace YayinSansuru.Tests;

public class DspTests
{
    static float[] Sine(double hz, int rate, double seconds) =>
        Enumerable.Range(0, (int)(rate * seconds)).Select(i => (float)Math.Sin(2 * Math.PI * hz * i / rate)).ToArray();

    static double Rms(ReadOnlySpan<float> x)
    {
        double s = 0;
        foreach (var v in x) s += v * v;
        return Math.Sqrt(s / x.Length);
    }

    [Fact]
    public void Decimator_PassesSpeechBand()
    {
        var y = new Decimator(3).Process(Sine(1000, 48000, 1));
        Assert.Equal(16000, y.Length);
        Assert.InRange(Rms(y.AsSpan(200)), 0.687, 0.727);
    }

    [Fact]
    public void Decimator_RejectsAboveNyquist()
    {
        var y = new Decimator(3).Process(Sine(10000, 48000, 1));
        Assert.True(Rms(y.AsSpan(200)) < 0.01);
    }

    [Fact]
    public void Decimator_BlockSizeIndependent()
    {
        var x = Sine(1234, 48000, 0.5);
        var whole = new Decimator(3).Process(x);
        var d = new Decimator(3);
        var parts = new List<float>();
        for (int i = 0; i < x.Length; i += 37) parts.AddRange(d.Process(x.AsSpan(i, Math.Min(37, x.Length - i))));
        Assert.Equal(whole.Length, parts.Count);
        for (int i = 0; i < whole.Length; i++) Assert.Equal(whole[i], parts[i], 1e-5f);
    }

    static string WriteWav(int rate, int channels, int bits, byte[] data, int format = 1)
    {
        var path = Path.GetTempFileName();
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)format); w.Write((short)channels);
        w.Write(rate); w.Write(rate * channels * bits / 8); w.Write((short)(channels * bits / 8)); w.Write((short)bits);
        w.Write("data"u8); w.Write(data.Length); w.Write(data);
        return path;
    }

    [Fact]
    public void Wav_Reads16BitStereoAndResamples()
    {
        var data = new byte[4000 * 2 * 2]; // 0.5 sn, 8 kHz, stereo
        short v = 16384; // 0.5
        for (int i = 0; i < data.Length; i += 2) BitConverter.TryWriteBytes(data.AsSpan(i), v);
        var y = WavReader.Load(WriteWav(8000, 2, 16, data), 16000);
        Assert.Equal(8000, y.Length);
        Assert.All(y, s => Assert.InRange(s, 0.49f, 0.51f));
    }

    [Fact]
    public void Wav_Reads24Bit()
    {
        var data = new byte[3 * 100];
        for (int i = 0; i < 100; i++) { data[3 * i] = 0; data[3 * i + 1] = 0; data[3 * i + 2] = 0xC0; } // -0.5
        var y = WavReader.Load(WriteWav(1000, 1, 24, data), 1000);
        Assert.Equal(100, y.Length);
        Assert.All(y, s => Assert.Equal(-0.5f, s, 1e-6f));
    }

    [Fact]
    public void Wav_Reads32BitFloat()
    {
        var data = new byte[4 * 10];
        for (int i = 0; i < 10; i++) BitConverter.TryWriteBytes(data.AsSpan(4 * i), 0.25f);
        var y = WavReader.Load(WriteWav(1000, 1, 32, data, format: 3), 1000);
        Assert.All(y, s => Assert.Equal(0.25f, s));
    }

    [Fact]
    public void Wav_RejectsUnsupported()
    {
        Assert.Throws<InvalidDataException>(() => WavReader.Load(WriteWav(8000, 1, 16, Array.Empty<byte>()), 16000));
        var notWav = Path.GetTempFileName();
        File.WriteAllText(notWav, "bu bir wav değil, sadece metin");
        Assert.Throws<InvalidDataException>(() => WavReader.Load(notWav, 16000));
        Assert.Throws<InvalidDataException>(() => WavReader.Load(WriteWav(8000, 1, 4, new byte[16], format: 2), 16000));
    }
}
