using System.Runtime.InteropServices;

namespace JourCensored.Audio;

/// <summary>
/// Tek bir uygulamanın (ve alt işlemlerinin) sesini yakalar: Windows'un uygulama sesi yakalama
/// özelliği (process loopback, Windows 11 / derleme 20348+). Biçim istenen gibi gelir (32 bit
/// float stereo, programın örnekleme hızı); Windows dönüştürür. Yoklamayla okunur
/// (<see cref="Read"/>); tek iş parçacığından kullanılmalı.
/// </summary>
internal sealed class AppLoopback : IDisposable
{
    public const int MinBuild = 20348;
    public static bool Supported => Environment.OSVersion.Version.Build >= MinBuild;

    public int ProcessId { get; }
    private IAudioClient? _client;
    private IAudioCaptureClient? _capture;
    private readonly IntPtr _event;

    private AppLoopback(int pid, IAudioClient client, IAudioCaptureClient capture, IntPtr evt)
    {
        ProcessId = pid;
        _client = client;
        _capture = capture;
        _event = evt;
    }

    /// <summary>Uygulamanın sesini yakalamaya başlar; olmazsa hata fırlatır.</summary>
    public static AppLoopback Start(int pid, int rate)
    {
        var client = Activate(pid);
        var fmt = new WaveFormatEx
        {
            FormatTag = 3, Channels = 2, SamplesPerSec = (uint)rate, BitsPerSample = 32,
            BlockAlign = 8, AvgBytesPerSec = (uint)rate * 8, Size = 0,
        };
        const uint flags = Loopback | EventCallback | AutoConvertPcm | SrcDefaultQuality;
        Check(client.Initialize(0 /* paylaşımlı */, flags, 2_000_000 /* 200 ms */, 0, ref fmt, IntPtr.Zero), "Initialize");
        IntPtr evt = CreateEvent(IntPtr.Zero, false, false, null);
        Check(client.SetEventHandle(evt), "SetEventHandle");
        var iid = typeof(IAudioCaptureClient).GUID;
        Check(client.GetService(ref iid, out var svc), "GetService");
        var capture = (IAudioCaptureClient)svc;
        Check(client.Start(), "Start");
        return new AppLoopback(pid, client, capture, evt);
    }

    /// <summary>Bekleyen bütün paketleri <paramref name="sink"/>'e verir (iç içe stereo float).</summary>
    public void Read(Action<int, float[]> sink)
    {
        var cap = _capture ?? throw new ObjectDisposedException(nameof(AppLoopback));
        while (true)
        {
            Check(cap.GetNextPacketSize(out uint packet), "GetNextPacketSize");
            if (packet == 0) return;
            Check(cap.GetBuffer(out IntPtr data, out uint frames, out uint bufFlags, out _, out _), "GetBuffer");
            try
            {
                var st = new float[frames * 2];
                if ((bufFlags & BufferSilent) == 0 && data != IntPtr.Zero) Marshal.Copy(data, st, 0, st.Length);
                sink(ProcessId, st);
            }
            finally { cap.ReleaseBuffer(frames); }
        }
    }

    public void Dispose()
    {
        try { _client?.Stop(); } catch { }
        if (_capture is not null) { try { Marshal.ReleaseComObject(_capture); } catch { } _capture = null; }
        if (_client is not null) { try { Marshal.ReleaseComObject(_client); } catch { } _client = null; }
        if (_event != IntPtr.Zero) CloseHandle(_event);
    }

    // ------------------------------------------------------------------ etkinleştirme

    private static IAudioClient Activate(int pid)
    {
        var p = new ActivationParams { ActivationType = 1 /* PROCESS_LOOPBACK */, TargetProcessId = (uint)pid, Mode = 0 /* INCLUDE_TARGET_PROCESS_TREE */ };
        int size = Marshal.SizeOf<ActivationParams>();
        IntPtr blob = Marshal.AllocHGlobal(size);
        IntPtr pv = Marshal.AllocHGlobal(Marshal.SizeOf<PropVariantBlob>());
        try
        {
            Marshal.StructureToPtr(p, blob, false);
            Marshal.StructureToPtr(new PropVariantBlob { Vt = 65 /* VT_BLOB */, Size = (uint)size, Data = blob }, pv, false);
            var handler = new Completion();
            var iid = typeof(IAudioClient).GUID;
            Check(ActivateAudioInterfaceAsync(VirtualDevice, ref iid, pv, handler, out var op), "ActivateAudioInterfaceAsync");
            try
            {
                if (!handler.Done.Wait(TimeSpan.FromSeconds(2))) throw new TimeoutException("uygulama sesi yakalama yanıt vermedi");
                Check(op.GetActivateResult(out int hr, out object? iface), "GetActivateResult");
                Check(hr, "etkinleştirme");
                return (IAudioClient)(iface ?? throw new InvalidOperationException("ses istemcisi gelmedi"));
            }
            finally { Marshal.ReleaseComObject(op); }
        }
        finally
        {
            Marshal.FreeHGlobal(pv);
            Marshal.FreeHGlobal(blob);
        }
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0) throw new InvalidOperationException($"{what} başarısız (0x{hr:X8})");
    }

    private const string VirtualDevice = "VAD\\Process_Loopback";
    private const uint Loopback = 0x00020000, EventCallback = 0x00040000, AutoConvertPcm = 0x80000000, SrcDefaultQuality = 0x08000000;
    private const uint BufferSilent = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParams { public int ActivationType; public uint TargetProcessId; public int Mode; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariantBlob
    {
        public ushort Vt, R1, R2, R3;
        public uint Size;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveFormatEx
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, Size;
    }

    /// <summary>Etkinleştirme tamamlanınca çağrılır; Windows çevik (IAgileObject) nesne ister.</summary>
    [ComVisible(true)]
    internal sealed class Completion : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new();
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            Done.Set();
            return 0;
        }
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object? activatedInterface);
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAgileObject { }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, ref WaveFormatEx format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath, ref Guid riid,
        IntPtr activationParams, IActivateAudioInterfaceCompletionHandler completionHandler, out IActivateAudioInterfaceAsyncOperation operation);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateEvent(IntPtr attrs, bool manualReset, bool initialState, string? name);

    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
