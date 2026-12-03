using System.Runtime.InteropServices;
using JourCensored.Core;

namespace JourCensored.UI;

/// <summary>
/// Kısayolları 10 ms'de bir <c>GetAsyncKeyState</c> ile yoklar. RegisterHotKey'in aksine tuşu
/// oyundan çalmaz (F9 oyunda da çalışmaya devam eder), basılı tutmayı ve fare yan tuşlarını destekler.
/// Olaylar yoklama iş parçacığında gelir; arayüze aktarmak çağıranın işidir.
/// </summary>
public sealed class HotkeyPoller : IDisposable
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);

    private readonly Action<string, bool> _onEvent;
    private readonly Thread _thread;
    private readonly object _lock = new();
    private HotkeyMatcher _matcher = new(Array.Empty<(string, string)>());
    private Action<string?>? _capture;       // atama modu: sonraki tuş/kombinasyon
    private HashSet<uint> _captureStartDown = new();
    private long _captureDeadline;
    private const int CaptureTimeoutMs = 10_000;
    private volatile bool _stop;

    public HotkeyPoller(Action<string, bool> onEvent)
    {
        _onEvent = onEvent;
        _thread = new Thread(Run) { IsBackground = true, Name = "hotkeys" };
        _thread.Start();
    }

    public void SetBindings(IEnumerable<(string Action, string Key)> bindings)
    {
        var m = new HotkeyMatcher(bindings);
        m.Suppress(DownKeys(m.KeysToPoll)); // kaydederken basılı tuş eski/yeni işlevini tetiklemesin
        lock (_lock) _matcher = m;
    }

    /// <summary>
    /// Bir sonraki tuşu/kombinasyonu yakalar ("Ctrl+Shift+M", "Mouse4"...). Esc, 10 sn zaman aşımı
    /// veya <see cref="CancelCapture"/> iptal eder (null). Bekleyen başka atama önce iptal edilir.
    /// Sol/sağ fare tuşu atanamaz (tıklamayla karışır). Atama sürerken kısayollar çalışmaz.
    /// </summary>
    public void Capture(Action<string?> onCaptured)
    {
        CancelCapture();
        lock (_lock)
        {
            _capture = onCaptured;
            _captureStartDown = DownKeys(AllKeys);
            _captureDeadline = Environment.TickCount64 + CaptureTimeoutMs;
        }
    }

    /// <summary>Bekleyen atamayı iptal eder (geri çağrı null ile çağrılır: eski değer geri gelir).</summary>
    public void CancelCapture()
    {
        Action<string?>? pending;
        lock (_lock) { pending = _capture; _capture = null; }
        pending?.Invoke(null);
    }

    private static readonly uint[] AllKeys = Enumerable.Range(0x03, 0xFE - 0x03).Select(i => (uint)i).ToArray();

    private static bool IsModifier(uint vk) => vk is 0x10 or 0x11 or 0x12 or (>= 0xA0 and <= 0xA5);

    private static HashSet<uint> DownKeys(IEnumerable<uint> keys)
    {
        var down = new HashSet<uint>();
        foreach (var vk in keys)
            if ((GetAsyncKeyState((int)vk) & 0x8000) != 0) down.Add(vk);
        return down;
    }

    private void Run()
    {
        while (!_stop)
        {
            try
            {
                Action<string?>? capture;
                HotkeyMatcher matcher;
                lock (_lock) { capture = _capture; matcher = _matcher; }
                if (capture is not null)
                {
                    if (Environment.TickCount64 > _captureDeadline) CancelCapture();
                    else PollCapture(capture);
                }
                else
                {
                    foreach (var (action, pressed) in matcher.Update(DownKeys(matcher.KeysToPoll)))
                        _onEvent(action, pressed);
                }
            }
            catch { /* yoklama iş parçacığı ölmesin */ }
            Thread.Sleep(10);
        }
    }

    private void PollCapture(Action<string?> capture)
    {
        var down = DownKeys(AllKeys);
        HashSet<uint> startDown;
        lock (_lock) startDown = _captureStartDown;
        // Atama başlarken basılı olan tuşlar (ör. Ata düğmesine tıklama) bırakılınca yeni sayılır.
        startDown.IntersectWith(down);
        foreach (var vk in down)
        {
            if (startDown.Contains(vk) || IsModifier(vk)) continue;
            string? text = vk == 0x1B ? null : HotkeyParser.TryKeyName(vk) is null
                ? null : HotkeyParser.Format(HotkeyMatcher.ModsOf(down), vk);
            if (vk != 0x1B && text is null) continue; // adı olmayan tuş (ör. Türkçe harf tuşları): atlanır
            lock (_lock)
            {
                if (_capture != capture) return;
                _capture = null;
                _matcher.Suppress(down); // atanan tuş, bırakılmadan eski işlevini tetiklemesin
            }
            capture(text);
            return;
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(500);
    }
}
