using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;

namespace JourCensored.Core;

/// <summary>
/// Ana program ile ayrı işlemde çalışan Whisper arasındaki iletişim.
/// <list type="bullet">
/// <item>Ana → Whisper (stdin, ikili): [int32 örnek sayısı][float32 örnekler]; sayı -1 = çık.</item>
/// <item>Whisper → ana (stdout, UTF-8 satır): <c>JC|tür|alanlar…</c>. Son alan metindir ve '|' içerebilir.
/// Bu biçime uymayan satırlar (yerel kodun yazdıkları) yok sayılır.</item>
/// </list>
/// </summary>
public static class WorkerProtocol
{
    public enum Kind { Ready, Log, Hit, Extended, Failed, Backlog }

    public readonly record struct Message(Kind Kind, double A, double B, double C, bool Flag, string Text);

    private const string Prefix = "JC|";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    /// <summary>Tek çerçevede en fazla 60 sn 16 kHz ses; fazlası bozuk veri sayılır.</summary>
    public const int MaxFrameSamples = 16000 * 60;

    private static string N(double v) => v.ToString("R", Inv);
    private static string Clean(string s) => s.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').TrimEnd();

    public static string Ready(bool onGpu, double windowSec, double padBefore, double padAfter, string description) =>
        $"{Prefix}R|{(onGpu ? 1 : 0)}|{N(windowSec)}|{N(padBefore)}|{N(padAfter)}|{Clean(description)}";
    public static string Log(string msg) => $"{Prefix}L|{Clean(msg)}";
    public static string Hit(string word, double start, double end) => $"{Prefix}H|{N(start)}|{N(end)}|{Clean(word)}";
    public static string Extended(double start, double end) => $"{Prefix}E|{N(start)}|{N(end)}";
    public static string Failed(string msg) => $"{Prefix}F|{Clean(msg)}";
    public static string Backlog(double seconds) => $"{Prefix}B|{N(seconds)}";

    public static bool TryParse(string? line, out Message m)
    {
        m = default;
        if (line is null || !line.StartsWith(Prefix, StringComparison.Ordinal) || line.Length < Prefix.Length + 1) return false;
        char kind = line[Prefix.Length];
        string rest = line.Length > Prefix.Length + 2 ? line[(Prefix.Length + 2)..] : "";
        if (line.Length > Prefix.Length + 1 && line[Prefix.Length + 1] != '|') return false;
        switch (kind)
        {
            case 'L': m = new(Kind.Log, 0, 0, 0, false, rest); return true;
            case 'F': m = new(Kind.Failed, 0, 0, 0, false, rest); return true;
            case 'B':
                if (!Num(rest, out var b)) return false;
                m = new(Kind.Backlog, b, 0, 0, false, ""); return true;
            case 'E':
            {
                var p = rest.Split('|');
                if (p.Length != 2 || !Num(p[0], out var s) || !Num(p[1], out var e)) return false;
                m = new(Kind.Extended, s, e, 0, false, ""); return true;
            }
            case 'H':
            {
                var p = rest.Split('|', 3);
                if (p.Length != 3 || !Num(p[0], out var s) || !Num(p[1], out var e)) return false;
                m = new(Kind.Hit, s, e, 0, false, p[2]); return true;
            }
            case 'R':
            {
                var p = rest.Split('|', 5);
                if (p.Length != 5 || p[0] is not ("0" or "1") || !Num(p[1], out var w) || !Num(p[2], out var pb) || !Num(p[3], out var pa))
                    return false;
                m = new(Kind.Ready, w, pb, pa, p[0] == "1", p[4]); return true;
            }
            default: return false;
        }
    }

    private static bool Num(string s, out double v) =>
        double.TryParse(s, NumberStyles.Float, Inv, out v) && double.IsFinite(v);

    public static void WriteAudio(Stream s, ReadOnlySpan<float> samples)
    {
        Span<byte> head = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(head, samples.Length);
        s.Write(head);
        s.Write(MemoryMarshal.AsBytes(samples));
    }

    public static void WriteQuit(Stream s)
    {
        Span<byte> head = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(head, -1);
        s.Write(head);
    }

    /// <summary>Bir ses çerçevesi; çık işareti, akış sonu veya bozuk veride null.</summary>
    public static float[]? ReadAudio(Stream s)
    {
        Span<byte> head = stackalloc byte[4];
        if (!ReadExactly(s, head)) return null;
        int n = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (n < 0 || n > MaxFrameSamples) return null;
        var samples = new float[n];
        return ReadExactly(s, MemoryMarshal.AsBytes(samples.AsSpan())) ? samples : null;
    }

    private static bool ReadExactly(Stream s, Span<byte> buf)
    {
        while (buf.Length > 0)
        {
            int r = s.Read(buf);
            if (r <= 0) return false;
            buf = buf[r..];
        }
        return true;
    }
}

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
