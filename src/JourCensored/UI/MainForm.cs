using System.Collections.Concurrent;
using JourCensored.Audio;
using JourCensored.Video;
using JourCensored.UI.Controls;

namespace JourCensored.UI;

public sealed partial class MainForm : Form
{
    private const string DefaultLabel = "(Windows varsayılanı)";
    private const string WordsTemplate =
        "# Her satıra bir kelime yazın. # ile başlayan satırlar yok sayılır.\r\n" +
        "#   kelime    -> yalnızca bu kelime\r\n" +
        "#   kelime*   -> bu kökle başlayan her şey (kelimeler, kelimeyi, ...)\r\n";

    private readonly string _base = AppContext.BaseDirectory;
    private readonly string _cfgPath;
    private AppConfig _cfg;
    private readonly bool _startHidden;
    private bool _shownOnce;
    private bool _exiting;
    private bool _trayHintShown;
    private readonly bool _firstRun;

    private readonly ConcurrentQueue<string> _logQ = new();
    private AudioEngine? _audio;
    private DelayedVideo? _video;
    private bool _starting;
    private Task? _stopTask;
    private HotkeyPoller? _poller;
    private readonly Dictionary<string, TextBox> _hkBoxes = new();

    /// <summary>(eylem, arayüz adı). Ayar alanları <see cref="HotkeyOf"/> / <see cref="SetHotkey"/>.</summary>
    private static readonly (string Action, string Label)[] HotkeyActions =
    {
        ("mute", "Mikrofonu sustur / aç"),
        ("hold_mute", "Basılı tutunca sustur"),
        ("hold_beep", "Basılı tutunca bip (elle sansür)"),
        ("start_stop", "Başlat / Durdur"),
        ("test_beep", "Test bip"),
        ("toggle_window", "Yayın Görüntüsü gizle / göster"),
        ("return_evren", "EVREN'e dön (yedek Whisper'dan)"),
    };

    private static string HotkeyOf(AppConfig c, string action) => action switch
    {
        "mute" => c.PanicHotkey, "hold_mute" => c.HotkeyHoldMute, "hold_beep" => c.HotkeyHoldBeep,
        "start_stop" => c.HotkeyStartStop, "test_beep" => c.HotkeyTestBeep, "toggle_window" => c.HotkeyToggleWindow,
        "return_evren" => c.HotkeyReturnEvren,
        _ => "",
    };

    private static void SetHotkey(AppConfig c, string action, string key)
    {
        switch (action)
        {
            case "mute": c.PanicHotkey = key; break;
            case "hold_mute": c.HotkeyHoldMute = key; break;
            case "hold_beep": c.HotkeyHoldBeep = key; break;
            case "start_stop": c.HotkeyStartStop = key; break;
            case "test_beep": c.HotkeyTestBeep = key; break;
            case "toggle_window": c.HotkeyToggleWindow = key; break;
            case "return_evren": c.HotkeyReturnEvren = key; break;
        }
    }

    private static IEnumerable<(string, string)> Bindings(AppConfig c) => HotkeyActions.Select(a => (a.Action, HotkeyOf(c, a.Action)));

    // Üst çubuk
    private const string StartText = "▶  Başlat", StopText = "■  Durdur";
    private readonly RoundButton _startBtn = new(RoundButton.Style.Primary) { Text = StartText, Size = new Size(132, 40), Radius = 12 };
    private readonly StatusPill _status = new() { Margin = new Padding(14, 4, 0, 0) };
    private readonly RoundButton _muteBtn = new() { Text = "Sustur", Enabled = false, AutoSize = true };
    private readonly RoundButton _testBtn = new() { Text = "Test bip", Enabled = false, AutoSize = true };
    private readonly RoundButton _hideBtn = new() { Text = "Görüntüyü gizle", Enabled = false, AutoSize = true };
    // Yalnız EVREN düşüp yedek Whisper çalışırken görünür.
    private readonly RoundButton _evrenBtn = new(RoundButton.Style.Primary) { Text = "EVREN'e dön", AutoSize = true, Visible = false };

    // Ana sayfa: canlı durum kartları
    private readonly Meter _statMic = new() { Width = 200, Margin = new Padding(0, 12, 0, 10) };
    private readonly Label _statMicSub = SubLabel();
    private readonly Label _statBeeps = BigLabel(Theme.Danger), _statBeepSub = SubLabel();
    private readonly Label _statFps = BigLabel(Theme.Text), _statFpsSub = SubLabel();
    private readonly Label _statAsr = BigLabel(Theme.Text), _statAsrSub = SubLabel();
    private readonly ChecklistView _checklist = new() { Dock = DockStyle.Fill };
    private readonly EventsView _events = new() { Dock = DockStyle.Fill };

    // Ana sayfa: hızlı ayarlar (asıl denetimlerle eşlenir)
    private readonly TrackBar _qDelay = new() { Minimum = 3, Maximum = AppConfig.MaxDelayMs / 100, TickStyle = TickStyle.None, AutoSize = false, Height = 30, Dock = DockStyle.Top };
    private readonly Label _qDelayVal = new() { AutoSize = true, Font = Theme.Mono, ForeColor = Theme.Muted, Anchor = AnchorStyles.Right };
    private readonly RoundButton[] _qSounds = { new(RoundButton.Style.Segment) { Text = "Bip" }, new(RoundButton.Style.Segment) { Text = "Sessiz" }, new(RoundButton.Style.Segment) { Text = "Dosya" } };
    private readonly ComboBox _qEngine = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private Label _qModelLbl = null!, _wModelRowLbl = null!, _evrenKeyLbl = null!;
    private readonly ComboBox _qModel = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _qSource = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private bool _syncing;

    // Ana sayfa için toplanan durum
    private int? _asrMs, _asrRecMs;
    private bool _unfocusedWarned; // yayın başına bir kez
    private string? _asrName; // çalışan tanıma motoru (kayıttan); null: başlamadı
    private DateTime? _lastBeepAt;
    private bool _hasCable = true;
    private int _wordCount, _lastBeeps;

    // Ses
    private readonly ComboBox _mic = Combo(), _game = Combo(), _out = Combo();
    private readonly NumericUpDown _delay = Num(300, AppConfig.MaxDelayMs, 100);
    private readonly CheckBox _gameOn = new() { Text = "Oyun sesini de geciktirip yayına ver (önerilen)", AutoSize = true };
    private readonly TrackBar _micVol = Track(200), _gameVol = Track(200);

    // Görüntü
    private readonly ComboBox _source = Combo();
    private readonly List<string> _sourceValues = new();
    private readonly NumericUpDown _fps = Num(AppConfig.MinFps, AppConfig.MaxFps, 1);
    private readonly ComboBox _res = Combo();
    private readonly NumericUpDown _offset = Num(-AppConfig.MaxOffsetMs, AppConfig.MaxOffsetMs, 10);
    private readonly CheckBox _cursor = new() { Text = "Fare imlecini göster", AutoSize = true };
    private readonly CheckBox _keepComp = new() { Text = "Akıcı yakalama (fare oynamadığında fps düşmesin)", AutoSize = true };
    private Video.CompositionKeepAlive? _keepAlive;
    private DateTime _lastFpsLog;
    private readonly Label _vram = new() { AutoSize = true, ForeColor = Theme.Muted };
    private readonly Label _monWarn = new() { AutoSize = true, ForeColor = Theme.Warn, MaximumSize = new Size(560, 0) };

    // Sansür
    private readonly ComboBox _censorMode = Combo();
    private readonly TextBox _soundPath = new() { Width = 300 };
    private readonly CheckedListBox _apps = new() { Width = 300, Height = 120, CheckOnClick = true, IntegralHeight = false };
    private readonly Button _appsRefresh = new() { Text = "Yenile", AutoSize = true };
    // Listede şu an görünmese de (uygulama kapalı) hariç tutulmaya devam edenler.
    private readonly HashSet<string> _excludedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly NumericUpDown _beepHz = Num(100, 8000, 100);
    private readonly TrackBar _beepVol = Track(100);
    private readonly NumericUpDown _pad = Num(0, 500, 20);
    private readonly CheckBox _grammar = new() { Text = "Vosk: yalnızca listedeki kelimeleri ara (önerilen)", AutoSize = true };
    private readonly ComboBox _engine = Combo();
    private readonly TextBox _evrenKey = new() { Width = 420, UseSystemPasswordChar = true, PlaceholderText = "EVREN panelindeki API anahtarını yapıştırın" };
    private readonly CheckBox _censorGame = new() { Text = "Hoparlör sesini de sansürle (oyun, Discord, müzik)", AutoSize = true };
    private readonly ComboBox _censorScope = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _logTranscript = new() { Text = "Duyulan konuşmayı Kayıt'a yaz (sorun giderme: kelime neden yakalanmadı?)", AutoSize = true };
    private readonly ComboBox _wModel = Combo();
    private readonly CheckBox _wGpu = new() { Text = "Ekran kartını kullan (NVIDIA, AMD, Intel; Vulkan)", AutoSize = true };
    private readonly Label _wModelLbl = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _wModelBtn = new() { Text = "Whisper modelini indir", AutoSize = true };
    private readonly ProgressBar _wModelBar = new() { Width = 160, Visible = false, Maximum = 100 };

    // Kelimeler
    private readonly TextBox _words = new() { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 11) };
    private readonly TextBox _allow = new() { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 11) };
    private readonly Label _wordsInfo = new() { AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(6, 6, 0, 0) };

    // Kayıt
    private readonly RichTextBox _log = new() { ReadOnly = true, Dock = DockStyle.Fill, Font = Theme.Mono };

    // Genel
    private readonly CheckBox _winStart = new() { Text = "Windows açılınca çalıştır (sistem tepsisinde)", AutoSize = true };
    private readonly CheckBox _autoStart = new() { Text = "Program açılınca sansürü otomatik başlat", AutoSize = true };
    private readonly CheckBox _checkUpdates = new() { Text = "Açılışta yeni sürümü denetle (GitHub)", AutoSize = true };
    private readonly Panel _updateBar = new() { Dock = DockStyle.Top, Height = 58, Visible = false, Padding = new Padding(0, 0, 14, 12) };
    private readonly Label _updateText = new() { AutoSize = true, Font = Theme.Strong, ForeColor = Theme.Text, Location = new Point(16, 13) };
    private readonly RoundButton _updateBtn = new(RoundButton.Style.Primary) { Text = "Güncelle", Size = new Size(120, 34), Anchor = AnchorStyles.Top | AnchorStyles.Right };
    private UpdateCheck.Release? _release;
    private bool _updating, _wizardOpen;
    private readonly CheckBox _homeAfterSave = new() { Text = "Ayarları kaydedince Ana Sayfa'ya dön", AutoSize = true };
    private readonly CheckBox _toTray = new() { Text = "Pencere kapatılınca sistem tepsisinde çalışmaya devam et", AutoSize = true };
    private readonly Label _modelLbl = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _modelBtn = new() { Text = "Modeli indir (~35 MB)", AutoSize = true };
    private readonly ProgressBar _modelBar = new() { Width = 160, Visible = false, Maximum = 100 };
    private readonly Label _cableWarn = new() { AutoSize = true, ForeColor = Theme.Danger, Visible = false, Text = "VB-Audio Virtual Cable bulunamadı. Kurup bilgisayarı yeniden başlatın:" };
    private readonly LinkLabel _cableLink = new() { AutoSize = true, Text = "https://vb-audio.com/Cable/", Visible = false };

    // Sayfalar (sol menü)
    private const string PHome = "Ana Sayfa", PAudio = "Ses", PVideo = "Görüntü", PCensor = "Sansür", PWords = "Yasaklı Kelimeler",
                         PKeys = "Kısayollar", PLog = "Kayıt", PSettings = "Ayarlar";
    private static readonly string[] PageOrder = { PHome, PAudio, PVideo, PCensor, PWords, PKeys, PLog, PSettings };
    private readonly Dictionary<string, Control> _pages = new();
    private readonly Dictionary<string, RoundButton> _nav = new();
    private readonly Panel _pagesHost = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg };
    private string _page = PHome;
    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };

    public MainForm(bool startHidden)
    {
        _startHidden = startHidden;
        Directory.SetCurrentDirectory(_base);
        _cfgPath = Path.Combine(_base, "config.json");
        _firstRun = !File.Exists(_cfgPath);
        var (cfg, warnings) = AppConfig.Load(_cfgPath);
        _cfg = cfg;
        _cfg.ModelPath = Path.Combine(_base, "models", ModelDownloader.ModelName);
        // Klasöre yazılamıyorsa (ör. Program Files) açılışta çökmesin; Kayıt'ta söylenir.
        string? startupWarning = null;
        try { if (!File.Exists(_cfg.WordsFile)) File.WriteAllText(_cfg.WordsFile, WordsTemplate); }
        catch (Exception e) { startupWarning = $"UYARI: Program klasörüne yazılamıyor ({e.Message}). Programı Masaüstü veya Belgeler gibi bir klasöre taşıyın."; }

        SuspendLayout();
        // Boyutlar 96 DPI'ye göre yazıldı; yüksek DPI ekranlarda WinForms orantılı büyütür.
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Jour Censored";
        Icon = Theme.AppIcon(32) ?? Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application;
        ClientSize = new Size(1180, 760);
        MinimumSize = new Size(940, 640);
        Font = Theme.Base;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;

        BuildLayout();
        Theme.Apply(this);
        ResumeLayout(false);
        _status.Set("Durdu", StatusPill.State.Idle);
        // Küçük ekranlarda pencere ekrandan taşmasın.
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        if (Width > wa.Width || Height > wa.Height)
        {
            MinimumSize = new Size(Math.Min(MinimumSize.Width, wa.Width), Math.Min(MinimumSize.Height, wa.Height));
            Size = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));
        }
        StartPosition = FormStartPosition.CenterScreen;
        // CI ekran görüntüsü için: JC_PAGE ortam değişkeni açılış sayfasını seçer.
        var startPage = Environment.GetEnvironmentVariable("JC_PAGE");
        if (startPage is { Length: > 0 } && startPage != "Sihirbaz") ShowPage(startPage);
        // İlk açılışta (ayar dosyası yoktu) kurulum sihirbazı; CI ekran görüntüsü için JC_PAGE=Sihirbaz.
        if ((_firstRun && !_startHidden && string.IsNullOrEmpty(startPage)) || startPage == "Sihirbaz") Shown += (_, _) => BeginInvoke(OpenWizard);
        LoadValues();
        LoadDevices();
        LoadSources();
        LoadWords();
        UpdateModelState();
        UpdateWhisperState();
        UpdateVram();
        SetupTray();
        _poller = new HotkeyPoller((action, pressed) => TryUi(() => OnHotkey(action, pressed)));
        _poller.SetBindings(Bindings(_cfg));
        _muteBtn.Text = MuteText(false);
        foreach (var w in warnings) Log(w);
        if (startupWarning is not null) Log(startupWarning);

        _timer.Tick += (_, _) => Poll();
        // Atama beklerken oyuna geçilirse ilk oyun tuşu kısayol olarak kaydedilmesin.
        Deactivate += (_, _) => _poller?.CancelCapture();
        _timer.Start();
        if (Updater.ConsumeFailure())
            Log("UYARI: Son güncelleme dosyaları kopyalayamadı (antivirüs veya yazma izni). Program eski/karışık sürümde olabilir: " +
                "GitHub'dan zip'i indirip elle çıkarın. Ayrıntı: %TEMP%\\JourCensoredUpdate\\robocopy.log");
        if (_cfg.CheckUpdates) _ = CheckUpdateLater();
        ReportPreviousCrash();
        _ = Handle; // gizli açılışta da BeginInvoke çalışsın
        if (_cfg.AutoStart) BeginInvoke(StartAll);
    }
}
