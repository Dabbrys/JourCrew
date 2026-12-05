namespace JourCensored.Core.Config;

/// <summary>
/// Yayın sürerken değişen ayarlardan hangileri yayını yeniden başlatmayı gerektirir. Gecikme,
/// ses seviyeleri, sansür sesi, kaynak, imleç, görüntü kayması, kısayollar ve yayına giden
/// uygulamalar yayın durmadan uygulanır; buradakiler (cihaz, tanıma motoru, model, fps…) ses ya
/// da görüntü hattını baştan kurmayı gerektirir.
/// </summary>
public static class LiveSettings
{
    /// <summary>Yeniden başlatma gerektiren değişikliklerin arayüz adları (değişiklik yoksa boş).</summary>
    public static List<string> RestartReasons(AppConfig running, AppConfig next)
    {
        var why = new List<string>();
        void Check(bool changed, string label) { if (changed) why.Add(label); }
        Check(running.MicDevice != next.MicDevice, "mikrofon");
        Check(running.GameDevice != next.GameDevice, "oyun sesi cihazı");
        Check(running.OutputDevice != next.OutputDevice, "çıkış cihazı");
        Check(running.GameAudio != next.GameAudio, "oyun sesi");
        Check(running.CensorGameAudio != next.CensorGameAudio, "hoparlör sansürü");
        Check(running.CensorGameAudio && next.CensorGameAudio && running.CensorGameScope != next.CensorGameScope, "hoparlör sansürü kapsamı");
        Check(running.AsrEngine != next.AsrEngine, "tanıma motoru");
        Check(running.WhisperModel != next.WhisperModel && next.AsrEngine == "whisper", "Whisper modeli");
        Check(running.WhisperGpu != next.WhisperGpu && next.AsrEngine == "whisper", "ekran kartı");
        Check(running.GrammarMode != next.GrammarMode && next.AsrEngine == "vosk", "Vosk kelime modu");
        Check(running.EvrenKey != next.EvrenKey && next.AsrEngine == "evren", "EVREN anahtarı");
        Check(running.Fps != next.Fps, "fps");
        Check(running.VideoResolution != next.VideoResolution, "çözünürlük");
        Check(running.KeepComposition != next.KeepComposition, "akıcı yakalama");
        return why;
    }

    /// <summary>Sansür sesi (mod, dosya, bip sıklığı/seviyesi, pay) değişti mi.</summary>
    public static bool CensorStyleChanged(AppConfig a, AppConfig b) =>
        a.CensorMode != b.CensorMode || a.CensorSound != b.CensorSound || a.BeepHz != b.BeepHz ||
        a.BeepVolume != b.BeepVolume || a.PadMs != b.PadMs;
}
