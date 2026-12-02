namespace YayinSansuru.Core;

/// <summary>"Ctrl+Shift+M" veya "F9" gibi metni Windows RegisterHotKey değerlerine çevirir.</summary>
public static class HotkeyParser
{
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4;

    private static readonly Dictionary<string, uint> Mods = new()
    {
        ["CTRL"] = ModControl, ["CONTROL"] = ModControl, ["SHIFT"] = ModShift, ["ALT"] = ModAlt,
    };

    private static readonly Dictionary<string, uint> Named = BuildNamed();

    private static Dictionary<string, uint> BuildNamed()
    {
        var d = new Dictionary<string, uint>
        {
            ["PAUSE"] = 0x13, ["SCROLLLOCK"] = 0x91, ["INSERT"] = 0x2D, ["HOME"] = 0x24, ["END"] = 0x23,
            ["PAGEUP"] = 0x21, ["PAGEDOWN"] = 0x22, ["SPACE"] = 0x20,
        };
        for (uint i = 0; i < 10; i++) d[$"NUM{i}"] = 0x60 + i;
        for (uint i = 1; i <= 24; i++) d[$"F{i}"] = 0x6F + i;
        return d;
    }

    /// <exception cref="FormatException">Boş, bilinmeyen tuş veya değiştirici.</exception>
    public static (uint Mods, uint Vk) Parse(string text)
    {
        var parts = (text ?? "").Replace('-', '+').Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.ToUpperInvariant()).ToArray();
        if (parts.Length == 0) throw new FormatException("Kısayol boş");
        uint mods = 0;
        foreach (var p in parts[..^1])
        {
            if (!Mods.TryGetValue(p, out var m)) throw new FormatException($"Bilinmeyen değiştirici tuş: {p}");
            mods |= m;
        }
        var key = parts[^1];
        if (Named.TryGetValue(key, out var vk)) return (mods, vk);
        if (key.Length == 1 && char.IsAscii(key[0]) && char.IsLetterOrDigit(key[0])) return (mods, key[0]);
        throw new FormatException($"Bilinmeyen tuş: {key}");
    }
}
