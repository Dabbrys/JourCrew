using JourCensored.Audio;

namespace JourCensored.Tests.Audio;

public class FeedSlotTests
{
    private sealed class Rec { public int Got; }

    [Fact]
    public void SwappedSpotterStartsAtFedTime()
    {
        var slot = new FeedSlot<Rec>(16000);
        var a = new Rec();
        slot.Swap(a, o => Assert.Equal(0, o));
        slot.Feed(new float[16000], (r, x) => r.Got += x.Length);
        slot.Feed(new float[8000], (r, x) => r.Got += x.Length);
        double offset = -1;
        var b = new Rec();
        var old = slot.Swap(b, o => offset = o);
        Assert.Same(a, old);
        Assert.Equal(1.5, offset, 6); // yedek tanıyıcının 0. sn'si yayının 1.5. sn'si
        slot.Feed(new float[100], (r, x) => r.Got += x.Length);
        Assert.Equal(24000, a.Got);
        Assert.Equal(100, b.Got);
    }

    [Fact]
    public void EmptySlotStillCountsTime()
    {
        var slot = new FeedSlot<Rec>(16000);
        slot.Feed(new float[32000], (r, x) => r.Got += x.Length);
        double offset = -1;
        slot.Swap(new Rec(), o => offset = o);
        Assert.Equal(2.0, offset, 6);
        Assert.Equal(2.0, slot.FedSeconds, 6);
    }

    [Fact]
    public void ClearOnlyRemovesExpected()
    {
        var slot = new FeedSlot<Rec>(16000);
        var a = new Rec();
        var b = new Rec();
        slot.Swap(a);
        slot.Swap(b);
        Assert.False(slot.Clear(a)); // eski tanıyıcının geç gelen hatası yenisini sökmez
        Assert.Same(b, slot.Current);
        Assert.True(slot.Clear(b));
        Assert.Null(slot.Current);
    }
}
