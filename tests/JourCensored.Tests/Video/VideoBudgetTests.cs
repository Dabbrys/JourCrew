namespace JourCensored.Tests.Video;

public class VideoBudgetTests
{
    [Fact]
    public void Vram_FitsWhenUnderSeventyPercent()
    {
        long need = FrameSchedule.VramBytes(1920, 1080, 30, 2000);      // ~620 MB
        Assert.Null(VideoBudget.CheckVram(need, dedicatedBytes: 8L << 30));
    }

    [Fact]
    public void Vram_WarnsWithSuggestionWhenTooBig()
    {
        long need = FrameSchedule.VramBytes(1920, 1080, 60, 15000);     // ~7,6 GB
        var msg = VideoBudget.CheckVram(need, dedicatedBytes: 8L << 30);
        Assert.NotNull(msg);
        Assert.Contains("FPS", msg);
    }

    [Fact]
    public void Vram_UnknownMemoryIsNotChecked()
    {
        Assert.Null(VideoBudget.CheckVram(long.MaxValue / 2, dedicatedBytes: 0));
    }
}
