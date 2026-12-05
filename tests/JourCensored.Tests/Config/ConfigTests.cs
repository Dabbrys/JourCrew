namespace JourCensored.Tests.Config;

public class ConfigTests
{
    static string TempPath() => Path.Combine(Directory.CreateTempSubdirectory().FullName, "config.json");

    [Fact]
    public void Config_MissingFileWritesDefaults()
    {
        var path = TempPath();
        var (cfg, warnings) = AppConfig.Load(path);
        Assert.True(File.Exists(path));
        Assert.Empty(warnings);
        Assert.Equal(1500, cfg.DelayMs);
        Assert.Equal(30, cfg.Fps);
        Assert.Equal("1080p", cfg.VideoResolution);
        Assert.Equal("F9", cfg.PanicHotkey);
        Assert.Equal("CABLE Input", cfg.OutputDevice);
        Assert.True(cfg.GameAudio);
        Assert.True(cfg.HomeAfterSave);
        Assert.False(cfg.CensorGameAudio); // ek yük/kredi: kullanıcı açar
        Assert.Equal("Spotify", cfg.ExcludeApps); // telifli müzik yayına gitmesin
        Assert.Equal("all", cfg.CensorGameScope);
    }

    [Fact]
    public void Config_ExcludeAppsRoundTrips()
    {
        var path = TempPath();
        new AppConfig { ExcludeApps = "" }.Save(path);
        Assert.Contains("\"exclude_apps\": \"\"", File.ReadAllText(path));
        Assert.Equal("", AppConfig.Load(path).Config.ExcludeApps);
    }

    [Fact]
    public void Config_CensorGameAudioRoundTrips()
    {
        var path = TempPath();
        new AppConfig { CensorGameAudio = true }.Save(path);
        Assert.Contains("\"censor_game_audio\": true", File.ReadAllText(path));
        Assert.True(AppConfig.Load(path).Config.CensorGameAudio);
    }

    [Fact]
    public void Config_HomeAfterSaveRoundTrips()
    {
        var path = TempPath();
        new AppConfig { HomeAfterSave = false }.Save(path);
        Assert.Contains("\"home_after_save\": false", File.ReadAllText(path));
        Assert.False(AppConfig.Load(path).Config.HomeAfterSave);
    }

    [Fact]
    public void Config_RoundTrip()
    {
        var path = TempPath();
        var cfg = new AppConfig { DelayMs = 2000, Fps = 45, MicDevice = "Mikrofon (Şirket)", CensorMode = "sound", VideoOffsetMs = -120 };
        cfg.Save(path);
        Assert.Contains("\"delay_ms\": 2000", File.ReadAllText(path));
        Assert.Contains("Şirket", File.ReadAllText(path)); // Türkçe karakter kaçırılmamalı
        var (back, _) = AppConfig.Load(path);
        Assert.Equal(2000, back.DelayMs);
        Assert.Equal(45, back.Fps);
        Assert.Equal("Mikrofon (Şirket)", back.MicDevice);
        Assert.Equal("sound", back.CensorMode);
        Assert.Equal(-120, back.VideoOffsetMs);
    }

    [Fact]
    public void Config_LoadsLegacyPythonFile()
    {
        var path = TempPath();
        File.WriteAllText(path, """
        {
          "delay_ms": 1800, "mic_device": "USB", "game_device": "", "output_device": "CABLE Input",
          "game_audio": true, "mic_volume": 1.2, "game_volume": 0.8, "beep_hz": 800, "beep_volume": 0.3,
          "pad_ms": 100, "model_path": "models/vosk-model-small-tr-0.3", "words_file": "yasakli_kelimeler.txt",
          "grammar_mode": false, "sample_rate": 48000, "block_ms": 20, "drift_tolerance_ms": 120, "eski": 1
        }
        """);
        var (cfg, warnings) = AppConfig.Load(path);
        Assert.Equal(1800, cfg.DelayMs);
        Assert.Equal("USB", cfg.MicDevice);
        Assert.Equal(1.2, cfg.MicVolume, 6);
        Assert.Equal(800, cfg.BeepHz);
        Assert.False(cfg.GrammarMode);
        Assert.Equal(30, cfg.Fps); // yeni alan varsayılanı
        Assert.Contains(warnings, w => w.Contains("eski"));
    }

    [Fact]
    public void Config_CorruptFileFallsBackToDefaults()
    {
        var path = TempPath();
        File.WriteAllText(path, "{ bozuk json");
        var (cfg, warnings) = AppConfig.Load(path);
        Assert.Equal(1500, cfg.DelayMs);
        Assert.NotEmpty(warnings);
        Assert.Equal("{ bozuk json", File.ReadAllText(path)); // kullanıcının dosyasının üstüne yazılmaz
    }

    [Fact]
    public void Config_ClampsFps()
    {
        var cfg = new AppConfig { Fps = 120, DelayMs = 99999, VideoOffsetMs = -1000, MicVolume = 5, BeepVolume = 3 };
        cfg.Clamp();
        Assert.Equal(60, cfg.Fps);
        Assert.Equal(15000, cfg.DelayMs); // üst sınır 15 sn (5 sn yetmeyen kullanıcılar oldu)
        Assert.Equal(-300, cfg.VideoOffsetMs);
        Assert.Equal(2, cfg.MicVolume);
        Assert.Equal(1, cfg.BeepVolume);
        cfg.Fps = 5;
        cfg.Clamp();
        Assert.Equal(15, cfg.Fps);
    }

    [Fact]
    public void Config_LoadClampsOutOfRangeValues()
    {
        var path = TempPath();
        File.WriteAllText(path, """{ "fps": 240 }""");
        Assert.Equal(60, AppConfig.Load(path).Config.Fps);
    }

    [Fact]
    public void CensorFactory_FallsBackToBeepOnBadWav()
    {
        var logs = new List<string>();
        var cfg = new AppConfig { CensorMode = "sound", CensorSound = "/yok/dosya.wav" };
        var c = CensorFactory.Create(cfg, logs.Add);
        Assert.Equal(CensorMode.Beep, c.Mode);
        Assert.Contains(logs, l => l.StartsWith("UYARI"));
    }

    [Fact]
    public void CensorFactory_MapsModes()
    {
        Assert.Equal(CensorMode.Silence, CensorFactory.Create(new AppConfig { CensorMode = "silence" }, _ => { }).Mode);
        Assert.Equal(CensorMode.Beep, CensorFactory.Create(new AppConfig { CensorMode = "garip" }, _ => { }).Mode);
    }

    // --- config.json dayanıklılığı -------------------------------------------
    [Fact]
    public void Config_NullValuesFallBackToDefaults()
    {
        var path = TempPath();
        File.WriteAllText(path, """{ "capture_target": null, "words_file": null, "delay_ms": 1800 }""");
        var (cfg, _) = AppConfig.Load(path);
        Assert.Equal("", cfg.CaptureTarget);
        Assert.Equal("yasakli_kelimeler.txt", cfg.WordsFile);
        Assert.Equal(1800, cfg.DelayMs);
    }

    [Fact]
    public void Config_OneWrongTypedValueKeepsTheRest()
    {
        var path = TempPath();
        File.WriteAllText(path, """{ "delay_ms": 1500.0, "fps": "otuz", "mic_device": "USB" }""");
        var (cfg, warnings) = AppConfig.Load(path);
        Assert.Equal(1500, cfg.DelayMs);   // tam sayı olarak okunur
        Assert.Equal(30, cfg.Fps);         // okunamadı -> varsayılan
        Assert.Equal("USB", cfg.MicDevice);
        Assert.Contains(warnings, w => w.Contains("fps"));
    }

    [Fact]
    public void Config_ClampsTechnicalFields()
    {
        var cfg = new AppConfig { SampleRate = 44100, BlockMs = 0, DriftToleranceMs = 99999 };
        cfg.Clamp();
        Assert.Equal(48000, cfg.SampleRate);
        Assert.Equal(5, cfg.BlockMs);
        Assert.Equal(1000, cfg.DriftToleranceMs);
        cfg.SampleRate = 16000;
        cfg.Clamp();
        Assert.Equal(16000, cfg.SampleRate);
    }

    [Fact]
    public void Config_CorruptFileIsBackedUp()
    {
        var path = TempPath();
        File.WriteAllText(path, "{ bozuk json");
        var (_, warnings) = AppConfig.Load(path);
        Assert.Equal("{ bozuk json", File.ReadAllText(path + ".bak"));
        Assert.Contains(warnings, w => w.Contains("config.json.bak"));
    }

    [Fact]
    public void Config_HotkeyDefaults()
    {
        var c = new AppConfig();
        Assert.Equal("F9", c.PanicHotkey);
        Assert.Equal("", c.HotkeyHoldMute);
        Assert.Equal("", c.HotkeyHoldBeep);
        Assert.Equal("", c.HotkeyStartStop);
        Assert.Equal("", c.HotkeyTestBeep);
        Assert.Equal("", c.HotkeyToggleWindow);
        Assert.Equal("", c.HotkeyReturnEvren);
        Assert.False(c.VideoWindowHidden);
    }
}
