namespace JourCensored.Tests.Audio;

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

    // --- Kanal dönüşümü ---------------------------------------------------------
    [Fact]
    public void Remix_SurroundKeepsCenterInBothSides()
    {
        // 5.1: FL FR FC LFE BL BR — yalnızca orta kanalda ses var
        var y = PcmConvert.Remix(new[] { 0f, 0f, 1f, 0f, 0f, 0f }, 6, 2);
        Assert.True(y[0] > 0.5f && y[1] > 0.5f);
        Assert.Equal(y[0], y[1]);
    }

    [Fact]
    public void Remix_SurroundRearGoesToItsSide()
    {
        var y = PcmConvert.Remix(new[] { 0f, 0f, 0f, 0f, 1f, 0f }, 6, 2); // yalnızca BL
        Assert.True(y[0] > 0.5f);
        Assert.Equal(0f, y[1]);
    }

    [Fact]
    public void MicMono_IgnoresDeadChannel()
    {
        var x = new float[200];
        for (int i = 0; i < 100; i++) x[2 * i] = (i % 2 == 0) ? 0.5f : -0.5f; // sağ kanal ölü
        var y = PcmConvert.MicToMono(x, 2);
        Assert.All(y, v => Assert.Equal(0.5f, Math.Abs(v)));
    }

    [Fact]
    public void MicMono_AveragesWhenBothChannelsLive()
    {
        Assert.Equal(new[] { 0.5f }, PcmConvert.MicToMono(new[] { 0.4f, 0.6f }, 2));
    }
}
