namespace JourCensored.Tests.Video;

public class FrameScheduleTests
{
    const long Tps = 1000; // 1 tick = 1 ms

    static FrameSchedule Filled(int fps, int untilMs, int stepMs)
    {
        var s = new FrameSchedule(FrameSchedule.Capacity(fps, 1500), fps, Tps);
        for (long t = 0; t <= untilMs; t += stepMs)
        {
            var slot = s.BeginWrite(t);
            if (slot is int k) s.EndWrite(k, t);
        }
        return s;
    }

    [Fact]
    public void Schedule_ShowsFrameFromDelayAgo()
    {
        var s = Filled(30, 2000, 33);
        var slot = s.SlotToShow(2000, 1500);
        Assert.NotNull(slot);
        Assert.Equal(495, s.SlotTime(slot.Value));
    }

    [Fact]
    public void Schedule_NullBeforeBufferFills()
    {
        var s = Filled(30, 1000, 33);
        Assert.Null(s.SlotToShow(1000, 1500));
    }

    [Fact]
    public void Schedule_DropsFramesFasterThanFps()
    {
        var s = new FrameSchedule(FrameSchedule.Capacity(30, 1500), 30, 1_000_000);
        int accepted = 0;
        for (int i = 0; i < 144; i++) // 144 Hz, 1 saniye
        {
            long t = (long)(i * 1_000_000.0 / 144);
            if (s.BeginWrite(t) is int k) { s.EndWrite(k, t); accepted++; }
        }
        Assert.InRange(accepted, 29, 31);
    }

    // 60 fps oyun, 240 Hz ekran: Windows kareleri vsync adımında (4,17 ms) erken/geç verir.
    // Hedef de 60 fps iken hiçbir kare "erken" sayılıp atılmamalı (yayında kare atlaması).
    [Fact]
    public void Schedule_KeepsAllFramesOfJitteryEqualRateSource()
    {
        const double vsync = 1_000_000.0 / 240;
        var s = new FrameSchedule(FrameSchedule.Capacity(60, 1500), 60, 1_000_000);
        var rnd = new Random(7);
        int accepted = 0;
        for (int i = 0; i < 600; i++) // 10 sn
        {
            int jitter = rnd.Next(-1, 3); // bir vsync erken … iki vsync geç
            long t = (long)((i * 4 + jitter + 1) * vsync);
            if (s.BeginWrite(t) is int k) { s.EndWrite(k, t); accepted++; }
        }
        Assert.Equal(600, accepted);
    }

    [Fact]
    public void Schedule_NeverShowsSlotBeingWritten()
    {
        var rnd = new Random(1234);
        var s = new FrameSchedule(FrameSchedule.Capacity(60, 1500), 60, Tps);
        long now = 0;
        int? shown = null;
        for (int i = 0; i < 10_000; i++)
        {
            now += rnd.Next(1, 30);
            if (rnd.Next(2) == 0)
            {
                shown = s.SlotToShow(now, rnd.Next(300, 1800));
            }
            else if (s.BeginWrite(now) is int k)
            {
                Assert.NotEqual(shown, k);
                s.EndWrite(k, now);
            }
        }
    }

    [Fact]
    public void Schedule_ResetForgetsFrames()
    {
        var s = Filled(30, 2000, 33);
        s.Reset();
        Assert.Null(s.SlotToShow(5000, 1500));
    }

    [Fact]
    public void Schedule_DelayIncrease_FreezesInsteadOfRewinding()
    {
        var s = Filled(30, 2000, 33);
        int shown = s.SlotToShow(2000, 1000)!.Value;
        // Gecikme yayın sürerken 1000 → 1500: geriye sarmasın, yetişene kadar aynı kare kalsın.
        Assert.Equal(s.SlotTime(shown), s.SlotTime(s.SlotToShow(2001, 1500)!.Value));
    }

    [Fact]
    public void Schedule_Grow_KeepsFramesAndAddsEmptySlots()
    {
        var s = new FrameSchedule(2, 1, Tps);
        s.EndWrite(s.BeginWrite(0)!.Value, 0);
        s.EndWrite(s.BeginWrite(1000)!.Value, 1000);
        s.Grow(4);
        Assert.Equal(4, s.SlotCount);
        Assert.Equal(2, s.BeginWrite(2000)); // boş yeni yuva; eski kareler ezilmez
        Assert.Equal(0, s.SlotTime(s.SlotToShow(500, 0)!.Value));
    }

    [Fact]
    public void Capacity_And_Vram()
    {
        Assert.Equal(58, FrameSchedule.Capacity(30, 1500));
        Assert.Equal(1920L * 1080 * 4 * 58, FrameSchedule.VramBytes(1920, 1080, 30, 1500));
    }
}
