namespace JourCensored.Tests.Video;

public class VideoHelperTests
{
    [Fact]
    public void Smoother_StartsAtFirstValueAndConverges()
    {
        var s = new Smoother(0.1);
        Assert.Equal(1500, s.Next(1500));
        double v = 0;
        for (int i = 0; i < 200; i++) v = s.Next(1600);
        Assert.InRange(v, 1599, 1600);
        var t = new Smoother(0.1);
        t.Next(1500);
        Assert.InRange(t.Next(1600), 1509, 1511);            // tek sıçrama yumuşatılır
    }

    [Fact]
    public void Smoother_SnapsOnBigJump()
    {
        var s = new Smoother(0.1, snap: 220);
        s.Next(3000);
        Assert.InRange(s.Next(3120), 3011, 3013); // saat kayması düzeltmesi (≤ tolerans): yumuşat
        Assert.Equal(5000, s.Next(5000));          // kullanıcı gecikmeyi değiştirdi: ses gibi hemen geç
        Assert.Equal(2000, s.Next(2000));
    }

    // --- Monitör seçimi -----------------------------------------------------------
    [Fact]
    public void MonitorTarget_ResolvesByNameThenLegacyIndex()
    {
        var names = new[] { @"\\.\DISPLAY2", @"\\.\DISPLAY1" };
        Assert.Equal(1, MonitorTarget.Resolve(names, @"\\.\DISPLAY1"));
        Assert.Equal(0, MonitorTarget.Resolve(names, "0"));   // eski biçim: sıra numarası
        Assert.Equal(-1, MonitorTarget.Resolve(names, @"\\.\DISPLAY9"));
        Assert.Equal(-1, MonitorTarget.Resolve(names, "5"));
    }

    // --- Görüntü penceresi boyutu ---------------------------------------------------
    [Fact]
    public void WindowFit_ShrinksToScreenKeepingAspect()
    {
        // 1920x1040 çalışma alanının %90'ı = 1728x936; 16:9 korunarak 1664x936
        Assert.Equal((1664, 936), WindowFit.Fit(1920, 1080, 1920, 1040, 0.9));
        Assert.Equal((1280, 720), WindowFit.Fit(1280, 720, 2560, 1400, 0.9)); // sığıyorsa aynen
    }

    // C1: 100 ns tick -> Stopwatch tick dönüşümü uzun açık kalma süresinde taşmamalı.
    [Theory]
    [InlineData(10_000_000L)]
    [InlineData(3_000_000L)]
    [InlineData(2_441_406L)]
    public void TimeConv_NoOverflowAfter60DaysUptime(long freq)
    {
        long ticks = TimeSpan.FromDays(60).Ticks;
        long ts = TimeConv.ToStopwatchTicks(ticks, freq);
        Assert.True(ts > 0);
        Assert.Equal(60.0 * 86400, ts / (double)freq, 3);
    }

    // I5: Kayıtlı başlıkla birebir eşleşen pencere, başlığı onu içeren başka pencereye tercih edilmeli.
    [Fact]
    public void WindowMatch_PrefersExactTitle()
    {
        var titles = new[] { "VALORANT tracker – Google Chrome", "VALORANT" };
        Assert.Equal(1, WindowMatch.Find(titles, "VALORANT"));
        Assert.Equal(0, WindowMatch.Find(titles, "tracker"));
        Assert.Equal(-1, WindowMatch.Find(titles, "yok"));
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
    public void Fullscreen_CoversWholeMonitorOnly()
    {
        var right = (1920, 0, 3840, 1080); // ikinci monitör
        Assert.True(FullscreenCheck.Covers((1920, 0, 3840, 1080), right));   // kenarlıksız tam ekran
        Assert.True(FullscreenCheck.Covers((1912, -8, 3848, 1088), right));  // kenarları taşan
        Assert.False(FullscreenCheck.Covers((1912, -8, 3848, 1040), right)); // görev çubuğu görünür (büyütülmüş pencere)
        Assert.False(FullscreenCheck.Covers((0, 0, 1920, 1080), right));     // öbür monitörde
    }
}
