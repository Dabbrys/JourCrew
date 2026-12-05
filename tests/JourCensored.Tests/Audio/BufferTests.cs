namespace JourCensored.Tests.Audio;

public class BufferTests
{
    const int Rate = 1000; // testte küçük örnekleme hızı yeterli

    const int Block = 10;

    /// <summary>Sinyali bloklar halinde it, aynı hızda çek (tam senkron cihazlar).</summary>
    static float[] Run(DelayFifo fifo, float[] signal, int nOut, Censor? censor = null)
    {
        var outp = new List<float>();
        int pos = 0;
        var block = new float[Block];
        for (int i = 0; i < nOut; i++)
        {
            if (pos < signal.Length)
            {
                fifo.Push(signal.AsSpan(pos, Math.Min(Block, signal.Length - pos)));
                pos += Block;
            }
            int real = fifo.Pop(block, out long start);
            censor?.Apply(block, start, real);
            outp.AddRange(block);
        }
        return outp.ToArray();
    }

    static float[] Const(int n, float v) => Enumerable.Repeat(v, n).ToArray();

    [Fact]
    public void ConstantDelay()
    {
        const int target = 200;
        var fifo = new DelayFifo(1, target, 50);
        var sig = Enumerable.Range(1, 1000).Select(i => (float)i).ToArray();
        var outp = Run(fifo, sig, 120);
        int first = Array.FindIndex(outp, x => x != 0);
        // Tampon hedefe dolunca başlar (aynı adımda push+pop yapıldığı için bir blok erken)
        Assert.Equal(target - Block, first);
        Assert.Equal(sig[..500], outp[first..(first + 500)]);
    }

    [Fact]
    public void DropsExcessWhenInputFaster()
    {
        var fifo = new DelayFifo(1, 100, 30);
        for (int i = 0; i < 50; i++) fifo.Push(Const(Block, 1));
        fifo.Pop(new float[Block], out _);
        Assert.True(fifo.Size <= 100);
        Assert.True(fifo.Dropped > 0);
    }

    [Fact]
    public void RefillsAfterSilenceGap()
    {
        var fifo = new DelayFifo(1, 100, 30);
        for (int i = 0; i < 12; i++) fifo.Push(Const(Block, 1));
        int realTotal = 0;
        for (int i = 0; i < 20; i++) realTotal += fifo.Pop(new float[Block], out _);
        Assert.Equal(120, realTotal);
        Assert.Equal(1, fifo.Underruns);
        // Ses geri gelince tampon hedefe dolana kadar sessiz kalmalı
        fifo.Push(Const(50, 1));
        Assert.Equal(0, fifo.Pop(new float[Block], out _));
    }

    [Fact]
    public void SetTarget_Lower_DropsExcessOnNextPop()
    {
        var fifo = new DelayFifo(1, 1000, 120);
        fifo.Push(Const(1000, 1));
        fifo.SetTarget(400); // fark toleranstan büyük ya da küçük olsun, hemen uygulanmalı
        fifo.Pop(new float[10], out _);
        Assert.Equal(390, fifo.Size);
        Assert.Equal(400, fifo.CurrentDelayFrames);
    }

    [Fact]
    public void SetTarget_LowerWithinTolerance_StillApplies()
    {
        var fifo = new DelayFifo(1, 1000, 120);
        fifo.Push(Const(1000, 1));
        fifo.SetTarget(950);
        fifo.Pop(new float[10], out _);
        Assert.Equal(940, fifo.Size);
    }

    [Fact]
    public void SetTarget_Higher_PlaysSilenceUntilFilled()
    {
        var fifo = new DelayFifo(1, 100, 30);
        fifo.Push(Const(100, 1));
        Assert.Equal(10, fifo.Pop(new float[10], out _));
        fifo.SetTarget(300);
        fifo.Push(Const(100, 1)); // 190 < 300: sessiz bekle
        Assert.Equal(0, fifo.Pop(new float[10], out _));
        fifo.Push(Const(110, 1)); // 300: devam
        Assert.Equal(10, fifo.Pop(new float[10], out _));
    }

    [Fact]
    public void StereoKeepsChannelsInterleaved()
    {
        var fifo = new DelayFifo(2, 2, 10);
        fifo.Push(new float[] { 1, -1, 2, -2, 3, -3 });
        var dest = new float[4];
        Assert.Equal(2, fifo.Pop(dest, out long start));
        Assert.Equal(0, start);
        Assert.Equal(new float[] { 1, -1, 2, -2 }, dest);
        Assert.Equal(2, fifo.HeadIndex);
    }

    [Fact]
    public void CensorReplacesExactIntervalAfterDelay()
    {
        const int target = 300;
        var fifo = new DelayFifo(1, target, 50);
        var censor = new Censor(Rate, padMs: 0, beepHz: 100, gain: 0.5f, fadeMs: 1);
        var sig = Const(2000, 0.1f);
        // 0.5-0.6 sn arası "kelime"; algılama gecikmeli gelse de çıkışa yetişir
        censor.AddSeconds(0.5, 0.6);
        var outp = Run(fifo, sig, 200, censor);
        int d = target - Block; // gerçek gecikme (bkz. ConstantDelay)
        Assert.True(outp[(d + 501)..(d + 599)].Max(x => Math.Abs(x - 0.1f)) > 0.2f); // bip var
        Assert.All(outp[(d + 400)..(d + 500)], x => Assert.Equal(0.1f, x, 1e-6f)); // öncesi temiz
        Assert.All(outp[(d + 600)..(d + 700)], x => Assert.Equal(0.1f, x, 1e-6f)); // sonrası temiz
    }

    [Fact]
    public void CensorPrunesOldIntervals()
    {
        var c = new Censor(Rate, padMs: 0);
        c.AddSeconds(0.0, 0.1);
        Assert.Equal(0, c.Apply(new float[Block], 500, Block));
        Assert.Equal(0, c.PendingCount);
    }

    [Fact]
    public void Censor_TakeStyleKeepsPendingIntervals()
    {
        // Yayın sürerken bip → sessizlik: bekleyen aralık yeni sesle sansürlenir.
        var c = new Censor(Rate, padMs: 0, fadeMs: 1);
        c.AddSamples(10, 30);
        c.TakeStyle(new Censor(Rate, padMs: 0, mode: CensorMode.Silence));
        Assert.Equal(CensorMode.Silence, c.Mode);
        var block = Const(40, 0.3f);
        c.Apply(block, 0, 40);
        Assert.All(block[11..29], x => Assert.Equal(0f, x));
    }

    [Fact]
    public void Censor_SilenceModeZeroesInterval()
    {
        var c = new Censor(Rate, padMs: 0, fadeMs: 1, mode: CensorMode.Silence);
        c.AddSamples(10, 30);
        var block = Const(40, 0.3f);
        c.Apply(block, 0, 40);
        Assert.All(block[11..29], x => Assert.Equal(0f, x));
        Assert.All(block[..10], x => Assert.Equal(0.3f, x));
        Assert.All(block[30..], x => Assert.Equal(0.3f, x));
    }

    [Fact]
    public void Censor_SoundModeLoopsSample()
    {
        var c = new Censor(Rate, padMs: 0, gain: 0.5f, fadeMs: 1, mode: CensorMode.Sound,
                           sound: new[] { 0.5f, -0.5f });
        c.AddSamples(0, 40);
        var block = new float[40];
        c.Apply(block, 0, 40);
        Assert.All(block[1..39], x => Assert.Equal(0.25f, Math.Abs(x), 1e-6f));
        Assert.Equal(-block[2], block[3]);
    }

    [Fact]
    public void Censor_SoundModeWithoutDataThrows()
    {
        Assert.Throws<ArgumentException>(() => new Censor(Rate, mode: CensorMode.Sound));
        Assert.Throws<ArgumentException>(() => new Censor(Rate, mode: CensorMode.Sound, sound: Array.Empty<float>()));
    }

    // --- Ses/görüntü senkronu ---------------------------------------------------
    [Fact]
    public void DelayFifo_CurrentDelayStaysWithinTargetAndTolerance()
    {
        var fifo = new DelayFifo(1, 100, 30);
        Assert.Equal(100, fifo.CurrentDelayFrames);          // boşken hedef
        fifo.Push(new float[120]);
        Assert.Equal(120, fifo.CurrentDelayFrames);
        fifo.Push(new float[500]);
        Assert.Equal(130, fifo.CurrentDelayFrames);          // tolerans üstü sıkıştırılır
    }

    [Fact]
    public void Censor_OpenIntervalCoversUntilClosed()
    {
        var c = new Censor(1000, padMs: 0, fadeMs: 1, mode: CensorMode.Silence);
        c.Open(100);                                     // basılı tutunca bip: bırakılana kadar açık
        var b1 = Enumerable.Repeat(1f, 200).ToArray();
        c.Apply(b1, 100, 200);                           // 100..300 hepsi sansürlü (gecikmeden uzun tutulsa da)
        Assert.All(b1[1..], x => Assert.Equal(0f, x));
        c.Close(100, 350);
        var b2 = Enumerable.Repeat(1f, 200).ToArray();
        c.Apply(b2, 300, 200);                           // 300..350 sansürlü, 350.. temiz
        Assert.All(b2[..49], x => Assert.Equal(0f, x));
        Assert.All(b2[51..], x => Assert.Equal(1f, x));
    }
}
