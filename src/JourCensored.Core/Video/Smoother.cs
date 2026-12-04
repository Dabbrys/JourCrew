namespace JourCensored.Core.Video;

/// <summary>Üstel yumuşatma: titreşen bir ölçümü (ör. ses gecikmesi) yavaşça izler.</summary>
public sealed class Smoother
{
    private readonly double _alpha, _snap;
    private double? _value;

    /// <param name="snap">
    /// Bundan büyük sıçramada yumuşatmadan hemen yeni değere geçer. Görüntü gecikmesinde: kullanıcı
    /// gecikmeyi değiştirince ses bir anda geçiyor; görüntü saniyelerce yavaş/hızlı oynayıp takılmasın.
    /// </param>
    public Smoother(double alpha, double snap = double.PositiveInfinity)
    {
        _alpha = alpha;
        _snap = snap;
    }

    public double Next(double value)
    {
        _value = _value is double v && Math.Abs(value - v) <= _snap ? v + _alpha * (value - v) : value;
        return _value.Value;
    }
}
