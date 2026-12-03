namespace JourCensored.Tests.Hotkeys;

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
