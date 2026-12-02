using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YayinSansuru.Core;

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
    /// <summary>Yalnızca listedeki kelimeleri ara (daha isabetli).</summary>
    [JsonPropertyName("grammar_mode")] public bool GrammarMode { get; set; } = true;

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
    [JsonPropertyName("video_window_x")] public int? VideoWindowX { get; set; }
    [JsonPropertyName("video_window_y")] public int? VideoWindowY { get; set; }

    // --- Genel -------------------------------------------------------------
    /// <summary>Mikrofonu anında sustur / aç.</summary>
    [JsonPropertyName("panic_hotkey")] public string PanicHotkey { get; set; } = "F9";
    /// <summary>Program açılınca sansürü başlat.</summary>
    [JsonPropertyName("auto_start")] public bool AutoStart { get; set; }
    /// <summary>Pencere kapatılınca sistem tepsisinde çalış.</summary>
    [JsonPropertyName("close_to_tray")] public bool CloseToTray { get; set; } = true;

    public const int MinFps = 15, MaxFps = 60, MaxOffsetMs = 300;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly HashSet<string> Known = typeof(AppConfig)
        .GetProperties()
        .Select(p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name)
        .OfType<string>()
        .ToHashSet();

    public AppConfig Clone() => (AppConfig)MemberwiseClone();

    /// <summary>Değerleri geçerli aralıklara sıkıştırır.</summary>
    public void Clamp()
    {
        Fps = Math.Clamp(Fps, MinFps, MaxFps);
        DelayMs = Math.Clamp(DelayMs, 300, 5000);
        VideoOffsetMs = Math.Clamp(VideoOffsetMs, -MaxOffsetMs, MaxOffsetMs);
        MicVolume = Math.Clamp(MicVolume, 0, 2);
        GameVolume = Math.Clamp(GameVolume, 0, 2);
        BeepVolume = Math.Clamp(BeepVolume, 0, 1);
        PadMs = Math.Clamp(PadMs, 0, 500);
        BeepHz = Math.Clamp(BeepHz, 100, 8000);
    }

    /// <summary>
    /// Dosya yoksa varsayılanları yazar. Bozuk dosyada varsayılanları döndürür
    /// (dosyaya dokunmaz). Bilinmeyen anahtarlar uyarı olarak döner.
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
        try
        {
            var text = File.ReadAllText(path);
            using (var doc = JsonDocument.Parse(text, new JsonDocumentOptions
                   { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
            {
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var unknown = doc.RootElement.EnumerateObject().Select(p => p.Name)
                        .Where(n => !Known.Contains(n)).OrderBy(n => n).ToList();
                    if (unknown.Count > 0)
                        warnings.Add("UYARI: config.json'da bilinmeyen ayarlar yok sayıldı: " + string.Join(", ", unknown));
                }
            }
            var cfg = JsonSerializer.Deserialize<AppConfig>(text, Options) ?? new AppConfig();
            cfg.Clamp();
            return (cfg, warnings);
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidOperationException)
        {
            warnings.Add($"UYARI: config.json okunamadı ({e.Message}). Varsayılan ayarlar kullanılıyor.");
            return (new AppConfig(), warnings);
        }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
}
