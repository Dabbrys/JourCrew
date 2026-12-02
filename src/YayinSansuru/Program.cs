using YayinSansuru.UI;

namespace YayinSansuru;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Aynı anda tek kopya: ikinci kopya ses cihazlarını ve kısayolu çakıştırır.
        using var mutex = new Mutex(true, "YayinSansuru-tek-kopya", out bool first);
        if (!first)
        {
            MessageBox.Show("Yayın Sansürü zaten çalışıyor (sistem tepsisine bakın).", "Yayın Sansürü");
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "Beklenmeyen hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
        bool tray = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        Application.Run(new MainForm(tray));
    }
}
