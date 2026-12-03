namespace JourCensored.Core.Whisper;

/// <summary>
/// Whisper işlemi çökünce ne yapılacağı. 10 dakika içinde: ekran kartında ikinci çökme → işlemciye geç
/// (bir daha ekran kartına dönme); toplam 5. çökme → vazgeç (mikrofon susturulu kalır).
/// </summary>
public sealed class WorkerRestartPolicy
{
    public readonly record struct Decision(bool Restart, bool UseGpu);

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private readonly List<(TimeSpan At, bool Gpu)> _crashes = new();
    private bool _cpuOnly;

    public Decision OnCrash(bool wasGpu, TimeSpan now)
    {
        _crashes.RemoveAll(c => now - c.At > Window);
        _crashes.Add((now, wasGpu));
        if (_crashes.Count >= 5) return new(false, false);
        if (wasGpu && _crashes.Count(c => c.Gpu) >= 2) _cpuOnly = true;
        return new(true, wasGpu && !_cpuOnly);
    }
}
