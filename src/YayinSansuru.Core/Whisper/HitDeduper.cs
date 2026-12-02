namespace YayinSansuru.Core.Whisper;

public enum HitKind
{
    /// <summary>Yeni söyleyiş: sansürle ve bip say.</summary>
    New,
    /// <summary>Daha önce bildirilen söyleyiş ama aralığı genişledi: yeni aralığı da sansürle, bip sayma.</summary>
    Grew,
    /// <summary>Daha önce bildirilen aralığın içinde: bir şey yapma.</summary>
    Duplicate,
}

public readonly record struct HitResult(HitKind Kind, double Start, double End);

/// <summary>
/// Kayan pencerede aynı kelime 4–5 pencerede yakalanır, bazen farklı yazılışla ("siktin" / "siktir").
/// Aralığı daha önce bildirilen bir yakalamayla <c>mergeGapSec</c> içinde örtüşen yakalama aynı
/// söyleyiştir: tek bip sayılır, ama aralık genişlediyse yeni aralık da sansürlenir
/// (ilk pencerenin kenara yakın, kaba zamanına güvenilmez).
/// </summary>
public sealed class HitDeduper
{
    private readonly double _gap;
    private readonly List<(double Start, double End)> _recent = new();

    public HitDeduper(double mergeGapSec = 0.3) => _gap = mergeGapSec;

    public HitResult Check(double absStart, double absEnd)
    {
        _recent.RemoveAll(r => r.End < absStart - 30);
        for (int i = 0; i < _recent.Count; i++)
        {
            var r = _recent[i];
            if (absStart <= r.End + _gap && r.Start - _gap <= absEnd)
            {
                var merged = (Math.Min(r.Start, absStart), Math.Max(r.End, absEnd));
                _recent[i] = merged;
                return merged == r
                    ? new HitResult(HitKind.Duplicate, r.Start, r.End)
                    : new HitResult(HitKind.Grew, merged.Item1, merged.Item2);
            }
        }
        _recent.Add((absStart, absEnd));
        return new HitResult(HitKind.New, absStart, absEnd);
    }
}
