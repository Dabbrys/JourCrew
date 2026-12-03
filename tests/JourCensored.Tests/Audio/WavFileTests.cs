namespace JourCensored.Tests.Audio;

public class WavFileTests
{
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
}
