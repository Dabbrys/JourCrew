namespace JourCensored.Core.Whisper;

/// <summary>
/// Whisper'ın pencere başına işlem süresini yayın boyunca izler. Tek ölçüm yerine son pencerelerin
/// ortancası: oyun yüklenince bir anlık takılma (kullanıcıda 0,6 sn yerine 4,9 sn) öneriyi ve
/// ekran kartı adımını bütün yayın boyunca bozmasın; kalıcı değişiklik ise yeniden bildirilsin.
/// </summary>
public sealed class SpeedTracker
{
    private const int Warmup = 2, Keep = 15, MinSamples = 5;
    private readonly Queue<double> _recent = new();
    private int _seen;
    private double? _reported;

    /// <summary>
    /// Bir pencerenin süresini (sn) ekler. İlk kez yeterli ölçüm olunca veya ortanca belirgin
    /// değişince (en az %25 ve 0,15 sn) yeni ortancayı döndürür; aksi halde null.
    /// </summary>
    public double? Add(double seconds)
    {
        if (++_seen <= Warmup) return null; // Vulkan derlemesi vb.
        _recent.Enqueue(seconds);
        if (_recent.Count > Keep) _recent.Dequeue();
        if (_recent.Count < MinSamples) return null;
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
