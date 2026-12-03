namespace JourCensored.Core.Video;

/// <summary>Zaman birimi dönüşümleri.</summary>
public static class TimeConv
{
    /// <summary>
    /// 100 ns tick'i (TimeSpan) Stopwatch tick'ine çevirir. <c>ticks * freq</c> çarpımı
    /// ~25 saat açık kalma süresinden sonra long'u taşırdığı için 128 bit ile hesaplanır.
    /// </summary>
    public static long ToStopwatchTicks(long ticks100ns, long frequency) =>
        frequency == TimeSpan.TicksPerSecond
            ? ticks100ns
            : (long)((Int128)ticks100ns * frequency / TimeSpan.TicksPerSecond);
}
