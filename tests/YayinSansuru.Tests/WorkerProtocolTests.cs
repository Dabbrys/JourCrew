using YayinSansuru.Core;

namespace YayinSansuru.Tests;

public class WorkerProtocolTests
{
    [Fact]
    public void HitRoundTripsWithTurkishWordAndInvariantNumbers()
    {
        var line = WorkerProtocol.Hit("götverenler", 12.345, 12.9);
        Assert.True(WorkerProtocol.TryParse(line, out var m));
        Assert.Equal(WorkerProtocol.Kind.Hit, m.Kind);
        Assert.Equal("götverenler", m.Text);
        Assert.Equal(12.345, m.A, 6);
        Assert.Equal(12.9, m.B, 6);
        Assert.DoesNotContain(",", line.Replace("götverenler", "")); // ondalık ayırıcı her dilde nokta
    }

    [Fact]
    public void LogKeepsTextButFlattensLineBreaksAndTabs()
    {
        var line = WorkerProtocol.Log("Satır 1\nSatır\t2\r\n");
        Assert.DoesNotContain('\n', line);
        Assert.True(WorkerProtocol.TryParse(line, out var m));
        Assert.Equal(WorkerProtocol.Kind.Log, m.Kind);
        Assert.Equal("Satır 1 Satır 2", m.Text);
    }

    [Fact]
    public void ReadyCarriesGpuWindowPadsAndDescription()
    {
        var line = WorkerProtocol.Ready(onGpu: true, windowSec: 4, padBefore: 0.25, padAfter: 0.05, "Whisper base (ekran kartı, Vulkan)");
        Assert.True(WorkerProtocol.TryParse(line, out var m));
        Assert.Equal(WorkerProtocol.Kind.Ready, m.Kind);
        Assert.True(m.Flag);
        Assert.Equal(4, m.A);
        Assert.Equal(0.25, m.B);
        Assert.Equal(0.05, m.C);
        Assert.Equal("Whisper base (ekran kartı, Vulkan)", m.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("whisper_init_from_file: loading model")]   // yerel kodun stdout'a yazdığı satır
    [InlineData("JC|H|abc|1|x")]                             // bozuk sayı
    [InlineData("JC|Z|1")]                                   // bilinmeyen tür
    [InlineData("JC|H|1")]                                   // eksik alan
    public void GarbageIsRejected(string line) => Assert.False(WorkerProtocol.TryParse(line, out _));

    [Fact]
    public void BacklogExtendedAndFailedParse()
    {
        Assert.True(WorkerProtocol.TryParse(WorkerProtocol.Backlog(0.42), out var b));
        Assert.Equal((WorkerProtocol.Kind.Backlog, 0.42), (b.Kind, b.A));
        Assert.True(WorkerProtocol.TryParse(WorkerProtocol.Extended(1.5, 2.25), out var e));
        Assert.Equal((WorkerProtocol.Kind.Extended, 1.5, 2.25), (e.Kind, e.A, e.B));
        Assert.True(WorkerProtocol.TryParse(WorkerProtocol.Failed("bellek | yetmedi"), out var f));
        Assert.Equal((WorkerProtocol.Kind.Failed, "bellek | yetmedi"), (f.Kind, f.Text));
    }

    [Fact]
    public void AudioFramesRoundTripAndQuitEndsStream()
    {
        var ms = new MemoryStream();
        WorkerProtocol.WriteAudio(ms, new float[] { 0.5f, -1f, 0.25f });
        WorkerProtocol.WriteAudio(ms, Array.Empty<float>());
        WorkerProtocol.WriteAudio(ms, new float[] { 1f });
        WorkerProtocol.WriteQuit(ms);
        WorkerProtocol.WriteAudio(ms, new float[] { 9f }); // çıkıştan sonrası okunmaz
        ms.Position = 0;
        Assert.Equal(new[] { 0.5f, -1f, 0.25f }, WorkerProtocol.ReadAudio(ms));
        Assert.Equal(Array.Empty<float>(), WorkerProtocol.ReadAudio(ms));
        Assert.Equal(new[] { 1f }, WorkerProtocol.ReadAudio(ms));
        Assert.Null(WorkerProtocol.ReadAudio(ms));
    }

    [Fact]
    public void AudioReadSurvivesShortReadsAndEndsOnTruncation()
    {
        var ms = new MemoryStream();
        WorkerProtocol.WriteAudio(ms, new float[] { 0.1f, 0.2f, 0.3f, 0.4f });
        var bytes = ms.ToArray();
        Assert.Equal(new[] { 0.1f, 0.2f, 0.3f, 0.4f }, WorkerProtocol.ReadAudio(new TrickleStream(bytes)));
        Assert.Null(WorkerProtocol.ReadAudio(new MemoryStream(bytes[..^3]))); // ana işlem öldü: yarım çerçeve
        Assert.Null(WorkerProtocol.ReadAudio(new MemoryStream()));            // EOF
    }

    [Fact]
    public void AbsurdFrameLengthIsTreatedAsEnd()
    {
        var ms = new MemoryStream(BitConverter.GetBytes(int.MaxValue));
        Assert.Null(WorkerProtocol.ReadAudio(ms));
    }

    /// <summary>Her okumada en fazla 1 bayt veren akış (boru hattı parça parça okuyabilir).</summary>
    private sealed class TrickleStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(1, count));
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(1, buffer.Length)]);
    }
}

public class WorkerRestartPolicyTests
{
    private static readonly TimeSpan Min = TimeSpan.FromMinutes(1);

    [Fact]
    public void FirstGpuCrashRetriesOnGpu()
    {
        var p = new WorkerRestartPolicy();
        Assert.Equal(new WorkerRestartPolicy.Decision(true, true), p.OnCrash(wasGpu: true, now: TimeSpan.Zero));
    }

    [Fact]
    public void SecondGpuCrashWithinWindowFallsBackToCpuAndStaysThere()
    {
        var p = new WorkerRestartPolicy();
        p.OnCrash(true, TimeSpan.Zero);
        Assert.Equal(new WorkerRestartPolicy.Decision(true, false), p.OnCrash(true, 3 * Min));
        Assert.Equal(new WorkerRestartPolicy.Decision(true, false), p.OnCrash(false, 4 * Min));
    }

    [Fact]
    public void GpuCrashesFarApartKeepGpu()
    {
        var p = new WorkerRestartPolicy();
        p.OnCrash(true, TimeSpan.Zero);
        Assert.Equal(new WorkerRestartPolicy.Decision(true, true), p.OnCrash(true, 30 * Min));
    }

    [Fact]
    public void GivesUpAfterFiveCrashesInWindow()
    {
        var p = new WorkerRestartPolicy();
        for (int i = 0; i < 4; i++) Assert.True(p.OnCrash(false, i * Min).Restart);
        Assert.False(p.OnCrash(false, 5 * Min).Restart);
    }

    [Fact]
    public void OldCrashesExpire()
    {
        var p = new WorkerRestartPolicy();
        for (int i = 0; i < 4; i++) p.OnCrash(false, i * Min);
        Assert.True(p.OnCrash(false, 40 * Min).Restart);
    }
}

public class GpuPacingTests
{
    [Theory]
    [InlineData(0.4, 0.10, 0.4)]   // hızlı kart: adım değişmez
    [InlineData(0.4, 0.30, 0.4)]   // %75 doluluk sınırında
    [InlineData(0.4, 0.545, 0.727)] // large-v3-turbo, orta kart: ekran kartına nefes payı
    [InlineData(0.4, 2.0, 1.0)]    // çok yavaş: en fazla 1 sn (4 sn pencerede kelime yine 4 kez görülür)
    public void StepLeavesGpuIdleTime(double baseStep, double proc, double expected) =>
        Assert.Equal(expected, YayinSansuru.Core.Whisper.GpuPacing.StepSeconds(baseStep, proc), 3);
}

public class HallucinationTests
{
    private static string[] Keep(params string[] w) =>
        YayinSansuru.Core.Whisper.Hallucination.KeepMask(w).Select((k, i) => k ? w[i] : null).OfType<string>().ToArray();

    [Fact]
    public void SubtitleCreditInitialsAreDropped() =>
        Assert.Equal(new[] { "Çeviri", "ve" }, Keep("Çeviri", "ve", "Altyazı", "M", "K"));

    [Fact]
    public void JoinedAndDottedInitialsAreDropped()
    {
        Assert.Empty(Keep("Altyazı", "MK"));
        Assert.Empty(Keep("altyazı:", "M.K."));
    }

    [Fact]
    public void RealSpeechIsKept() =>
        Assert.Equal(new[] { "Sen", "MK" }, Keep("Sen", "MK"));

    [Fact]
    public void LongWordAfterAltyaziIsKept() =>
        Assert.Equal(new[] { "Altyazı", "sikeyim" }, Keep("Altyazı", "sikeyim"));
}
