namespace JourCensored.Core.Video;

/// <summary>Yayın Görüntüsü penceresini görünür masaüstünün dışına taşımak için konum.</summary>
public static class WindowPlacement
{
    /// <summary>
    /// Gizli konum: en sağdaki monitörün sağ kenarında yalnızca 1 piksel görünür kalır, gerisi ekran dışında.
    /// Pencere hiçbir monitörde değilken Windows onu monitör yenilemesiyle çizmiyor (görüntü ~10 fps'e
    /// düşüyordu); 1 piksel kalınca o monitörün hızında çizilir.
    /// </summary>
    public static (int X, int Y) Peek(IReadOnlyList<(int Left, int Top, int Right, int Bottom)> monitors)
    {
        var edge = monitors.OrderByDescending(m => m.Right).ThenBy(m => m.Top).First();
        return (edge.Right - 1, edge.Top);
    }
}
