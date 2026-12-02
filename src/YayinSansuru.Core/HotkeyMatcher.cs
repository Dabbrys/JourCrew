namespace YayinSansuru.Core;

/// <summary>
/// Basılı tuş kümesinden kısayol basma/bırakma olaylarını üretir (tuş yoklaması için; tuşu
/// oyundan çalmaz). Değiştiriciler tam eşleşmelidir: "Ctrl+M" atanmışken yalnız M tetiklemez,
/// "M" atanmışken Ctrl+M tetiklemez. Basılı kalan kısayol bir kez "basıldı", tuş bırakılınca bir
/// kez "bırakıldı" üretir.
/// </summary>
public sealed class HotkeyMatcher
{
    private readonly List<(string Action, uint Mods, uint Vk)> _bindings = new();
    private readonly HashSet<string> _active = new();

    /// <param name="bindings">(eylem, kısayol metni); boş veya geçersiz olanlar atlanır.</param>
    public HotkeyMatcher(IEnumerable<(string Action, string Key)> bindings)
    {
        foreach (var (action, key) in bindings)
            if (!string.IsNullOrWhiteSpace(key) && HotkeyParser.TryParse(key, out var m, out var vk))
                _bindings.Add((action, m, vk));
    }

    public IReadOnlyList<string> Actions => _bindings.Select(b => b.Action).ToList();

    /// <summary>Yoklanacak sanal tuşlar (atanmış tuşlar + değiştiriciler).</summary>
    public IReadOnlyCollection<uint> KeysToPoll =>
        _bindings.Select(b => b.Vk).Concat(new[] { HotkeyParser.VkShift, HotkeyParser.VkControl, HotkeyParser.VkAlt })
                 .Distinct().ToList();

    public static uint ModsOf(ISet<uint> down) =>
        (down.Contains(HotkeyParser.VkControl) ? HotkeyParser.ModControl : 0) |
        (down.Contains(HotkeyParser.VkAlt) ? HotkeyParser.ModAlt : 0) |
        (down.Contains(HotkeyParser.VkShift) ? HotkeyParser.ModShift : 0);

    public List<(string Action, bool Pressed)> Update(ISet<uint> down)
    {
        var events = new List<(string, bool)>();
        uint mods = ModsOf(down);
        foreach (var (action, bm, vk) in _bindings)
        {
            bool keyDown = down.Contains(vk);
            if (_active.Contains(action))
            {
                if (!keyDown)
                {
                    _active.Remove(action);
                    events.Add((action, false));
                }
            }
            else if (keyDown && mods == bm)
            {
                _active.Add(action);
                events.Add((action, true));
            }
        }
        return events;
    }

    /// <summary>Birden çok eyleme atanmış kısayollar (kanonik metinle).</summary>
    public static List<string> Duplicates(IEnumerable<string> keys) =>
        keys.Where(k => !string.IsNullOrWhiteSpace(k) && HotkeyParser.TryParse(k, out _, out _))
            .Select(k => { var (m, v) = HotkeyParser.Parse(k); return HotkeyParser.Format(m, v); })
            .GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
}
