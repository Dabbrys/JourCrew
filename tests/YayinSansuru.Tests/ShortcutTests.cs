using YayinSansuru.Core;

namespace YayinSansuru.Tests;

public class ShortcutTests
{
    const uint Ctrl = 0x11, Shift = 0x10, Alt = 0x12, M = 0x4D, F9 = 0x78, Mouse4 = 0x05;

    [Fact]
    public void Parser_AcceptsMouseButtonsAndMoreKeys()
    {
        Assert.Equal((0u, 0x05u), HotkeyParser.Parse("Mouse4"));
        Assert.Equal((0u, 0x06u), HotkeyParser.Parse("mouse5"));
        Assert.Equal((0u, 0x04u), HotkeyParser.Parse("MouseMiddle"));
        Assert.Equal((HotkeyParser.ModShift, 0x26u), HotkeyParser.Parse("Shift+Up"));
        Assert.Equal((0u, 0x6Bu), HotkeyParser.Parse("NumAdd"));
        Assert.Equal((0u, 0x2Eu), HotkeyParser.Parse("Delete"));
    }

    [Theory]
    [InlineData("F9")] [InlineData("Ctrl+Shift+M")] [InlineData("Alt+Mouse4")] [InlineData("Num5")]
    [InlineData("Ctrl+Alt+Shift+F12")] [InlineData("Mouse5")] [InlineData("Pause")] [InlineData("7")]
    public void Format_RoundTrips(string text)
    {
        var (mods, vk) = HotkeyParser.Parse(text);
        Assert.Equal(text, HotkeyParser.Format(mods, vk));
    }

    [Fact]
    public void Format_CanonicalisesCaseAndOrder()
    {
        var (mods, vk) = HotkeyParser.Parse("shift+ctrl+m");
        Assert.Equal("Ctrl+Shift+M", HotkeyParser.Format(mods, vk));
    }

    static HotkeyMatcher Matcher(params (string Action, string Key)[] b) => new(b.Select(x => (x.Action, x.Key)));

    [Fact]
    public void HotkeyMatcher_ModifiersMustMatchExactly()
    {
        var m = Matcher(("ctrlm", "Ctrl+M"), ("m", "M"));
        Assert.Equal(new[] { ("m", true) }, m.Update(new HashSet<uint> { M }));
        Assert.Equal(new[] { ("m", false) }, m.Update(new HashSet<uint>()));
        Assert.Equal(new[] { ("ctrlm", true) }, m.Update(new HashSet<uint> { Ctrl, M }));  // özel olan önce
        m.Update(new HashSet<uint>());
        var only = Matcher(("ctrlm", "Ctrl+M"));
        Assert.Empty(only.Update(new HashSet<uint> { M }));                                 // değiştiricili kısayol katı
    }

    [Fact]
    public void HotkeyMatcher_PlainKeyWorksWhileGameModifierHeld()
    {
        // Oyuncu Shift'le koşarken / Ctrl'le eğilirken panik tuşu ve basılı-tut tuşları çalışmalı.
        var m = Matcher(("hold_beep", "Mouse4"), ("mute", "F9"));
        Assert.Equal(new[] { ("hold_beep", true) }, m.Update(new HashSet<uint> { Shift, Mouse4 }));
        Assert.Equal(new[] { ("mute", true) }, m.Update(new HashSet<uint> { Shift, Ctrl, Mouse4, F9 }));
    }

    [Fact]
    public void HotkeyMatcher_SuppressIgnoresKeysAlreadyDown()
    {
        // Kısayol atanırken basılan tuş, eski işlevini tetiklememeli; bırakılıp yeniden basılınca çalışır.
        var m = Matcher(("start_stop", "F9"));
        m.Suppress(new HashSet<uint> { F9 });
        Assert.Empty(m.Update(new HashSet<uint> { F9 }));
        Assert.Empty(m.Update(new HashSet<uint>()));
        Assert.Equal(new[] { ("start_stop", true) }, m.Update(new HashSet<uint> { F9 }));
    }

    [Fact]
    public void HotkeyMatcher_HoldEmitsPressOnceThenRelease()
    {
        var m = Matcher(("hold", "Mouse4"));
        Assert.Equal(new[] { ("hold", true) }, m.Update(new HashSet<uint> { Mouse4 }));
        for (int i = 0; i < 50; i++) Assert.Empty(m.Update(new HashSet<uint> { Mouse4 }));
        Assert.Equal(new[] { ("hold", false) }, m.Update(new HashSet<uint>()));
        Assert.Empty(m.Update(new HashSet<uint>()));
    }

    [Fact]
    public void HotkeyMatcher_ReleasingModifierFirstStillReleasesOnKeyUp()
    {
        var m = Matcher(("a", "Ctrl+F9"));
        Assert.Equal(new[] { ("a", true) }, m.Update(new HashSet<uint> { Ctrl, F9 }));
        Assert.Empty(m.Update(new HashSet<uint> { F9 }));                 // Ctrl bırakıldı, F9 hâlâ basılı
        Assert.Equal(new[] { ("a", false) }, m.Update(new HashSet<uint>()));
    }

    [Fact]
    public void HotkeyMatcher_SkipsEmptyAndInvalidBindings()
    {
        var m = Matcher(("a", ""), ("b", "Süper+X"), ("c", "Alt+M"));
        Assert.Equal(new[] { "c" }, m.Actions);
        Assert.Equal(new[] { ("c", true) }, m.Update(new HashSet<uint> { Alt, M }));
    }

    [Fact]
    public void HotkeyMatcher_DuplicatesReported()
    {
        Assert.Equal(new[] { "F9" }, HotkeyMatcher.Duplicates(new[] { "F9", "f9", "Ctrl+F9", "", "" }));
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

    [Fact]
    public void Config_HotkeyDefaults()
    {
        var c = new AppConfig();
        Assert.Equal("F9", c.PanicHotkey);
        Assert.Equal("", c.HotkeyHoldMute);
        Assert.Equal("", c.HotkeyHoldBeep);
        Assert.Equal("", c.HotkeyStartStop);
        Assert.Equal("", c.HotkeyTestBeep);
        Assert.Equal("", c.HotkeyToggleWindow);
        Assert.False(c.VideoWindowHidden);
    }

    [Fact]
    public void WindowPlacement_HiddenKeepsOnePixelOnRightmostMonitor()
    {
        // İki monitör: -1920..0 ve 0..1920. En sağdaki monitörün sağ kenarı 1920, üstü 0.
        var mons = new[] { (Left: -1920, Top: 0, Right: 0, Bottom: 1080), (Left: 0, Top: 0, Right: 1920, Bottom: 1080) };
        var (x, y) = WindowPlacement.Peek(mons);
        Assert.Equal(1919, x); // 1 piksel monitörde kalır: Windows pencereyi o monitörün yenilemesiyle çizer
        Assert.Equal(0, y);
    }

    [Fact]
    public void WindowPlacement_PeekPicksMonitorTouchingVirtualRightEdge()
    {
        // Sağdaki monitör daha aşağıda başlıyor.
        var mons = new[] { (Left: 0, Top: 0, Right: 2560, Bottom: 1440), (Left: 2560, Top: 300, Right: 4480, Bottom: 1380) };
        Assert.Equal((4479, 300), WindowPlacement.Peek(mons));
    }

    [Fact]
    public void WindowPlacement_OffScreenIsOutsideVirtualScreen()
    {
        // Sol monitör negatif koordinatlı: sanal ekran -1920..1920
        var (x, y) = WindowPlacement.OffScreen(vsLeft: -1920, vsTop: 0, vsRight: 1920, vsBottom: 1080, width: 1664, height: 936);
        Assert.True(x >= 1920 || x + 1664 <= -1920);
        Assert.InRange(y, -100000, 100000);
    }
}

public class ShortcutMinorTests
{
    const uint Win = 0x5B, F9 = 0x78, Oem1 = 0xBA, OemComma = 0xBC;

    [Theory]
    [InlineData("Oem1", 0xBAu)] [InlineData("Oem7", 0xDEu)] [InlineData("OemComma", 0xBCu)]
    [InlineData("OemPeriod", 0xBEu)] [InlineData("OemMinus", 0xBDu)] [InlineData("Oem102", 0xE2u)]
    public void Parser_AcceptsOemKeys(string name, uint vk)
    {
        // Türkçe klavyede Ş, Ğ, Ü, Ö, Ç, İ, virgül, nokta bu tuşlardır (dizilime göre değişir).
        Assert.Equal((0u, vk), HotkeyParser.Parse(name));
        Assert.Equal(name, HotkeyParser.Format(0, vk));
    }

    [Fact]
    public void Matcher_WinKeyHeldBlocksShortcuts()
    {
        // Win+F9 gibi sistem kısayolları F9'u tetiklememeli.
        var m = new HotkeyMatcher(new[] { ("mute", "F9") });
        Assert.Empty(m.Update(new HashSet<uint> { Win, F9 }));
        Assert.Empty(m.Update(new HashSet<uint>()));
        Assert.Equal(new[] { ("mute", true) }, m.Update(new HashSet<uint> { F9 }));
    }

    [Fact]
    public void Matcher_PollsWinAndOemKeys()
    {
        var m = new HotkeyMatcher(new[] { ("a", "OemComma") });
        Assert.Contains(Win, m.KeysToPoll);
        Assert.Contains(OemComma, m.KeysToPoll);
        Assert.Equal(new[] { ("a", true) }, m.Update(new HashSet<uint> { OemComma }));
    }

    [Theory]
    [InlineData("M", true)] [InlineData("7", true)] [InlineData("Oem1", true)] [InlineData("Space", true)]
    [InlineData("F9", false)] [InlineData("Ctrl+M", false)] [InlineData("Mouse4", false)] [InlineData("NumAdd", false)]
    public void TypingKeyWarning(string key, bool typing) => Assert.Equal(typing, HotkeyParser.IsTypingKey(key));
}
