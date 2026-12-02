namespace YayinSansuru.Audio;

/// <summary>Konuşma tanıma motoru: 16 kHz mono ses alır, yasaklı kelimeleri bildirir.</summary>
public interface ISpotter : IDisposable
{
    /// <summary>Tanıma motorlarının beklediği örnekleme hızı.</summary>
    const int Rate = 16000;

    /// <summary>16 kHz mono ses ekle (mikrofon iş parçacığından).</summary>
    void Feed(float[] mono16k);

    /// <summary>Tanıma hata verip durduğunda (sansür artık çalışmıyor).</summary>
    event Action<string>? Failed;

    /// <summary>Tanınmayı bekleyen sesin süresi (sn). Gecikmeye yaklaşırsa kelimeler geç yakalanır.</summary>
    double BacklogSeconds { get; }

    /// <summary>Kayda yazılacak kısa tanım, ör. "Whisper small (ekran kartı)".</summary>
    string Description { get; }

    /// <summary>Motorun kelime zamanları kabaysa bip aralığına eklenecek ek pay (sn): önce, sonra.</summary>
    (double Before, double After) ExtraPadSec => (0, 0);
}
