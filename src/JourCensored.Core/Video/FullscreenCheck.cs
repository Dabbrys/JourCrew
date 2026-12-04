namespace JourCensored.Core.Video;

/// <summary>Pencere bulunduğu monitörü tamamen kaplıyor mu (tam ekran veya kenarlıksız tam ekran oyun).</summary>
public static class FullscreenCheck
{
    public static bool Covers((int Left, int Top, int Right, int Bottom) window, (int Left, int Top, int Right, int Bottom) monitor) =>
        window.Left <= monitor.Left && window.Top <= monitor.Top &&
        window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}
