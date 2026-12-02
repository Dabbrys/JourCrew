using System.Runtime.InteropServices;
using YayinSansuru.Core;

namespace YayinSansuru.UI;

/// <summary>Sistem genelinde kısayol tuşu: program arka plandayken (oyun açıkken) de çalışır.</summary>
public sealed class GlobalHotkey : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int Id = 1;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    private readonly Action _onPress;
    public string Text { get; }

    /// <exception cref="FormatException">Kısayol metni geçersiz.</exception>
    /// <exception cref="InvalidOperationException">Kısayol başka bir program tarafından kullanılıyor.</exception>
    public GlobalHotkey(string text, Action onPress)
    {
        var (mods, vk) = HotkeyParser.Parse(text);
        Text = text;
        _onPress = onPress;
        CreateHandle(new CreateParams());
        if (!RegisterHotKey(Handle, Id, mods | MOD_NOREPEAT, vk))
        {
            DestroyHandle();
            throw new InvalidOperationException($"'{text}' kısayolu alınamadı (başka bir program kullanıyor olabilir).");
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam == Id) _onPress();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            UnregisterHotKey(Handle, Id);
            DestroyHandle();
        }
    }
}
