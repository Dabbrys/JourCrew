using JourCensored.Core;

namespace JourCensored.Tests;

public class MinorFixTests
{
    static string TempPath() => Path.Combine(Directory.CreateTempSubdirectory().FullName, "config.json");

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

    // --- WAV ---------------------------------------------------------------
    static string WriteWav(int rate, int bits, byte[] data, uint? dataSize = null)
    {
        var path = Path.GetTempFileName();
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * bits / 8); w.Write((short)(bits / 8)); w.Write((short)bits);
        w.Write("data"u8); w.Write(dataSize ?? (uint)data.Length); w.Write(data);
        return path;
    }

    [Fact]
    public void Wav_StreamingDataSizeReadsRestOfFile()
    {
        var data = new byte[200];
        for (int i = 0; i < data.Length; i += 2) BitConverter.TryWriteBytes(data.AsSpan(i), (short)16384);
        var y = WavReader.Load(WriteWav(1000, 16, data, dataSize: 0xFFFFFFFF), 1000);
        Assert.Equal(100, y.Length);
    }

    [Fact]
    public void Wav_EmptyAfterResampleIsRejected()
    {
        var path = WriteWav(96000, 16, new byte[2]); // tek örnek
        Assert.Throws<InvalidDataException>(() => WavReader.Load(path, 16000));
    }

    [Fact]
    public void CensorFactory_FallsBackWhenWavTooShort()
    {
        var logs = new List<string>();
        var cfg = new AppConfig { CensorMode = "sound", CensorSound = WriteWav(96000, 16, new byte[2]) };
        Assert.Equal(CensorMode.Beep, CensorFactory.Create(cfg, logs.Add).Mode);
        Assert.Contains(logs, l => l.StartsWith("UYARI"));
    }

    // --- Ses/görüntü senkronu ---------------------------------------------------
    [Fact]
    public void DelayFifo_CurrentDelayStaysWithinTargetAndTolerance()
    {
        var fifo = new DelayFifo(1, 100, 30);
        Assert.Equal(100, fifo.CurrentDelayFrames);          // boşken hedef
        fifo.Push(new float[120]);
        Assert.Equal(120, fifo.CurrentDelayFrames);
        fifo.Push(new float[500]);
        Assert.Equal(130, fifo.CurrentDelayFrames);          // tolerans üstü sıkıştırılır
    }

    [Fact]
    public void Smoother_StartsAtFirstValueAndConverges()
    {
        var s = new Smoother(0.1);
        Assert.Equal(1500, s.Next(1500));
        double v = 0;
        for (int i = 0; i < 200; i++) v = s.Next(1600);
        Assert.InRange(v, 1599, 1600);
        var t = new Smoother(0.1);
        t.Next(1500);
        Assert.InRange(t.Next(1600), 1509, 1511);            // tek sıçrama yumuşatılır
    }

    // --- Kanal dönüşümü ---------------------------------------------------------
    [Fact]
    public void Remix_SurroundKeepsCenterInBothSides()
    {
        // 5.1: FL FR FC LFE BL BR — yalnızca orta kanalda ses var
        var y = PcmConvert.Remix(new[] { 0f, 0f, 1f, 0f, 0f, 0f }, 6, 2);
        Assert.True(y[0] > 0.5f && y[1] > 0.5f);
        Assert.Equal(y[0], y[1]);
    }

    [Fact]
    public void Remix_SurroundRearGoesToItsSide()
    {
        var y = PcmConvert.Remix(new[] { 0f, 0f, 0f, 0f, 1f, 0f }, 6, 2); // yalnızca BL
        Assert.True(y[0] > 0.5f);
        Assert.Equal(0f, y[1]);
    }

    [Fact]
    public void MicMono_IgnoresDeadChannel()
    {
        var x = new float[200];
        for (int i = 0; i < 100; i++) x[2 * i] = (i % 2 == 0) ? 0.5f : -0.5f; // sağ kanal ölü
        var y = PcmConvert.MicToMono(x, 2);
        Assert.All(y, v => Assert.Equal(0.5f, Math.Abs(v)));
    }

    [Fact]
    public void MicMono_AveragesWhenBothChannelsLive()
    {
        Assert.Equal(new[] { 0.5f }, PcmConvert.MicToMono(new[] { 0.4f, 0.6f }, 2));
    }

    // --- Monitör seçimi -----------------------------------------------------------
    [Fact]
    public void MonitorTarget_ResolvesByNameThenLegacyIndex()
    {
        var names = new[] { @"\\.\DISPLAY2", @"\\.\DISPLAY1" };
        Assert.Equal(1, MonitorTarget.Resolve(names, @"\\.\DISPLAY1"));
        Assert.Equal(0, MonitorTarget.Resolve(names, "0"));   // eski biçim: sıra numarası
        Assert.Equal(-1, MonitorTarget.Resolve(names, @"\\.\DISPLAY9"));
        Assert.Equal(-1, MonitorTarget.Resolve(names, "5"));
    }

    // --- Görüntü penceresi boyutu ---------------------------------------------------
    [Fact]
    public void WindowFit_ShrinksToScreenKeepingAspect()
    {
        // 1920x1040 çalışma alanının %90'ı = 1728x936; 16:9 korunarak 1664x936
        Assert.Equal((1664, 936), WindowFit.Fit(1920, 1080, 1920, 1040, 0.9));
        Assert.Equal((1280, 720), WindowFit.Fit(1280, 720, 2560, 1400, 0.9)); // sığıyorsa aynen
    }
}
