namespace JourCensored.Core.Hotkeys;

/// <summary>
/// "Ctrl+Shift+M", "F9", "Mouse4" gibi metni (değiştirici bayrakları, sanal tuş kodu) çiftine
/// çevirir ve geri yazar. Fare yan tuşları ve orta tuş da kısayol olabilir.
/// </summary>
public static class HotkeyParser
{
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4;

    private static readonly Dictionary<string, uint> Mods = new()
    {
        ["CTRL"] = ModControl, ["CONTROL"] = ModControl, ["SHIFT"] = ModShift, ["ALT"] = ModAlt,
    };

    // Görünen ad -> sanal tuş kodu. Ayrıştırma büyük/küçük harf duyarsızdır; Format bu adları yazar.
    private static readonly (string Name, uint Vk)[] NamedKeys = BuildNamed();
    private static readonly Dictionary<string, uint> ByName =
        NamedKeys.GroupBy(k => k.Name.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First().Vk);
    private static readonly Dictionary<uint, string> ByVk =
        NamedKeys.GroupBy(k => k.Vk).ToDictionary(g => g.Key, g => g.First().Name);

    private static (string, uint)[] BuildNamed()
    {
        var list = new List<(string, uint)>
        {
            ("MouseMiddle", 0x04), ("Mouse3", 0x04), ("Mouse4", 0x05), ("Mouse5", 0x06),
            ("Backspace", 0x08), ("Tab", 0x09), ("Enter", 0x0D), ("Pause", 0x13), ("CapsLock", 0x14),
            ("Esc", 0x1B), ("Space", 0x20), ("PageUp", 0x21), ("PageDown", 0x22), ("End", 0x23),
            ("Home", 0x24), ("Left", 0x25), ("Up", 0x26), ("Right", 0x27), ("Down", 0x28),
            ("PrintScreen", 0x2C), ("Insert", 0x2D), ("Delete", 0x2E),
            ("NumMul", 0x6A), ("NumAdd", 0x6B), ("NumSub", 0x6D), ("NumDec", 0x6E), ("NumDiv", 0x6F),
            ("NumLock", 0x90), ("ScrollLock", 0x91),
            // Klavye dizilimine göre değişen tuşlar (Türkçe Q'da Ş, Ğ, Ü, Ö, Ç, İ, virgül, nokta...)
            ("Oem1", 0xBA), ("OemPlus", 0xBB), ("OemComma", 0xBC), ("OemMinus", 0xBD), ("OemPeriod", 0xBE),
            ("Oem2", 0xBF), ("Oem3", 0xC0), ("Oem4", 0xDB), ("Oem5", 0xDC), ("Oem6", 0xDD), ("Oem7", 0xDE),
            ("Oem8", 0xDF), ("Oem102", 0xE2),
        };
        for (uint i = 0; i < 10; i++) list.Add(($"Num{i}", 0x60 + i));
        for (uint i = 1; i <= 24; i++) list.Add(($"F{i}", 0x6F + i));
        return list.ToArray();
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
        if (ByName.TryGetValue(key, out var vk)) return (mods, vk);
        if (key.Length == 1 && char.IsAscii(key[0]) && char.IsLetterOrDigit(key[0])) return (mods, key[0]);
        throw new FormatException($"Bilinmeyen tuş: {key}");
    }

    public static bool TryParse(string text, out uint mods, out uint vk)
    {
        try { (mods, vk) = Parse(text); return true; }
        catch (FormatException) { mods = vk = 0; return false; }
    }

    /// <summary>Kanonik metin: "Ctrl+Alt+Shift+Tuş".</summary>
    public static string Format(uint mods, uint vk)
    {
        var parts = new List<string>();
        if ((mods & ModControl) != 0) parts.Add("Ctrl");
        if ((mods & ModAlt) != 0) parts.Add("Alt");
        if ((mods & ModShift) != 0) parts.Add("Shift");
        parts.Add(KeyName(vk));
        return string.Join("+", parts);
    }

    /// <summary>Tuş adı; adı bilinmeyen tuş için null (atanamaz).</summary>
    public static string? TryKeyName(uint vk) =>
        ByVk.TryGetValue(vk, out var n) ? n
        : (vk is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A) ? ((char)vk).ToString() : null;

    private static string KeyName(uint vk) => TryKeyName(vk) ?? throw new FormatException($"Adı bilinmeyen tuş: 0x{vk:X2}");

    /// <summary>
    /// Değiştiricisiz harf/rakam/noktalama/boşluk: yazı yazarken (sohbet, arama) de tetiklenir;
    /// arayüz atarken uyarır.
    /// </summary>
    public static bool IsTypingKey(string text)
    {
        if (!TryParse(text, out var mods, out var vk) || mods != 0) return false;
        return vk is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or 0x20 or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2;
    }

    /// <summary>Windows tuşları: basılıyken kısayollar tetiklenmez (Win+F9 gibi sistem kısayolları).</summary>
    public const uint VkLWin = 0x5B, VkRWin = 0x5C;

    /// <summary>Değiştirici tuşların sanal kodları (sol/sağ ayrımı olmadan).</summary>
    public const uint VkShift = 0x10, VkControl = 0x11, VkAlt = 0x12;
}
