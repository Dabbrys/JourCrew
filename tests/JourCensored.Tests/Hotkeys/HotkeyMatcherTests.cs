namespace JourCensored.Tests.Hotkeys;

public class HotkeyMatcherTests
{
    const uint Ctrl = 0x11, Shift = 0x10, Alt = 0x12, M = 0x4D, F9 = 0x78, Mouse4 = 0x05;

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

    const uint Win = 0x5B, OemComma = 0xBC;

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
}
