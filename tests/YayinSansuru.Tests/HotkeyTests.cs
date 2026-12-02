using YayinSansuru.Core;

namespace YayinSansuru.Tests;

public class HotkeyTests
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
}
