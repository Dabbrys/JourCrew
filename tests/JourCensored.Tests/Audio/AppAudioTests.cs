namespace JourCensored.Tests.Audio;

public class AppAudioPlanTests
{
    private static readonly Dictionary<int, (int Parent, string Name)> Procs = new()
    {
        [1] = (0, "explorer.exe"),
        [10] = (1, "Game.exe"),
        [20] = (1, "Spotify.exe"),
        [21] = (20, "Spotify.exe"),        // Spotify'ın ses alt işlemi
        [30] = (1, "chrome.exe"),
        [31] = (30, "chrome.exe"),         // tarayıcının ses hizmeti
        [40] = (1, "Discord.exe"),
        [99] = (1, "JourCensored.exe"),
    };

    [Fact]
    public void Select_SkipsExcludedAppsTheirChildrenAndSelf()
    {
        var pick = AppAudioPlan.Select(new[] { 10, 21, 40, 99, 0 }, Procs, new[] { "spotify" }, selfPid: 99);
        Assert.Equal(new[] { 10, 40 }, pick.OrderBy(p => p));
    }

    [Fact]
    public void Select_DropsDescendantWhenAncestorIncluded()
    {
        // İkisi de seçilirse alt işlemin sesi iki kez (ata ağacıyla) yakalanırdı.
        var pick = AppAudioPlan.Select(new[] { 31, 30 }, Procs, Array.Empty<string>(), selfPid: 99);
        Assert.Equal(new[] { 30 }, pick);
    }

    [Fact]
    public void Select_SkipsAncestorOfExcludedApp()
    {
        // Explorer'ın da oturumu var; ağacıyla alınsa Spotify (alt işlemi) yayına giderdi.
        var skipped = new List<int>();
        var pick = AppAudioPlan.Select(new[] { 1, 10, 21 }, Procs, new[] { "spotify" }, selfPid: 99, skipped);
        Assert.Equal(new[] { 10 }, pick); // oyun, atası alınmadığı için kendi başına alınır
        Assert.Equal(new[] { 1 }, skipped);
    }

    [Fact]
    public void Select_SkipsAncestorOfSelf()
    {
        // Programın kendi çıkışı (CABLE) ata ağacıyla yakalanıp yankı yapmasın.
        var pick = AppAudioPlan.Select(new[] { 1, 40 }, Procs, Array.Empty<string>(), selfPid: 99);
        Assert.Equal(new[] { 40 }, pick);
    }

    [Fact]
    public void Select_UnknownProcessStillIncluded()
    {
        var pick = AppAudioPlan.Select(new[] { 555 }, Procs, new[] { "spotify" }, selfPid: 99);
        Assert.Equal(new[] { 555 }, pick);
    }

    [Theory]
    [InlineData("Spotify", new[] { "spotify" })]
    [InlineData(" Spotify.exe , chrome ;", new[] { "spotify", "chrome" })]
    [InlineData("", new string[0])]
    public void ParseNames_TrimsExtensionAndCase(string text, string[] expected)
    {
        Assert.Equal(expected, AppAudioPlan.ParseNames(text));
    }
}

public class StreamMixerTests
{
    [Fact]
    public void Mix_SumsStreamsAndPadsMissingWithSilence()
    {
        var m = new StreamMixer(maxBufferedFrames: 100);
        m.Push(1, new float[] { 0.1f, 0.1f, 0.2f, 0.2f });
        m.Push(2, new float[] { 0.3f, 0.3f });
        var outp = m.Mix(2);
        Assert.Equal(new[] { 0.4f, 0.4f, 0.2f, 0.2f }, outp.Select(v => MathF.Round(v, 3)));
    }

    [Fact]
    public void Mix_KeepsLeftoverForNextCall()
    {
        var m = new StreamMixer(100);
        m.Push(1, new float[] { 1, 1, 2, 2, 3, 3 });
        m.Mix(2);
        Assert.Equal(new float[] { 3, 3 }, m.Mix(1));
    }

    [Fact]
    public void Push_DropsOldestWhenStreamRunsAhead()
    {
        var m = new StreamMixer(maxBufferedFrames: 2);
        m.Push(1, new float[] { 1, 1, 2, 2, 3, 3 }); // 3 kare, sınır 2: en eski atılır (gecikme birikmesin)
        Assert.Equal(new float[] { 2, 2, 3, 3 }, m.Mix(2));
    }

    [Fact]
    public void Remove_ForgetsStream()
    {
        var m = new StreamMixer(100);
        m.Push(1, new float[] { 1, 1 });
        m.Remove(1);
        Assert.Equal(new float[] { 0, 0 }, m.Mix(1));
    }

    [Fact]
    public void MixSplit_SeparatesChatStreams()
    {
        var m = new StreamMixer(100);
        m.Push(1, new float[] { 0.1f, 0.1f });   // oyun
        m.Push(2, new float[] { 0.5f, 0.5f });   // Discord
        var others = m.Mix(1, new HashSet<int> { 2 }, out var chat);
        Assert.Equal(new[] { 0.1f, 0.1f }, others);
        Assert.Equal(new[] { 0.5f, 0.5f }, chat);
    }
}

public class ChatAppTests
{
    [Theory]
    [InlineData("Discord.exe", true)]
    [InlineData("DiscordPTB.exe", true)]
    [InlineData("discordcanary", true)]
    [InlineData("Game.exe", false)]
    public void IsChat_MatchesDiscordVariants(string name, bool expected)
    {
        Assert.Equal(expected, AppAudioPlan.IsChat(name));
    }
}
