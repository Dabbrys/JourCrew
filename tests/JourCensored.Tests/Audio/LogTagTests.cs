namespace JourCensored.Tests.Audio;

public class LogTagTests
{
    [Theory]
    [InlineData("UYARI: EVREN isteği başarısız", "UYARI: [Hoparlör] EVREN isteği başarısız")]
    [InlineData("HATA: x", "HATA: [Hoparlör] x")]
    [InlineData("Duyulan (1.0-3.5 sn): a b", "Duyulan [Hoparlör] (1.0-3.5 sn): a b")]
    [InlineData("  tanı: devices = 1", "  [Hoparlör] tanı: devices = 1")]
    [InlineData("Whisper pencere başına 600 ms", "[Hoparlör] Whisper pencere başına 600 ms")]
    public void Insert_KeepsPrefixesTheUiReads(string msg, string expected)
    {
        Assert.Equal(expected, LogTag.Insert(msg, "[Hoparlör]"));
    }
}
