namespace JourCensored.Tests.Whisper;

public class WhisperPacingTests
{
    [Fact]
    public void FastModelKeepsShortStep() => Assert.Equal(0.6, WhisperPacing.GpuStepSeconds(0.3), 3);

    [Fact]
    public void LargeModelStepLeavesGpuIdleShare() =>
        // Kullanıcının kaydı: large-v3-turbo 598 ms. 0,4 sn adımda kart hiç boşta kalmıyordu.
        Assert.Equal(1.2, WhisperPacing.GpuStepSeconds(0.6), 3);

    [Fact]
    public void SlowAmdGpuStillLeavesHalfToGame()
    {
        // AMD kaydı: ~1000 ms. Eski 1,2 sn üst sınırla kart %83 Whisper'daydı; oyun fps'i düşüyordu.
        double step = WhisperPacing.GpuStepSeconds(1.0);
        Assert.Equal(2.0, step, 3);
        Assert.Equal(0.5, WhisperPacing.Duty(1.0, step), 3);
    }

    [Theory]
    [InlineData(0.05, 0.4)]
    [InlineData(3.0, 2.0)]
    public void StepIsClamped(double proc, double step) => Assert.Equal(step, WhisperPacing.GpuStepSeconds(proc), 3);

    [Fact]
    public void MaxStepKeepsEveryMomentInTwoWindows() =>
        Assert.True(4.0 / WhisperPacing.MaxGpuStepSeconds >= 2);
}
