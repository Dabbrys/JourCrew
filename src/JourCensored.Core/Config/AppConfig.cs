using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JourCensored.Core.Config;

/// <summary>config.json ayarları. Anahtar adları Python sürümüyle aynıdır.</summary>
public sealed class AppConfig
{
    // --- Ses ---------------------------------------------------------------
    /// <summary>Kelimenin tanınması için ses ve görüntünün bekletildiği süre.</summary>
    [JsonPropertyName("delay_ms")] public int DelayMs { get; set; } = 1500;
    /// <summary>Cihaz adlarının bir parçası yeterli. Boş = Windows varsayılanı.</summary>
    [JsonPropertyName("mic_device")] public string MicDevice { get; set; } = "";
    /// <summary>Oyun sesinin çaldığı kulaklık/hoparlör.</summary>
    [JsonPropertyName("game_device")] public string GameDevice { get; set; } = "";
    [JsonPropertyName("output_device")] public string OutputDevice { get; set; } = "CABLE Input";
    /// <summary>Oyun sesini de geciktirip karıştır (görüntüyle senkron kalması için).</summary>
    [JsonPropertyName("game_audio")] public bool GameAudio { get; set; } = true;
    [JsonPropertyName("mic_volume")] public double MicVolume { get; set; } = 1.0;
    [JsonPropertyName("game_volume")] public double GameVolume { get; set; } = 0.8;

    // --- Sansür ------------------------------------------------------------
    /// <summary>"beep" (bip), "silence" (sessizlik), "sound" (<see cref="CensorSound"/> WAV dosyası).</summary>
    [JsonPropertyName("censor_mode")] public string CensorMode { get; set; } = "beep";
    [JsonPropertyName("censor_sound")] public string CensorSound { get; set; } = "";
    [JsonPropertyName("beep_hz")] public double BeepHz { get; set; } = 1000;
    /// <summary>Bip / ses dosyası seviyesi.</summary>
    [JsonPropertyName("beep_volume")] public double BeepVolume { get; set; } = 0.25;
    /// <summary>Kelimenin öncesine/sonrasına eklenen pay.</summary>
    [JsonPropertyName("pad_ms")] public double PadMs { get; set; } = 80;

    // --- Tanıma ------------------------------------------------------------
    [JsonPropertyName("model_path")] public string ModelPath { get; set; } = "models/vosk-model-small-tr-0.3";
    [JsonPropertyName("words_file")] public string WordsFile { get; set; } = "yasakli_kelimeler.txt";
    /// <summary>İzin verilen kelimeler: yasaklı listeye takılsa da bip'lenmez (ör. götür*, ama).</summary>
    [JsonPropertyName("allow_file")] public string AllowFile { get; set; } = "izinli_kelimeler.txt";
    /// <summary>Yalnızca listedeki kelimeleri ara (daha isabetli).</summary>
    [JsonPropertyName("grammar_mode")] public bool GrammarMode { get; set; } = true;

    /// <summary>"whisper" (önerilen; sözlüğü sınırsız), "evren" (bulut; kredi harcar) veya "vosk" (hafif; küfürlerin çoğunu bilmez).</summary>
    [JsonPropertyName("asr_engine")] public string AsrEngine { get; set; } = "whisper";
    /// <summary><see cref="WhisperModels"/>'dan biri; küçükten büyüğe hız azalır, isabet artar.</summary>
    [JsonPropertyName("whisper_model")] public string WhisperModel { get; set; } = "small";
    /// <summary>Whisper ekran kartında çalışsın (Vulkan: NVIDIA, AMD, Intel); kapalıysa işlemci.</summary>
    [JsonPropertyName("whisper_gpu")] public bool WhisperGpu { get; set; } = true;
    /// <summary>EVREN API anahtarı, Windows DPAPI ile şifreli ("dpapi:…"); açık anahtar dosyaya yazılmaz.</summary>
    [JsonPropertyName("evren_key")] public string EvrenKey { get; set; } = "";

    /// <summary>Sorun giderme: Whisper'ın duyduğu her şeyi Kayıt sekmesine yaz.</summary>
    [JsonPropertyName("log_transcript")] public bool LogTranscript { get; set; }

    /// <summary>Hoparlör sesini (oyun, Discord, müzik) de tanıyıp sansürle; ikinci bir tanıyıcı çalışır.</summary>
    [JsonPropertyName("censor_game_audio")] public bool CensorGameAudio { get; set; }

    /// <summary>
    /// Oyun sesinden çıkarılan uygulamalar (virgülle; ör. "Spotify"): kulaklıkta duyulur, yayına gitmez.
    /// Boşsa oyun sesi cihazının tamamı yakalanır (eski davranış). Windows 11 gerekir.
    /// </summary>
    /// <summary>Hoparlör sansürünün kapsamı: "all" (bütün hoparlör sesi) ya da "discord" (yalnız Discord; Windows 11).</summary>
    [JsonPropertyName("censor_game_scope")] public string CensorGameScope { get; set; } = "all";

    [JsonPropertyName("exclude_apps")] public string ExcludeApps { get; set; } = "Spotify";

    public static readonly string[] WhisperModels =
        { "tiny", "base", "small", "medium", "large-v3-turbo", "large-v3-turbo-q8", "large-v3" };

    // --- Teknik ------------------------------------------------------------
    [JsonPropertyName("sample_rate")] public int SampleRate { get; set; } = 48000;
    [JsonPropertyName("block_ms")] public int BlockMs { get; set; } = 20;
    [JsonPropertyName("drift_tolerance_ms")] public int DriftToleranceMs { get; set; } = 120;

    // --- Görüntü -----------------------------------------------------------
    [JsonPropertyName("fps")] public int Fps { get; set; } = 30;
    /// <summary>"source", "1080p" veya "720p".</summary>
    [JsonPropertyName("video_resolution")] public string VideoResolution { get; set; } = "1080p";
    /// <summary>"" = seçilmedi; "window:&lt;başlık parçası&gt;" veya "monitor:&lt;index&gt;".</summary>
    [JsonPropertyName("capture_target")] public string CaptureTarget { get; set; } = "";
    /// <summary>Ses/görüntü ince ayarı: görüntüye eklenen ek gecikme (−300..300).</summary>
    [JsonPropertyName("video_offset_ms")] public int VideoOffsetMs { get; set; } = 0;
    [JsonPropertyName("show_cursor")] public bool ShowCursor { get; set; } = true;
    /// <summary>Oyun ekranı kaplarken Windows'u sürekli çizmeye zorla (yoksa fare oynamadıkça yakalama fps'i düşer).</summary>
    [JsonPropertyName("keep_composition")] public bool KeepComposition { get; set; } = true;
    [JsonPropertyName("video_window_x")] public int? VideoWindowX { get; set; }
    [JsonPropertyName("video_window_y")] public int? VideoWindowY { get; set; }

    // --- Genel -------------------------------------------------------------
    /// <summary>Mikrofonu anında sustur / aç.</summary>
    [JsonPropertyName("panic_hotkey")] public string PanicHotkey { get; set; } = "F9";
    /// <summary>Basılı tutulduğu sürece mikrofon sessiz.</summary>
    [JsonPropertyName("hotkey_hold_mute")] public string HotkeyHoldMute { get; set; } = "";
    /// <summary>Basılı tutulduğu sürece söylenen bip'lenir (elle sansür).</summary>
    [JsonPropertyName("hotkey_hold_beep")] public string HotkeyHoldBeep { get; set; } = "";
    [JsonPropertyName("hotkey_start_stop")] public string HotkeyStartStop { get; set; } = "";
    [JsonPropertyName("hotkey_test_beep")] public string HotkeyTestBeep { get; set; } = "";
    /// <summary>Yayın Görüntüsü penceresini gizle / göster.</summary>
    [JsonPropertyName("hotkey_toggle_window")] public string HotkeyToggleWindow { get; set; } = "";
    /// <summary>EVREN düşüp yedek Whisper'a geçildiyse yeniden EVREN'e dön.</summary>
    [JsonPropertyName("hotkey_return_evren")] public string HotkeyReturnEvren { get; set; } = "";
    /// <summary>Yayın Görüntüsü ekran dışına gizlenmiş mi (Başlat'ta uygulanır).</summary>
    [JsonPropertyName("video_window_hidden")] public bool VideoWindowHidden { get; set; }
    /// <summary>Program açılınca sansürü başlat.</summary>
    [JsonPropertyName("auto_start")] public bool AutoStart { get; set; }
    /// <summary>Pencere kapatılınca sistem tepsisinde çalış.</summary>
    [JsonPropertyName("close_to_tray")] public bool CloseToTray { get; set; } = true;
    /// <summary>Açılışta GitHub'da yeni sürüm var mı diye bak.</summary>
    [JsonPropertyName("check_updates")] public bool CheckUpdates { get; set; } = true;
    /// <summary>"Ayarları kaydet"e basınca Ana Sayfa'ya dön.</summary>
    [JsonPropertyName("home_after_save")] public bool HomeAfterSave { get; set; } = true;

    public const int MinFps = 15, MaxFps = 60, MaxOffsetMs = 300, MaxDelayMs = 15000;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly Dictionary<string, PropertyInfo> Known = typeof(AppConfig)
        .GetProperties()
        .Select(p => (Name: p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name, Prop: p))
        .Where(x => x.Name is not null)
        .ToDictionary(x => x.Name!, x => x.Prop);

    public AppConfig Clone() => (AppConfig)MemberwiseClone();

    /// <summary>Değerleri geçerli aralıklara sıkıştırır.</summary>
    public void Clamp()
    {
        Fps = Math.Clamp(Fps, MinFps, MaxFps);
        if (string.IsNullOrWhiteSpace(AllowFile)) AllowFile = "izinli_kelimeler.txt";
        ExcludeApps ??= ""; // elle düzenlenmiş dosyada null
        if (CensorGameScope is not ("all" or "discord")) CensorGameScope = "all";
        DelayMs = Math.Clamp(DelayMs, 300, MaxDelayMs);
        VideoOffsetMs = Math.Clamp(VideoOffsetMs, -MaxOffsetMs, MaxOffsetMs);
        MicVolume = Math.Clamp(MicVolume, 0, 2);
        GameVolume = Math.Clamp(GameVolume, 0, 2);
        BeepVolume = Math.Clamp(BeepVolume, 0, 1);
        PadMs = Math.Clamp(PadMs, 0, 500);
        BeepHz = Math.Clamp(BeepHz, 100, 8000);
        // Konuşma tanıma 16 kHz ister; örnekleme hızı onun katı olmalı.
        if (SampleRate is not (16000 or 32000 or 48000)) SampleRate = 48000;
        BlockMs = Math.Clamp(BlockMs, 5, 100);
        if (AsrEngine is not ("whisper" or "vosk" or "evren")) AsrEngine = "whisper";
        if (!WhisperModels.Contains(WhisperModel)) WhisperModel = "small";
        DriftToleranceMs = Math.Clamp(DriftToleranceMs, 20, 1000);
    }

    /// <summary>
    /// Dosya yoksa varsayılanları yazar. Bozuk dosyada varsayılanları döndürür ve dosyayı
    /// <c>config.json.bak</c> olarak saklar. Her ayar ayrı okunur: biri hatalıysa yalnızca o
    /// varsayılana döner; <c>null</c> değerler varsayılan sayılır. Bilinmeyen anahtarlar uyarı olarak döner.
    /// </summary>
    public static (AppConfig Config, List<string> Warnings) Load(string path)
    {
        var warnings = new List<string>();
        if (!File.Exists(path))
        {
            var def = new AppConfig();
            try { def.Save(path); }
            catch (Exception e) { warnings.Add($"UYARI: {path} yazılamadı: {e.Message}"); }
            return (def, warnings);
        }
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"UYARI: config.json okunamadı ({e.Message}). Varsayılan ayarlar kullanılıyor.");
            return (new AppConfig(), warnings);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                doc.Dispose();
                throw new JsonException("kök bir nesne değil");
            }
        }
        catch (JsonException e)
        {
            var bak = path + ".bak";
            try { File.Copy(path, bak, overwrite: true); } catch (Exception) { bak = "(yedeklenemedi)"; }
            warnings.Add($"UYARI: config.json bozuk ({e.Message}). Varsayılan ayarlar kullanılıyor; eski dosya {Path.GetFileName(bak)} olarak saklandı.");
            return (new AppConfig(), warnings);
        }

        var cfg = new AppConfig();
        var unknown = new List<string>();
        var bad = new List<string>();
        using (doc)
        {
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (!Known.TryGetValue(p.Name, out var prop)) { unknown.Add(p.Name); continue; }
                if (p.Value.ValueKind == JsonValueKind.Null) continue; // null = varsayılan
                if (TryRead(p.Value, prop.PropertyType, out var value)) prop.SetValue(cfg, value);
                else bad.Add(p.Name);
            }
        }
        if (unknown.Count > 0)
            warnings.Add("UYARI: config.json'da bilinmeyen ayarlar yok sayıldı: " + string.Join(", ", unknown.OrderBy(n => n)));
        if (bad.Count > 0)
            warnings.Add("UYARI: config.json'da okunamayan ayarlar varsayılana döndü: " + string.Join(", ", bad));
        cfg.Clamp();
        return (cfg, warnings);
    }

    private static bool TryRead(JsonElement e, Type type, out object? value)
    {
        value = null;
        var t = Nullable.GetUnderlyingType(type) ?? type;
        // 1500.0 gibi ondalıklı yazılmış tam sayılar kabul edilir.
        if (t == typeof(int) && e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var d)
            && Math.Abs(d) < int.MaxValue)
        {
            value = (int)Math.Round(d);
            return true;
        }
        try
        {
            value = e.Deserialize(type, Options);
            return value is not null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
}
