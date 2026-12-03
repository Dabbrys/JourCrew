namespace JourCensored.Tests.Hotkeys;

public class HotkeyParserTests
{
    [Fact]
    public void Hotkey_ParsesF9AndCombos()
    {
        Assert.Equal((0u, 0x78u), HotkeyParser.Parse("F9"));
        Assert.Equal((6u, 0x4Du), HotkeyParser.Parse("ctrl+shift+m"));
        Assert.Equal((1u, 0x31u), HotkeyParser.Parse("Alt - 1"));
        Assert.Equal((0u, 0x13u), HotkeyParser.Parse("Pause"));
        Assert.Equal((2u, 0x65u), HotkeyParser.Parse("Ctrl+Num5"));
    }

    [Fact]
    public void Hotkey_RejectsUnknown()
    {
        Assert.Throws<FormatException>(() => HotkeyParser.Parse(""));
        Assert.Throws<FormatException>(() => HotkeyParser.Parse("Süper+F1"));
        Assert.Throws<FormatException>(() => HotkeyParser.Parse("Ctrl+ş"));
        Assert.Throws<FormatException>(() => HotkeyParser.Parse("F25"));
    }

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

    [Theory]
    [InlineData("Oem1", 0xBAu)] [InlineData("Oem7", 0xDEu)] [InlineData("OemComma", 0xBCu)]
    [InlineData("OemPeriod", 0xBEu)] [InlineData("OemMinus", 0xBDu)] [InlineData("Oem102", 0xE2u)]
    public void Parser_AcceptsOemKeys(string name, uint vk)
    {
        // Türkçe klavyede Ş, Ğ, Ü, Ö, Ç, İ, virgül, nokta bu tuşlardır (dizilime göre değişir).
        Assert.Equal((0u, vk), HotkeyParser.Parse(name));
        Assert.Equal(name, HotkeyParser.Format(0, vk));
    }

    [Theory]
    [InlineData("M", true)] [InlineData("7", true)] [InlineData("Oem1", true)] [InlineData("Space", true)]
    [InlineData("F9", false)] [InlineData("Ctrl+M", false)] [InlineData("Mouse4", false)] [InlineData("NumAdd", false)]
    public void TypingKeyWarning(string key, bool typing) => Assert.Equal(typing, HotkeyParser.IsTypingKey(key));
}
