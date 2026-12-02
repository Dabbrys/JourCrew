using YayinSansuru.UI;

namespace YayinSansuru;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--whisper-selftest")
            return SelfTest.RunWhisper(args[1], args[2]);
        if (args.Length == 1 && args[0] == "--shader-selftest")
            return SelfTest.RunShader();

        // Aynı anda tek kopya: ikinci kopya ses cihazlarını ve kısayolu çakıştırır.
        using var mutex = new Mutex(true, "YayinSansuru-tek-kopya", out bool first);
        if (!first)
        {
            MessageBox.Show("Jour Censored zaten çalışıyor (sistem tepsisine bakın).", "Jour Censored");
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "Beklenmeyen hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
        bool tray = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        Application.Run(new MainForm(tray));
        return 0;
    }
}
