using JourCensored.UI;

namespace JourCensored;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--whisper-selftest")
            return SelfTest.RunWhisper(args[1], args[2]);
        // Whisper'ın ayrı işlemi (ana program kendini bu bağımsızla başlatır); tek kopya denetiminden önce.
        if (args.Length > 0 && args[0] == JourCensored.Audio.WhisperWorker.Arg)
            return JourCensored.Audio.WhisperWorker.Run(args);
        if (args.Length == 3 && args[0] == "--whisper-remote-selftest")
            return SelfTest.RunRemoteWhisper(args[1], args[2]);
        if (args.Length == 1 && args[0] == "--adapter-selftest")
            return SelfTest.RunAdapter();
        if (args.Length == 1 && args[0] == "--shader-selftest")
            return SelfTest.RunShader();

        // Aynı anda tek kopya: ikinci kopya ses cihazlarını ve kısayolu çakıştırır.
        // Ad eski sürümlerle aynı kalmalı: güncelleme sırasında iki kopya açılmasın.
        using var mutex = new Mutex(true, "YayinSansuru-tek-kopya", out bool first);
        if (!first)
        {
            MessageBox.Show("Jour Censored zaten çalışıyor (sistem tepsisine bakın).", "Jour Censored");
            return 0;
        }
        PowerThrottling.OptOut(); // alt-tab'da Windows 11 verimlilik modu yayın fps'ini düşürmesin
        ApplicationConfiguration.Initialize();
        CrashGuard.Install(); // kayıt dosyası + beklenmeyen hatalar (çökmeden önce)
        bool tray = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        Application.Run(new MainForm(tray));
        return 0;
    }
}
