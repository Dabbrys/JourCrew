namespace JourCensored.Core.Whisper;

/// <summary>
/// Whisper'ın pencere başına işlem süresini yayın boyunca izler. Tek ölçüm yerine son pencerelerin
/// ortancası: oyun yüklenince bir anlık takılma (kullanıcıda 0,6 sn yerine 4,9 sn) öneriyi ve
/// ekran kartı adımını bütün yayın boyunca bozmasın; kalıcı değişiklik ise yeniden bildirilsin.
/// </summary>
public sealed class SpeedTracker
{
    private const int Keep = 15;
    private readonly int _warmup, _minSamples;
    private readonly Queue<double> _recent = new();
    private int _seen;
    private double? _reported;

    /// <param name="warmup">Yok sayılan ilk ölçümler (Whisper: Vulkan derlemesi; bulut: ilk bağlantı).</param>
    /// <param name="minSamples">İlk bildirim için gereken ölçüm sayısı.</param>
    public SpeedTracker(int warmup = 2, int minSamples = 5)
    {
        _warmup = warmup;
        _minSamples = minSamples;
    }

    /// <summary>
    /// Bir pencerenin süresini (sn) ekler. İlk kez yeterli ölçüm olunca veya ortanca belirgin
    /// değişince (en az %25 ve 0,15 sn) yeni ortancayı döndürür; aksi halde null.
    /// </summary>
    public double? Add(double seconds)
    {
        if (++_seen <= _warmup) return null;
        _recent.Enqueue(seconds);
        if (_recent.Count > Keep) _recent.Dequeue();
        if (_recent.Count < _minSamples) return null;
        double median = Median();
        if (_reported is double r && Math.Abs(median - r) < Math.Max(0.15, r * 0.25)) return null;
        _reported = median;
        return median;
    }

    private double Median()
    {
        var a = _recent.Order().ToArray();
        int n = a.Length;
        return n % 2 == 1 ? a[n / 2] : (a[n / 2 - 1] + a[n / 2]) / 2;
    }
}
