namespace JourCensored.Tests.Config;

public class LiveSettingsTests
{
    [Fact]
    public void LiveChangesNeedNoRestart()
    {
        var a = new AppConfig();
        var b = a.Clone();
        b.DelayMs += 500;
        b.MicVolume = 0.5;
        b.GameVolume = 0.3;
        b.BeepHz = 2000;
        b.CensorMode = "silence";
        b.VideoOffsetMs = 40;
        b.ShowCursor = !a.ShowCursor;
        b.ExcludeApps = "Chrome";
        b.CaptureTarget = "window:Oyun";
        b.HotkeyTestBeep = "F7";
        Assert.Empty(LiveSettings.RestartReasons(a, b));
        Assert.True(LiveSettings.CensorStyleChanged(a, b));
    }

    [Fact]
    public void PipelineChangesNeedRestart()
    {
        var a = new AppConfig { AsrEngine = "whisper" };
        var b = a.Clone();
        b.MicDevice = "Başka mikrofon";
        b.Fps = a.Fps == 60 ? 30 : 60;
        b.WhisperGpu = !a.WhisperGpu;
        Assert.Equal(new[] { "mikrofon", "ekran kartı", "fps" }, LiveSettings.RestartReasons(a, b));
    }

    [Fact]
    public void UnusedEngineOptionsIgnored()
    {
        // EVREN çalışırken Whisper modelini değiştirmek yayını kesmesin (yedek bir sonraki geçişte kullanır).
        var a = new AppConfig { AsrEngine = "evren" };
        var b = a.Clone();
        b.WhisperModel = a.WhisperModel == "small" ? "base" : "small";
        b.GrammarMode = !a.GrammarMode;
        Assert.Empty(LiveSettings.RestartReasons(a, b));
        Assert.False(LiveSettings.CensorStyleChanged(a, b));
    }
}
