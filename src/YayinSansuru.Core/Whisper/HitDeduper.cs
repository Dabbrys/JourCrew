namespace YayinSansuru.Core.Whisper;

/// <summary>
/// Kayan pencerede aynı kelime 4–5 pencerede yakalanır; bunları tek bip sayar.
/// Aynı kelime, aralıkları <c>mergeGapSec</c> içinde örtüşüyorsa aynı söyleyiştir.
/// </summary>
public sealed class HitDeduper
{
    private readonly double _gap;
    private readonly List<(string Word, double Start, double End)> _recent = new();

    public HitDeduper(double mergeGapSec = 0.3) => _gap = mergeGapSec;

    public bool IsNew(string normalizedWord, double absStart, double absEnd)
    {
        _recent.RemoveAll(r => r.End < absStart - 30);
        for (int i = 0; i < _recent.Count; i++)
        {
            var r = _recent[i];
            if (r.Word == normalizedWord && absStart <= r.End + _gap && r.Start - _gap <= absEnd)
            {
                _recent[i] = (r.Word, Math.Min(r.Start, absStart), Math.Max(r.End, absEnd));
                return false;
            }
        }
        _recent.Add((normalizedWord, absStart, absEnd));
        return true;
    }
}
