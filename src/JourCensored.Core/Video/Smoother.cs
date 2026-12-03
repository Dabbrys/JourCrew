namespace JourCensored.Core.Video;

/// <summary>Üstel yumuşatma: titreşen bir ölçümü (ör. ses gecikmesi) yavaşça izler.</summary>
public sealed class Smoother
{
    private readonly double _alpha;
    private double? _value;

    public Smoother(double alpha) => _alpha = alpha;

    public double Next(double value) => (_value = _value is double v ? v + _alpha * (value - v) : value).Value;
}
