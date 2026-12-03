using JourCensored.Core;

namespace JourCensored.Tests;

public class PcmConvertTests
{
    [Fact]
    public void ToFloat_DecodesFloatAnd16Bit()
    {
        var f = new byte[8];
        BitConverter.TryWriteBytes(f.AsSpan(0), 0.5f);
        BitConverter.TryWriteBytes(f.AsSpan(4), -0.25f);
        Assert.Equal(new[] { 0.5f, -0.25f }, PcmConvert.ToFloat(f, 32, isFloat: true));
        var s = new byte[4];
        BitConverter.TryWriteBytes(s.AsSpan(0), (short)16384);
        BitConverter.TryWriteBytes(s.AsSpan(2), (short)-32768);
        Assert.Equal(new[] { 0.5f, -1f }, PcmConvert.ToFloat(s, 16, isFloat: false));
    }

    [Fact]
    public void ToFloat_Decodes24And32BitPcm()
    {
        Assert.Equal(new[] { -0.5f }, PcmConvert.ToFloat(new byte[] { 0, 0, 0xC0 }, 24, false));
        var b = new byte[4];
        BitConverter.TryWriteBytes(b, int.MinValue / 2);
        Assert.Equal(new[] { -0.5f }, PcmConvert.ToFloat(b, 32, false));
    }

    [Fact]
    public void Remix_AveragesToMonoAndExpandsToStereo()
    {
        Assert.Equal(new[] { 0.5f, 0f }, PcmConvert.Remix(new[] { 1f, 0f, 0.5f, -0.5f }, 2, 1));
        Assert.Equal(new[] { 0.3f, 0.3f }, PcmConvert.Remix(new[] { 0.3f }, 1, 2));
        // 5.1 -> stereo: yalnızca ön sol/sağda ses varsa aynen geçer (orta/arka için bkz. MinorFixTests)
        Assert.Equal(new[] { 1f, 2f }, PcmConvert.Remix(new[] { 1f, 2f, 0f, 0f, 0f, 0f }, 6, 2));
    }

    [Fact]
    public void Resampler_SameRateIsIdentity()
    {
        var r = new LinearResampler(48000, 48000, 1);
        Assert.Equal(new[] { 1f, 2f, 3f }, r.Process(new[] { 1f, 2f, 3f }));
    }

    [Fact]
    public void Resampler_44100To48000KeepsDurationAcrossBlocks()
    {
        var r = new LinearResampler(44100, 48000, 2);
        int frames = 0;
        for (int i = 0; i < 100; i++) frames += r.Process(new float[441 * 2]).Length / 2; // 100 x 10 ms
        Assert.InRange(frames, 47990, 48010);
    }

    [Fact]
    public void Resampler_InterpolatesRamp()
    {
        var r = new LinearResampler(1000, 2000, 1);
        var y = r.Process(new[] { 0f, 1f, 2f, 3f });
        Assert.Equal(new[] { 0f, 0.5f, 1f, 1.5f, 2f, 2.5f }, y[..6]);
    }
}
