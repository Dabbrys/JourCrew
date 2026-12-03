using Microsoft.Win32;

namespace JourCensored.UI;

/// <summary>Windows açılınca programı sistem tepsisinde başlatır (HKCU, yönetici izni gerekmez).</summary>
public static class AutoStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "YayinSansuru"; // eski kurulumların başlangıç kaydı bu adla; değiştirilmez

    private static string Command => $"\"{Environment.ProcessPath}\" --tray";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue(Name) is string v && v.Equals(Command, StringComparison.OrdinalIgnoreCase);
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (on) k.SetValue(Name, Command);
        else if (k.GetValue(Name) is not null) k.DeleteValue(Name);
    }
}
