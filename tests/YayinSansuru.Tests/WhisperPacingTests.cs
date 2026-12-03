using YayinSansuru.Core.Whisper;

namespace YayinSansuru.Tests;

public class WhisperPacingTests
{
    [Fact]
    public void FastModelKeepsShortStep() => Assert.Equal(0.5, WhisperPacing.GpuStepSeconds(0.3), 3);

    [Fact]
    public void LargeModelStepLeavesGpuIdleShare() =>
        // Kullanıcının kaydı: large-v3-turbo 598 ms. 0,4 sn adımda kart hiç boşta kalmıyordu.
        Assert.Equal(1.0, WhisperPacing.GpuStepSeconds(0.6), 3);

    [Theory]
    [InlineData(0.05, 0.4)]
    [InlineData(3.0, 1.2)]
    public void StepIsClamped(double proc, double step) => Assert.Equal(step, WhisperPacing.GpuStepSeconds(proc), 3);
}
