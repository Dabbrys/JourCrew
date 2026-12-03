using System.Collections.Concurrent;
using System.Diagnostics;
using YayinSansuru.Audio;
using YayinSansuru.Core;
using YayinSansuru.Video;

namespace YayinSansuru.UI;

public sealed class MainForm : Form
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
    };

    private static string HotkeyOf(AppConfig c, string action) => action switch
    {
        "mute" => c.PanicHotkey, "hold_mute" => c.HotkeyHoldMute, "hold_beep" => c.HotkeyHoldBeep,
        "start_stop" => c.HotkeyStartStop, "test_beep" => c.HotkeyTestBeep, "toggle_window" => c.HotkeyToggleWindow,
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
    private readonly ComboBox _qModel = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _qSource = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private bool _syncing;

    // Ana sayfa için toplanan durum
    private int? _asrMs, _asrRecMs;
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
    private readonly NumericUpDown _beepHz = Num(100, 8000, 100);
    private readonly TrackBar _beepVol = Track(100);
    private readonly NumericUpDown _pad = Num(0, 500, 20);
    private readonly CheckBox _grammar = new() { Text = "Vosk: yalnızca listedeki kelimeleri ara (önerilen)", AutoSize = true };
    private readonly ComboBox _engine = Combo();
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

    // ------------------------------------------------------------------ yerleşim
    private static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private static NumericUpDown Num(int min, int max, int inc) => new() { Minimum = min, Maximum = max, Increment = inc, Width = 100 };
    private static TrackBar Track(int max) => new() { Minimum = 0, Maximum = max, TickFrequency = max / 10, Width = 300, AutoSize = false, Height = 30 };
    private static Label SubLabel() => new() { AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 0, 0) };
    private static Label BigLabel(Color c) => new() { AutoSize = true, Font = Theme.Big, ForeColor = c, Text = "—", Margin = new Padding(0, 2, 0, 0) };
    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = Padding.Empty };
    private static Label Heading(string text) => new() { Text = text, AutoSize = true, Font = Theme.H2, Margin = new Padding(0, 0, 0, 10) };

    private static TableLayoutPanel Grid()
    {
        var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoScroll = true, Padding = new Padding(2, 2, 12, 2) };
        g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return g;
    }

    private static void Row(TableLayoutPanel g, string label, Control c, Control? hint = null)
    {
        int r = g.RowCount++;
        g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        g.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Theme.TextSoft, Padding = new Padding(0, 7, 16, 0) }, 0, r);
        c.Margin = new Padding(3, 3, 3, 8);
        if (hint is null)
        {
            g.Controls.Add(c, 1, r);
            g.SetColumnSpan(c, 2);
            return;
        }
        // Açıklama denetimin altına (dar pencerede yanda kelime kelime kırılıyordu).
        var col = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(3, 3, 3, 0),
        };
        col.Controls.Add(c);
        col.Controls.Add(hint);
        g.Controls.Add(col, 1, r);
        g.SetColumnSpan(col, 2);
        c.Margin = Padding.Empty;
        hint.Padding = new Padding(0, 2, 0, 0);
        hint.Margin = new Padding(0, 0, 0, 8);
        hint.Font = Theme.Small;
    }

    /// <summary>Bölüm başlığı satırı (ayar sayfalarında grupları ayırır).</summary>
    private static void Section(TableLayoutPanel g, string title)
    {
        int r = g.RowCount++;
        g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var l = new Label { Text = title, AutoSize = true, Font = Theme.H2, Margin = new Padding(0, r == 0 ? 0 : 14, 0, 8) };
        g.Controls.Add(l, 0, r);
        g.SetColumnSpan(l, 3);
    }

    private static Label Hint(string text) => new() { Text = text, AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(6, 7, 0, 0), MaximumSize = new Size(460, 0) };

    private static Label Pct(TrackBar t)
    {
        var l = Hint("");
        void Upd() => l.Text = $"%{t.Value}";
        t.ValueChanged += (_, _) => Upd();
        Upd();
        return l;
    }

    private static Control Flow(params Control[] cs)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        f.Controls.AddRange(cs);
        return f;
    }

    /// <summary>Üstten alta dizilen, kendi boyunu alan sütun.</summary>
    private static FlowLayoutPanel Stack(params Control[] cs)
    {
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
        f.Controls.AddRange(cs);
        return f;
    }

    /// <summary>Başlık + açıklama + kart içinde içerik.</summary>
    private Control Page(string title, string subtitle, Control body)
    {
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 4, 14, 0), Visible = false };
        var card = new Card { Margin = Padding.Empty };
        card.Controls.Add(body);
        var head = new Panel { Dock = DockStyle.Top, Height = 64 };
        head.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = Theme.Muted, Location = new Point(0, 34) });
        head.Controls.Add(new Label { Text = title, AutoSize = true, Font = Theme.H1, Location = new Point(-2, 0) });
        var gap = new Panel { Dock = DockStyle.Bottom, Height = 14 };
        page.Controls.Add(card);
        page.Controls.Add(head);
        page.Controls.Add(gap);
        return page;
    }

    private void AddPage(string name, Control page)
    {
        _pages[name] = page;
        _pagesHost.Controls.Add(page);
    }

    private void ShowPage(string name)
    {
        if (!_pages.TryGetValue(name, out var target)) return;
        _page = name;
        _pagesHost.SuspendLayout();
        foreach (var (n, p) in _pages) p.Visible = n == name;
        _pagesHost.ResumeLayout();
        foreach (var (n, b) in _nav) b.Selected = n == name;
        // Sayfa açılınca ilk kutu seçili (mavi) görünmesin: odak menü düğmesinde kalsın.
        if (_nav.TryGetValue(name, out var navBtn)) ActiveControl = navBtn;
        if (name == PHome) UpdateDashboard();
    }

    private void BuildLayout()
    {
        // ---- sol menü
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 224, BackColor = Theme.Sidebar, Padding = new Padding(14, 18, 14, 16) };
        sidebar.Paint += (_, e) => { using var p = new Pen(Theme.Border); e.Graphics.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height); };
        var nav = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        foreach (var name in PageOrder)
        {
            var b = new RoundButton(RoundButton.Style.Nav) { Text = name, Width = 195, Height = 40, Margin = new Padding(0, 0, 0, 4), Radius = 9 };
            b.Click += (_, _) => ShowPage(name);
            _nav[name] = b;
            nav.Controls.Add(b);
        }
        var logo = new Panel { Dock = DockStyle.Top, Height = 54 };
        logo.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float k = logo.DeviceDpi / 96f;
            int S(float v) => (int)Math.Round(v * k);
            if (Theme.AppIcon(S(40)) is { } ic) g.DrawIcon(ic, new Rectangle(S(0), S(2), S(40), S(40)));
            TextRenderer.DrawText(g, "Jour Censored", Theme.H2, new Point(S(48), S(2)), Theme.Text);
            TextRenderer.DrawText(g, "sürüm " + (typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? ""), Theme.Small, new Point(S(49), S(24)), Theme.Muted);
        };
        var footer = new Label
        {
            Dock = DockStyle.Bottom, AutoSize = false, Height = 112, Font = Theme.Small, ForeColor = Theme.Muted, BackColor = Theme.Input,
            Padding = new Padding(10, 8, 10, 8),
            Text = $"TikTok LIVE Studio:\nPencere yakalama → \"{DelayedVideo.WindowTitle}\"\nMikrofon → CABLE Output",
        };
        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(logo);
        sidebar.Controls.Add(footer);

        // ---- üst çubuk
        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 76, ColumnCount = 6, RowCount = 1, Padding = new Padding(28, 18, 28, 10) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _startBtn.Margin = Padding.Empty;
        foreach (var b in new[] { _muteBtn, _testBtn, _hideBtn }) { b.Height = 40; b.Margin = new Padding(10, 0, 0, 0); }
        top.Controls.Add(_startBtn, 0, 0);
        top.Controls.Add(_status, 1, 0);
        top.Controls.Add(_muteBtn, 3, 0);
        top.Controls.Add(_testBtn, 4, 0);
        top.Controls.Add(_hideBtn, 5, 0);
        _startBtn.Click += (_, _) => { if (_audio is null && _video is null) StartAll(); else StopAll(); };
        _muteBtn.Click += (_, _) => ToggleMute();
        _testBtn.Click += (_, _) => _audio?.TestBeep();
        _hideBtn.Click += (_, _) => ToggleVideoWindow();

        AddPage(PHome, BuildHome());
        _out.SelectedIndexChanged += (_, _) => UpdateDashboard();
        _wGpu.CheckedChanged += (_, _) => UpdateDashboard();
        _res.SelectedIndexChanged += (_, _) => UpdateDashboard();

        // Ses
        var ses = Grid();
        var refresh = new Button { Text = "Cihazları yenile", AutoSize = true };
        refresh.Click += (_, _) => LoadDevices();
        Section(ses, "Cihazlar");
        Row(ses, "Mikrofon", _mic);
        Row(ses, "Oyun sesi", _game, Hint("oyunu duyduğunuz kulaklık/hoparlör"));
        Row(ses, "Çıkış", _out, Hint("CABLE Input olmalı"));
        Row(ses, "", refresh);
        Section(ses, "Gecikme ve seviye");
        Row(ses, "Gecikme (ms)", _delay, Hint("kelimenin tanınması için ses ve görüntü bu kadar bekletilir"));
        Row(ses, "", _gameOn);
        Row(ses, "Mikrofon seviyesi", _micVol, Pct(_micVol));
        Row(ses, "Oyun sesi seviyesi", _gameVol, Pct(_gameVol));
        AddPage(PAudio, Page(PAudio, "Mikrofon, oyun sesi ve yayına giden çıkış", ses));

        // Görüntü
        var gor = Grid();
        var refreshSrc = new Button { Text = "Yenile", AutoSize = true };
        refreshSrc.Click += (_, _) => LoadSources();
        _res.Items.AddRange(new object[] { "1080p (1920x1080)", "720p (1280x720)", "Kaynak boyutu" });
        Section(gor, "Kaynak");
        Row(gor, "Kaynak", _source, refreshSrc);
        Row(gor, "", _monWarn);
        Section(gor, "Kalite");
        Row(gor, "FPS", _fps, Hint($"{AppConfig.MinFps}–{AppConfig.MaxFps}; yüksek FPS daha akıcı ama daha çok ekran kartı belleği ister"));
        Row(gor, "Çözünürlük", _res);
        Row(gor, "Görüntü ince ayarı (ms)", _offset, Hint("ses görüntüden önce geliyorsa azaltın, sonra geliyorsa artırın"));
        Row(gor, "", _cursor);
        Row(gor, "", _keepComp, Hint("Oyun ekranı kaplayınca Windows ekranı çizmeyi bırakır; görüntü yalnız fare oynayınca akar. " +
                                     "Bu seçenek her monitörün köşesine görünmez 1 piksel koyup Windows'u çizmeye zorlar."));
        Row(gor, "", _vram);
        Row(gor, "", Hint($"TikTok LIVE Studio: Kaynak ekle → Pencere yakalama → \"{DelayedVideo.WindowTitle}\".\n" +
                          "Oyunu \"kenarlıksız pencere\" modunda çalıştırın; tam ekran (exclusive) oyunlar yakalanamayabilir."));
        _source.SelectedIndexChanged += (_, _) => OnSourceChanged();
        _fps.ValueChanged += (_, _) => UpdateVram();
        _res.SelectedIndexChanged += (_, _) => UpdateVram();
        _delay.ValueChanged += (_, _) => UpdateVram();
        AddPage(PVideo, Page(PVideo, "Yayına gecikmeli giden oyun görüntüsü", gor));

        // Sansür
        var san = Grid();
        _censorMode.Items.AddRange(new object[] { "Bip", "Sessizlik", "Ses dosyası (WAV)" });
        _censorMode.Width = 220;
        var browse = new Button { Text = "Gözat…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "WAV dosyası (*.wav)|*.wav", Title = "Sansür sesi seç" };
            if (d.ShowDialog(this) == DialogResult.OK) { _soundPath.Text = d.FileName; _censorMode.SelectedIndex = 2; }
        };
        _engine.Items.AddRange(new object[] { "Whisper (önerilen; küfürleri tanır)", "Vosk (hafif; küfürlerin çoğunu bilmez)" });
        _wModel.Items.AddRange(AppConfig.WhisperModels.Select(WhisperModels.Label).Cast<object>().ToArray());
        Section(san, "Konuşma tanıma");
        Row(san, "Tanıma motoru", _engine);
        Row(san, "Whisper modeli", _wModel);
        Row(san, "", _wGpu);
        Row(san, "", _logTranscript);
        Row(san, "", Flow(_wModelLbl, _wModelBtn, _wModelBar));
        Row(san, "", Hint("Whisper için gecikme (Ses sayfası) en az 2000 ms, ekran kartı yoksa 3000 ms önerilir.\n" +
                          "Program başlayınca ölçtüğü hıza göre önerilen gecikmeyi Ana Sayfa'da gösterir."));
        _engine.SelectedIndexChanged += (_, _) => UpdateWhisperState();
        _wModel.SelectedIndexChanged += (_, _) => UpdateWhisperState();
        _wModelBtn.Click += async (_, _) => await DownloadWhisperModel();
        Section(san, "Sansür sesi");
        Row(san, "Sansür sesi", _censorMode);
        Row(san, "Ses dosyası", Flow(_soundPath, browse));
        Row(san, "Bip tonu (Hz)", _beepHz);
        Row(san, "Sansür sesi seviyesi", _beepVol, Pct(_beepVol));
        Row(san, "Pay (ms)", _pad, Hint("kelimenin önüne/arkasına eklenir"));
        Row(san, "", _grammar);
        AddPage(PCensor, Page(PCensor, "Konuşma tanıma motoru ve sansür sesi", san));

        // Kelimeler
        var kel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        kel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // Solda yasaklı, sağda izin verilen kelimeler.
        var lists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        lists.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lists.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        lists.Controls.Add(new Label { Text = "Yasaklı (bip yapılır)", AutoSize = true, Font = Theme.Strong, Margin = new Padding(0, 0, 0, 6) }, 0, 0);
        lists.Controls.Add(new Label { Text = "İzin verilen (bip yapılmaz)", AutoSize = true, Font = Theme.Strong, Margin = new Padding(10, 0, 0, 6) }, 1, 0);
        _words.Margin = new Padding(0);
        _allow.Margin = new Padding(10, 0, 0, 0);
        lists.Controls.Add(_words, 0, 1);
        lists.Controls.Add(_allow, 1, 1);
        kel.Controls.Add(lists, 0, 0);
        var saveW = new Button { Text = "Kaydet", AutoSize = true };
        var checkW = new Button { Text = "Model sözlüğünde kontrol et", AutoSize = true };
        var addDefault = new Button { Text = "Hazır Türkçe küfür listesini ekle", AutoSize = true };
        addDefault.Click += (_, _) => AddDefaultProfanity();
        saveW.Click += (_, _) => SaveWords();
        checkW.Click += (_, _) => CheckWords();
        _words.TextChanged += (_, _) => CountWords();
        _allow.TextChanged += (_, _) => CountWords();
        var wordsBar = Flow(saveW, addDefault, checkW, _wordsInfo);
        wordsBar.Margin = new Padding(0, 10, 0, 0);
        kel.Controls.Add(wordsBar, 0, 1);
        AddPage(PWords, Page(PWords, "Her satıra bir kelime; ekli halleri için kökün sonuna * koyun (ör. kelime*). Masum kelimeleri (götür*, ama) sağa yazın.", kel));

        // Kısayollar
        var keys = Grid();
        Section(keys, "Kısayollar");
        foreach (var (action, label) in HotkeyActions)
        {
            var box = new TextBox { Width = 200, ReadOnly = true };
            var assign = new Button { Text = "Ata", AutoSize = true };
            var clear = new Button { Text = "Temizle", AutoSize = true };
            assign.Click += (_, _) => CaptureHotkey(box);
            clear.Click += (_, _) => { _poller?.CancelCapture(); box.Text = ""; box.Tag = ""; };
            _hkBoxes[action] = box;
            Row(keys, label, Flow(box, assign, clear));
        }
        Row(keys, "", Hint("Ata'ya basıp tuşa veya kombinasyona basın (Ctrl/Alt/Shift, fare yan tuşları dahil; Esc: iptal).\n" +
                           "Kısayollar oyun açıkken de çalışır ve tuşu oyundan almaz."));
        AddPage(PKeys, Page(PKeys, "Oyun açıkken de çalışan tuşlar", keys));

        // Kayıt
        var logBody = new Panel { Dock = DockStyle.Fill };
        var clearLog = new Button { Text = "Kaydı temizle", AutoSize = true, Dock = DockStyle.Right };
        clearLog.Click += (_, _) => _log.Clear();
        var logBar = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 10, 0, 0) };
        var copyLog = new Button { Text = "Kaydı kopyala", AutoSize = true, Dock = DockStyle.Right };
        copyLog.Click += (_, _) =>
        {
            // Sorun bildirmek için: kayıt + sürüm + Windows bilgisi panoya.
            var text = $"Jour Censored {typeof(MainForm).Assembly.GetName().Version?.ToString(3)} · {Environment.OSVersion.VersionString}\r\n{_log.Text}";
            try { Clipboard.SetText(text); if (_audio is null) _status.Set("Kayıt panoya kopyalandı", StatusPill.State.Idle); }
            catch (Exception ex) { Log($"UYARI: Panoya kopyalanamadı: {ex.Message}"); }
        };
        var openLogs = new Button { Text = "Kayıt klasörünü aç", AutoSize = true, Dock = DockStyle.Right };
        openLogs.Click += (_, _) =>
        {
            // Önceki oturumların kaydı ve çökme dosyaları (cokme-*.txt) burada.
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(CrashGuard.LogDir) { UseShellExecute = true }); }
            catch (Exception ex) { Log($"UYARI: Klasör açılamadı: {ex.Message}"); }
        };
        logBar.Controls.Add(clearLog);
        logBar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        logBar.Controls.Add(copyLog);
        logBar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        logBar.Controls.Add(openLogs);
        logBody.Controls.Add(_log);
        logBody.Controls.Add(logBar);
        AddPage(PLog, Page(PLog, "Programın yaptığı her şey; [BİP] satırları sansürlenen kelimeler", logBody));

        // Ayarlar
        var gen = Grid();
        var wizBtn = new Button { Text = "Kurulum sihirbazını aç", AutoSize = true };
        wizBtn.Click += (_, _) => OpenWizard();
        Section(gen, "Kurulum");
        Row(gen, "", wizBtn);
        Section(gen, "Başlangıç");
        Row(gen, "", _winStart);
        Row(gen, "", _autoStart);
        Row(gen, "", _toTray);
        Row(gen, "", _checkUpdates);
        Section(gen, "Vosk (eski, hafif motor)");
        Row(gen, "Konuşma modeli", Flow(_modelLbl, _modelBtn, _modelBar));
        Row(gen, "", _cableWarn);
        Row(gen, "", _cableLink);
        _modelBtn.Click += async (_, _) => await DownloadModel();
        _cableLink.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(_cableLink.Text) { UseShellExecute = true });
        AddPage(PSettings, Page(PSettings, "Program açılışı ve diğer ayarlar", gen));

        // ---- alt çubuk
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(28, 6, 28, 12), FlowDirection = FlowDirection.RightToLeft };
        var save = new RoundButton(RoundButton.Style.Secondary) { Text = "Ayarları kaydet", AutoSize = true, Margin = Padding.Empty };
        save.Click += (_, _) => SaveSettings(showStatus: true);
        bottom.Controls.Add(save);

        var main = new Panel { Dock = DockStyle.Fill };
        main.Controls.Add(_pagesHost);
        main.Controls.Add(bottom);
        main.Controls.Add(top);
        Controls.Add(main);
        Controls.Add(sidebar);
        ShowPage(PHome);
    }

    private Control BuildHome()
    {
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 4, 14, 0), Visible = false };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // canlı durum kartları
        var stats = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < 4; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        Card StatCard(params Control[] cs) { var c = new Card(); c.Controls.Add(Stack(cs)); return c; }
        var micCard = StatCard(Caption("Mikrofon"), _statMic, _statMicSub);
        micCard.Resize += (_, _) => _statMic.Width = Math.Max(40, micCard.ClientSize.Width - micCard.Padding.Horizontal - 2);
        stats.Controls.Add(micCard, 0, 0);
        stats.Controls.Add(StatCard(Caption("Bu yayında bip"), _statBeeps, _statBeepSub), 1, 0);
        stats.Controls.Add(StatCard(Caption("Yayına giden görüntü"), _statFps, _statFpsSub), 2, 0);
        stats.Controls.Add(StatCard(Caption("Tanıma hızı"), _statAsr, _statAsrSub), 3, 0);

        // hazırlık / hızlı ayarlar / son olaylar
        var lower = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < 3; i++) lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));

        var checkCard = new Card();
        checkCard.Controls.Add(_checklist);
        var wizLink = new LinkLabel { Text = "Kurulum sihirbazı", AutoSize = true, Dock = DockStyle.Right, Font = Theme.Small, Padding = new Padding(0, 4, 0, 0) };
        wizLink.LinkClicked += (_, _) => OpenWizard();
        var checkHead = new Panel { Dock = DockStyle.Top, Height = 38 };
        checkHead.Controls.Add(Heading("Hazırlık"));
        checkHead.Controls.Add(wizLink);
        checkCard.Controls.Add(checkHead);
        _checklist.ItemClicked += ShowPage;

        var quick = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true };
        quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Label QLabel(string t) => new() { Text = t, AutoSize = true, ForeColor = Theme.TextSoft, Margin = new Padding(0, 8, 0, 3) };
        var delayHead = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, Height = 26, Margin = Padding.Empty };
        delayHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        delayHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var dl = QLabel("Gecikme");
        dl.Margin = new Padding(0, 4, 0, 0);
        delayHead.Controls.Add(dl, 0, 0);
        delayHead.Controls.Add(_qDelayVal, 1, 0);
        var segs = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, Height = 38, Margin = Padding.Empty };
        for (int i = 0; i < 3; i++)
        {
            segs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            int idx = i;
            var b = _qSounds[i];
            b.Dock = DockStyle.Fill;
            b.Height = 36;
            b.Radius = 9;
            b.Margin = new Padding(i == 0 ? 0 : 3, 0, i == 2 ? 0 : 3, 0);
            b.Click += (_, _) => _censorMode.SelectedIndex = idx;
            segs.Controls.Add(b, i, 0);
        }
        var qHint = new Label { AutoSize = true, Font = Theme.Small, ForeColor = Theme.Faint, Margin = new Padding(0, 12, 0, 0), MaximumSize = new Size(320, 0),
            Text = "Kaynak hemen değişir; diğerleri bir sonraki Başlat'ta etkinleşir." };
        foreach (var c in new Control[] { Heading("Hızlı ayarlar"), delayHead, _qDelay, QLabel("Sansür sesi"), segs,
                                          QLabel("Whisper modeli"), _qModel, QLabel("Görüntü kaynağı"), _qSource, qHint })
        {
            quick.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (c.Dock == DockStyle.Top) { c.Dock = DockStyle.Fill; }
            quick.Controls.Add(c);
        }
        var quickCard = new Card();
        quickCard.Controls.Add(quick);
        WireQuickSettings();

        var evCard = new Card();
        var allLog = new LinkLabel { Text = "Tüm kayıt", AutoSize = true, Dock = DockStyle.Right, Font = Theme.Small, Padding = new Padding(0, 4, 0, 0) };
        allLog.LinkClicked += (_, _) => ShowPage(PLog);
        var evHead = new Panel { Dock = DockStyle.Top, Height = 38 };
        evHead.Controls.Add(Heading("Son olaylar"));
        evHead.Controls.Add(allLog);
        evCard.Controls.Add(_events);
        evCard.Controls.Add(evHead);

        lower.Controls.Add(checkCard, 0, 0);
        lower.Controls.Add(quickCard, 1, 0);
        lower.Controls.Add(evCard, 2, 0);

        grid.Controls.Add(stats, 0, 0);
        grid.Controls.Add(lower, 0, 1);
        var head = new Panel { Dock = DockStyle.Top, Height = 64 };
        head.Controls.Add(new Label { Text = "Yayın durumu, hazırlık ve son sansürler", AutoSize = true, ForeColor = Theme.Muted, Location = new Point(0, 34) });
        head.Controls.Add(new Label { Text = PHome, AutoSize = true, Font = Theme.H1, Location = new Point(-2, 0) });
        // Yeni sürüm şeridi (başlığın altında; yalnız güncelleme varsa görünür).
        var bar = new Card { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0) };
        bar.Controls.Add(_updateText);
        bar.Controls.Add(_updateBtn);
        bar.Resize += (_, _) => _updateBtn.Location = new Point(bar.ClientSize.Width - _updateBtn.Width - 12, (bar.ClientSize.Height - _updateBtn.Height) / 2);
        _updateBar.Controls.Add(bar);
        _updateBtn.Click += async (_, _) => await InstallUpdate();
        page.Controls.Add(grid);
        page.Controls.Add(_updateBar);
        page.Controls.Add(head);
        return page;
    }

    /// <summary>Ana sayfadaki hızlı ayarları asıl ayar denetimleriyle iki yönlü eşle.</summary>
    private void WireQuickSettings()
    {
        _qDelay.Scroll += (_, _) => { if (!_syncing) _delay.Value = Clamp(_delay, _qDelay.Value * 100); };
        _delay.ValueChanged += (_, _) =>
        {
            _syncing = true;
            _qDelay.Value = Math.Clamp((int)Math.Round(_delay.Value / 100m), _qDelay.Minimum, _qDelay.Maximum);
            _syncing = false;
            _qDelayVal.Text = $"{_delay.Value:0} ms";
            UpdateDashboard();
        };
        _censorMode.SelectedIndexChanged += (_, _) =>
        {
            for (int i = 0; i < _qSounds.Length; i++) _qSounds[i].Selected = i == _censorMode.SelectedIndex;
        };
        _qModel.Items.AddRange(AppConfig.WhisperModels.Select(WhisperModels.Label).Cast<object>().ToArray());
        _qModel.SelectedIndexChanged += (_, _) => { if (!_syncing && _qModel.SelectedIndex >= 0) _wModel.SelectedIndex = _qModel.SelectedIndex; };
        _wModel.SelectedIndexChanged += (_, _) => { _syncing = true; _qModel.SelectedIndex = _wModel.SelectedIndex; _syncing = false; };
        _qSource.SelectedIndexChanged += (_, _) => { if (!_syncing && _qSource.SelectedIndex >= 0) _source.SelectedIndex = _qSource.SelectedIndex; };
        _source.SelectedIndexChanged += (_, _) => SyncQuickSource();
    }

    /// <summary>Kaynak listesi yenilenince veya seçim değişince hızlı ayardaki kopyayı güncelle.</summary>
    private void SyncQuickSource()
    {
        _syncing = true;
        try
        {
            if (_qSource.Items.Count != _source.Items.Count ||
                !_qSource.Items.Cast<object>().SequenceEqual(_source.Items.Cast<object>()))
            {
                _qSource.BeginUpdate();
                _qSource.Items.Clear();
                _qSource.Items.AddRange(_source.Items.Cast<object>().ToArray());
                _qSource.EndUpdate();
            }
            _qSource.SelectedIndex = _source.SelectedIndex;
        }
        finally { _syncing = false; }
        UpdateDashboard();
    }

    // ------------------------------------------------------------------ değerler
    private static decimal Clamp(NumericUpDown n, double v) => Math.Clamp((decimal)v, n.Minimum, n.Maximum);

    private void LoadValues()
    {
        _delay.Value = Clamp(_delay, _cfg.DelayMs);
        _gameOn.Checked = _cfg.GameAudio;
        _micVol.Value = (int)Math.Round(_cfg.MicVolume * 100);
        _gameVol.Value = (int)Math.Round(_cfg.GameVolume * 100);
        _fps.Value = Clamp(_fps, _cfg.Fps);
        _res.SelectedIndex = _cfg.VideoResolution switch { "720p" => 1, "source" => 2, _ => 0 };
        _offset.Value = Clamp(_offset, _cfg.VideoOffsetMs);
        _cursor.Checked = _cfg.ShowCursor;
        _keepComp.Checked = _cfg.KeepComposition;
        _censorMode.SelectedIndex = _cfg.CensorMode switch { "silence" => 1, "sound" => 2, _ => 0 };
        _soundPath.Text = _cfg.CensorSound;
        _beepHz.Value = Clamp(_beepHz, _cfg.BeepHz);
        _beepVol.Value = (int)Math.Round(_cfg.BeepVolume * 100);
        _pad.Value = Clamp(_pad, _cfg.PadMs);
        _grammar.Checked = _cfg.GrammarMode;
        _engine.SelectedIndex = _cfg.AsrEngine == "vosk" ? 1 : 0;
        _wModel.SelectedIndex = Math.Max(0, Array.IndexOf(AppConfig.WhisperModels, _cfg.WhisperModel));
        _wGpu.Checked = _cfg.WhisperGpu;
        _logTranscript.Checked = _cfg.LogTranscript;
        foreach (var (action, _) in HotkeyActions)
        {
            var key = HotkeyOf(_cfg, action);
            _hkBoxes[action].Text = DisplayKey(key);
            _hkBoxes[action].Tag = key;
        }
        _autoStart.Checked = _cfg.AutoStart;
        _toTray.Checked = _cfg.CloseToTray;
        _checkUpdates.Checked = _cfg.CheckUpdates;
        try { _winStart.Checked = AutoStart.IsEnabled(); } catch { _winStart.Enabled = false; }
    }

    private AppConfig Collect()
    {
        var c = _cfg.Clone();
        string Dev(ComboBox cb) => cb.SelectedItem is string s && s != DefaultLabel ? s : "";
        c.MicDevice = Dev(_mic);
        c.GameDevice = Dev(_game);
        c.OutputDevice = _out.SelectedItem as string ?? c.OutputDevice;
        c.DelayMs = (int)_delay.Value;
        c.GameAudio = _gameOn.Checked;
        c.MicVolume = _micVol.Value / 100.0;
        c.GameVolume = _gameVol.Value / 100.0;
        c.CaptureTarget = _source.SelectedIndex >= 0 ? _sourceValues[_source.SelectedIndex] : "";
        c.Fps = (int)_fps.Value;
        c.VideoResolution = _res.SelectedIndex switch { 1 => "720p", 2 => "source", _ => "1080p" };
        c.VideoOffsetMs = (int)_offset.Value;
        c.ShowCursor = _cursor.Checked;
        c.KeepComposition = _keepComp.Checked;
        c.CensorMode = _censorMode.SelectedIndex switch { 1 => "silence", 2 => "sound", _ => "beep" };
        c.CensorSound = _soundPath.Text.Trim();
        c.BeepHz = (double)_beepHz.Value;
        c.BeepVolume = _beepVol.Value / 100.0;
        c.PadMs = (double)_pad.Value;
        c.GrammarMode = _grammar.Checked;
        c.AsrEngine = SelectedEngine;
        c.WhisperModel = SelectedWhisperModel;
        c.WhisperGpu = _wGpu.Checked;
        c.LogTranscript = _logTranscript.Checked;
        foreach (var (action, _) in HotkeyActions) SetHotkey(c, action, (_hkBoxes[action].Tag as string ?? "").Trim());
        c.AutoStart = _autoStart.Checked;
        c.CloseToTray = _toTray.Checked;
        c.CheckUpdates = _checkUpdates.Checked;
        c.Clamp();
        return c;
    }

    private bool SaveSettings(bool showStatus, bool quiet = false)
    {
        var c = Collect();
        foreach (var (action, label) in HotkeyActions)
        {
            var key = HotkeyOf(c, action);
            if (key.Length > 0 && !HotkeyParser.TryParse(key, out _, out _))
            {
                Warn("Ayarlar", $"Kısayol geçersiz ({label}): {key}", quiet, PKeys);
                return false;
            }
        }
        var dup = HotkeyMatcher.Duplicates(HotkeyActions.Select(a => HotkeyOf(c, a.Action)));
        if (dup.Count > 0)
        {
            Warn("Ayarlar", $"Aynı kısayol birden çok işleve atanmış: {string.Join(", ", dup)}", quiet, PKeys);
            return false;
        }
        if (c.CensorMode == "sound" && !File.Exists(c.CensorSound))
        {
            Warn("Ayarlar", "Sansür ses dosyası bulunamadı. Gözat… ile bir WAV dosyası seçin.", quiet, PCensor);
            return false;
        }
        if (_video?.WindowLocation is Point p) { c.VideoWindowX = p.X; c.VideoWindowY = p.Y; }
        _cfg = c;
        _cfg.Save(_cfgPath);
        try { if (_winStart.Enabled && _winStart.Checked != AutoStart.IsEnabled()) AutoStart.Set(_winStart.Checked); }
        catch (Exception e) { Log($"UYARI: Otomatik başlatma ayarlanamadı: {e.Message}"); }
        _poller?.SetBindings(Bindings(_cfg));
        _muteBtn.Text = MuteText(_audio?.Muted == true);
        if (showStatus)
        {
            if (_audio is null) _status.Set("Ayarlar kaydedildi", StatusPill.State.Idle);
            else Log("Ayarlar kaydedildi. Etkin olması için Durdur → Başlat yapın.");
        }
        return true;
    }

    private void LoadDevices()
    {
        List<string> mics, spks;
        try { (mics, spks) = (Devices.Microphones(), Devices.Speakers()); }
        catch (Exception e) { Log($"Cihazlar okunamadı: {e.Message}"); (mics, spks) = (new(), new()); }

        void Fill(ComboBox cb, IEnumerable<string> items, string wanted, string fallback)
        {
            cb.Items.Clear();
            cb.Items.AddRange(items.Cast<object>().ToArray());
            var match = cb.Items.Cast<string>().FirstOrDefault(v => wanted.Length > 0 && v.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            cb.SelectedItem = match ?? fallback;
            if (cb.SelectedIndex < 0 && cb.Items.Count > 0) cb.SelectedIndex = 0;
        }

        Fill(_mic, mics.Prepend(DefaultLabel), _cfg.MicDevice, DefaultLabel);
        Fill(_game, spks.Prepend(DefaultLabel), _cfg.GameDevice, DefaultLabel);
        var cable = spks.FirstOrDefault(s => s.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase)) ?? spks.FirstOrDefault() ?? "";
        Fill(_out, spks, _cfg.OutputDevice, cable);
        bool hasCable = spks.Any(s => s.Contains("cable", StringComparison.OrdinalIgnoreCase));
        _cableWarn.Visible = _cableLink.Visible = !hasCable;
        _hasCable = hasCable;
        UpdateDashboard();
        if (!hasCable) Log("UYARI: VB-Audio Virtual Cable bulunamadı. Genel sekmesindeki bağlantıdan kurun.");
    }

    private bool _loadingSources;

    private void LoadSources()
    {
        _loadingSources = true;
        try { FillSources(); }
        finally { _loadingSources = false; }
    }

    /// <summary>Yayın sürerken kaynak seçimi değişince hemen uygula (Durdur → Başlat gerekmez).</summary>
    private void OnSourceChanged()
    {
        UpdateMonitorWarning();
        if (_loadingSources || _video is not { Running: true } video || _source.SelectedIndex < 0) return;
        var target = _sourceValues[_source.SelectedIndex];
        if (target == _cfg.CaptureTarget) return;
        try
        {
            video.ChangeSource(target);
            _cfg.CaptureTarget = target;
            _cfg.Save(_cfgPath);
        }
        catch (Exception e)
        {
            Log($"HATA: Kaynak değiştirilemedi, önceki kaynak sürüyor: {e.Message}");
        }
    }

    private void FillSources()
    {
        string current = _source.SelectedIndex >= 0 ? _sourceValues[_source.SelectedIndex] : _cfg.CaptureTarget;
        // Eski "Oyun yakalama" seçimi artık aynı ekranın Windows ekran yakalaması.
        if (current.StartsWith("game:", StringComparison.Ordinal)) current = "monitor:" + current["game:".Length..];
        _source.Items.Clear();
        _sourceValues.Clear();
        try
        {
            foreach (var (title, _) in CaptureTargets.Windows().OrderBy(w => w.Title, StringComparer.CurrentCultureIgnoreCase))
            {
                _source.Items.Add("Pencere: " + title);
                _sourceValues.Add("window:" + title);
            }
            var mons = CaptureTargets.Monitors();
            for (int i = 0; i < mons.Count; i++)
            {
                var name = mons[i].Name;
                _source.Items.Add($"Ekranın tamamı {i + 1} — tam ekran oyunlar dahil ({name.TrimStart('\\', '.')})");
                _sourceValues.Add($"monitor:{name}");
            }
        }
        catch (Exception e) { Log($"Pencereler okunamadı: {e.Message}"); }

        int idx = _sourceValues.IndexOf(current);
        foreach (var prefix in new[] { "monitor:" })
        {
            if (idx >= 0 || !current.StartsWith(prefix, StringComparison.Ordinal)) continue;
            // Eski biçim ("monitor:0") veya ad değişmiş: aynı ekranı bul.
            var names = _sourceValues.Where(v => v.StartsWith(prefix, StringComparison.Ordinal))
                                     .Select(v => v[prefix.Length..]).ToList();
            int m = MonitorTarget.Resolve(names, current[prefix.Length..]);
            if (m >= 0) idx = _sourceValues.IndexOf(prefix + names[m]);
        }
        if (idx < 0 && current.StartsWith("window:", StringComparison.Ordinal))
        {
            var part = current["window:".Length..];
            idx = _sourceValues.FindIndex(v => v.StartsWith("window:", StringComparison.Ordinal) && v.Contains(part, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                // Seçili oyun şu an kapalı: seçimi kaybetme.
                _source.Items.Insert(0, $"Pencere: {part} (şu an kapalı)");
                _sourceValues.Insert(0, current);
                idx = 0;
            }
        }
        _source.SelectedIndex = idx;
        UpdateMonitorWarning();
        SyncQuickSource();
    }

    private void UpdateMonitorWarning()
    {
        var v = _source.SelectedIndex >= 0 ? _sourceValues[_source.SelectedIndex] : "";
        bool mon = v.StartsWith("monitor:", StringComparison.Ordinal) || v.StartsWith("game:", StringComparison.Ordinal);
        _monWarn.Text = mon
            ? $"Ekran yakalanıyor: \"{DelayedVideo.WindowTitle}\" penceresini GİZLEYİN (üst çubuk/kısayol) ya da başka monitöre koyun; " +
              "yoksa görüntü kendini tekrar tekrar yakalar (sonsuz ayna)."
            : "";
    }

    private void UpdateVram()
    {
        // Ses tamponu kaymayı düzeltirken gecikme drift toleransı kadar uzayabilir; halka buna göre.
        int fps = (int)_fps.Value, delay = (int)_delay.Value + _cfg.DriftToleranceMs;
        var (w, h) = _res.SelectedIndex == 1 ? (1280, 720) : (1920, 1080);
        double mb = FrameSchedule.VramBytes(w, h, fps, delay) / 1048576.0;
        _vram.Text = $"Tahmini ekran kartı belleği: ~{mb:0} MB ({FrameSchedule.Capacity(fps, delay)} kare)" +
                     (_res.SelectedIndex == 2 ? " — kaynak boyutuna göre değişir" : "");
    }

    // ------------------------------------------------------------------ kelimeler
    private void LoadWords()
    {
        _words.Text = File.ReadAllText(_cfg.WordsFile).Replace("\r\n", "\n").Replace("\n", "\r\n");
        _allow.Text = File.Exists(_cfg.AllowFile)
            ? File.ReadAllText(_cfg.AllowFile).Replace("\r\n", "\n").Replace("\n", "\r\n")
            : "# Buraya yazılan kelimeler yasaklı listeye takılsa da bip'lenmez.\r\n# Ör. götür*  (göt* yasakken götürmek serbest)\r\n";
        CountWords();
    }

    private void SaveWords()
    {
        File.WriteAllText(_cfg.WordsFile, _words.Text);
        File.WriteAllText(_cfg.AllowFile, _allow.Text);
        CountWords();
        if (_audio is not null) _wordsInfo.Text += " — etkin olması için Durdur → Başlat yapın.";
    }

    private void CountWords()
    {
        var list = new WordList(_words.Lines, _allow.Lines);
        _wordCount = list.Count;
        _wordsInfo.Text = $"{_wordCount} yasaklı, {list.AllowCount} izinli kayıt";
        if (_page == PHome) UpdateDashboard();
    }

    private void CheckWords()
    {
        if (SelectedEngine == "whisper")
        {
            MessageBox.Show(this, "Whisper'ın sözlüğü sınırlı değil; listedeki bütün kelimeler tanınabilir.\n\n" +
                                  "Bu kontrol yalnızca Vosk motoru içindir.", "Kontrol");
            return;
        }
        SaveWords();
        var vocab = WordList.LoadModelVocab(_cfg.ModelPath);
        if (vocab is null)
        {
            MessageBox.Show(this, "Önce Genel sekmesinden modeli indirin.", "Kontrol");
            return;
        }
        var (words, missing) = WordList.FromFile(_cfg.WordsFile).Grammar(vocab);
        var msg = $"Aranacak kelime biçimi: {words.Count}\n\n" + (missing.Count > 0
            ? "Modelin sözlüğünde OLMAYANLAR (tanınamaz):\n" + string.Join("\n", missing)
            : "Bütün kelimeler modelin sözlüğünde var.");
        MessageBox.Show(this, msg, "Kontrol");
    }

    // ------------------------------------------------------------------ Whisper
    private string SelectedEngine => _engine.SelectedIndex == 1 ? "vosk" : "whisper";
    private string SelectedWhisperModel => AppConfig.WhisperModels[Math.Max(0, _wModel.SelectedIndex)];

    private void UpdateWhisperState()
    {
        bool whisper = SelectedEngine == "whisper";
        _wModel.Enabled = _wGpu.Enabled = _logTranscript.Enabled = whisper;
        _grammar.Enabled = !whisper;
        bool ready = WhisperModels.IsDownloaded(_base, SelectedWhisperModel);
        _wModelLbl.Text = ready ? "Whisper modeli: hazır ✓" : "Whisper modeli: indirilmedi";
        _wModelLbl.ForeColor = ready ? Theme.Ok : Theme.Danger;
        _wModelBtn.Visible = whisper && !ready;
        UpdateDashboard();
    }

    private async Task DownloadWhisperModel()
    {
        var model = SelectedWhisperModel;
        _wModelBtn.Enabled = _wModel.Enabled = _engine.Enabled = false;
        _wModelBar.Visible = true;
        try
        {
            await WhisperModels.DownloadAsync(_base, model, new Progress<double>(p => _wModelBar.Value = (int)(p * 100)), CancellationToken.None);
            Log($"Whisper modeli indirildi: {WhisperModels.FileName(model)}");
        }
        catch (Exception e)
        {
            MessageBox.Show(this, $"{e.Message}\n\nİnternet bağlantınızı ve antivirüsünüzü kontrol edip tekrar deneyin.",
                            "İndirme hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        _wModelBar.Visible = false;
        _wModelBtn.Enabled = _engine.Enabled = true;
        UpdateWhisperState();
    }

    private void AddDefaultProfanity()
    {
        _words.Text = DefaultProfanity.MergeInto(_words.Text, out int added);
        SaveWords();
        _wordsInfo.Text = added > 0 ? $"{added} kelime eklendi — {_wordsInfo.Text}" : "Hazır listedeki kelimelerin hepsi zaten var.";
    }

    // ------------------------------------------------------------------ model
    private bool ModelReady => ModelFiles.LooksValid(_cfg.ModelPath);

    private void UpdateModelState()
    {
        _modelLbl.Text = ModelReady ? "Vosk Türkçe modeli: hazır ✓" : "Vosk Türkçe modeli: indirilmedi (yalnızca Vosk motoru için)";
        _modelLbl.ForeColor = ModelReady ? Theme.Ok : Theme.Danger;
        _modelBtn.Visible = !ModelReady;
        UpdateDashboard();
    }

    private async Task DownloadModel()
    {
        _modelBtn.Enabled = false;
        _modelBar.Visible = true;
        try
        {
            await ModelDownloader.DownloadAsync(Path.Combine(_base, "models"),
                new Progress<double>(p => _modelBar.Value = (int)(p * 100)), CancellationToken.None);
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, "İndirme hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        _modelBar.Visible = false;
        _modelBtn.Enabled = true;
        UpdateModelState();
    }

    // ------------------------------------------------------------------ çalıştır
    /// <summary>
    /// Uyarı: normalde pencere + mesaj kutusu; <paramref name="quiet"/> ise (kısayolla, oyun açıkken)
    /// yalnız kayıt ve tepsi balonu — oyundan odak çalınmasın.
    /// </summary>
    private void Warn(string title, string msg, bool quiet, string? page = null)
    {
        if (quiet)
        {
            Log($"UYARI: {title}: {msg}");
            _tray.ShowBalloonTip(3000, "Jour Censored — " + title, msg, ToolTipIcon.Warning);
            return;
        }
        ShowNormal();
        if (page is not null) ShowPage(page);
        MessageBox.Show(this, msg, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void StartAll() => StartAll(quiet: false);

    private void StartAll(bool quiet)
    {
        if (_audio is not null || _video is not null || _starting) return;
        // Güncelleme inerken (program birazdan kapanacak) veya sihirbaz açıkken başlatma.
        if (_updating || _wizardOpen) return;
        if (SelectedEngine == "whisper" && !WhisperModels.IsDownloaded(_base, SelectedWhisperModel))
        {
            Warn("Model yok", "Önce Sansür sayfasından Whisper modelini indirin.", quiet, PCensor);
            return;
        }
        if (SelectedEngine == "vosk" && !ModelReady)
        {
            Warn("Model yok", "Önce Ayarlar sayfasından Vosk konuşma modelini indirin.", quiet, PSettings);
            return;
        }
        if (!SaveSettings(showStatus: false, quiet)) return;
        if (string.IsNullOrEmpty(_cfg.CaptureTarget))
        {
            Warn("Kaynak yok", "Görüntü sayfasından oyun penceresini seçin.", quiet, PVideo);
            return;
        }
        SaveWords();
        _starting = true;
        CrashGuard.MarkSession("başlatılıyor (" + (SelectedEngine == "whisper" ? $"Whisper {SelectedWhisperModel}, {(_wGpu.Checked ? "ekran kartı" : "işlemci")}" : "Vosk") + $", kaynak {_cfg.CaptureTarget})");
        _startBtn.Enabled = false;
        _status.Set("Başlatılıyor…", StatusPill.State.Busy);
        _asrMs = _asrRecMs = null;
        _lastBeeps = 0;
        _lastBeepAt = null;
        if (!quiet) ShowPage(PHome);
        var cfg = _cfg.Clone();

        Task.Run(() =>
        {
            AudioEngine? audio = null;
            try
            {
                _stopTask?.Wait(); // önceki Durdur bitmeden ikinci model yüklenmesin
                audio = new AudioEngine(cfg, Log);
                audio.Start();
            }
            catch (Exception e)
            {
                Log($"HATA: {e.Message}");
                audio?.Dispose();
                TryUi(OnStopped);
                return;
            }
            // Program bu arada kapandıysa sesi bırak.
            if (!TryUi(() => StartVideo(cfg, audio))) audio.Dispose();
        });
    }

    /// <summary>Arayüz iş parçacığında çalıştır; pencere kapanmışsa false.</summary>
    private bool TryUi(Action action)
    {
        if (_exiting || IsDisposed) return false;
        try
        {
            BeginInvoke(action);
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }

    private void StartVideo(AppConfig cfg, AudioEngine audio)
    {
        if (_exiting)
        {
            audio.Dispose();
            return;
        }
        var video = new DelayedVideo(cfg, Log, () => audio.CurrentDelayMs);
        try
        {
            video.Start();
        }
        catch (Exception e)
        {
            Log($"HATA: {e.Message}");
            video.Dispose();
            audio.Dispose();
            OnStopped();
            return;
        }
        _audio = audio;
        _video = video;
        _starting = false;
        // Yayın Görüntüsü'nün çizimi oyun yükünde ekran kartı sırası beklemesin (OBS de böyle yapar).
        SetProcessPriority(System.Diagnostics.ProcessPriorityClass.AboveNormal);
        if (cfg.KeepComposition)
        {
            try { _keepAlive = new Video.CompositionKeepAlive(); }
            catch (Exception e) { Log($"UYARI: Akıcı yakalama açılamadı: {e.Message}"); }
        }
        _lastFpsLog = DateTime.Now;
        audio.Stopped += () => TryUi(StopAll);
        video.Failed += _ => TryUi(StopAll);
        _startBtn.Text = StopText;
        _startBtn.Enabled = _muteBtn.Enabled = _testBtn.Enabled = _hideBtn.Enabled = true;
        _hideBtn.Text = video.WindowHidden ? "Görüntüyü göster" : "Görüntüyü gizle";
        SetLiveStatus(muted: false);
        _startBtn.Kind = RoundButton.Style.Neutral;
        UpdateDashboard();
        _tray.Text = "Jour Censored — YAYINDA";
        CrashGuard.MarkSession("yayında (" + (_cfg.AsrEngine == "vosk" ? "Vosk" : $"Whisper {_cfg.WhisperModel}") + ")");
        Log("Çalışıyor. Live Studio'da Pencere yakalama → \"" + DelayedVideo.WindowTitle + "\" seçili olmalı.");
    }

    private void StopAll()
    {
        if (_video?.WindowLocation is Point p)
        {
            _cfg.VideoWindowX = p.X;
            _cfg.VideoWindowY = p.Y;
            try { _cfg.Save(_cfgPath); } catch { }
        }
        var (a, v) = (_audio, _video);
        _audio = null;
        _video = null;
        _keepAlive?.Dispose();
        _keepAlive = null;
        v?.Dispose(); // pencere: arayüz iş parçacığında
        // Ses + Whisper kapatma (yerel kod bitene kadar 5 sn'ye kadar sürebilir) arayüzü dondurmasın;
        // sonraki Başlat bunun bitmesini bekler (iki model aynı anda yüklenmesin).
        if (a is not null) { _lastBeeps = a.Beeps; _stopTask = Task.Run(a.Dispose); }
        OnStopped();
    }

    private static void SetProcessPriority(System.Diagnostics.ProcessPriorityClass p)
    {
        try { using var me = System.Diagnostics.Process.GetCurrentProcess(); me.PriorityClass = p; } catch { }
    }

    private void OnStopped()
    {
        _starting = false;
        SetProcessPriority(System.Diagnostics.ProcessPriorityClass.Normal);
        if (!_exiting) CrashGuard.MarkSession("açık (durdu)");
        _statMic.Value = 0;
        _startBtn.Text = StartText;
        _startBtn.Enabled = true;
        _muteBtn.Enabled = _testBtn.Enabled = _hideBtn.Enabled = false;
        _muteBtn.Text = MuteText(false);
        _muteBtn.Kind = RoundButton.Style.Secondary;
        _startBtn.Kind = RoundButton.Style.Primary;
        _status.Set("Durdu", StatusPill.State.Idle);
        UpdateDashboard();
        _tray.Text = "Jour Censored";
    }

    private void ToggleMute()
    {
        if (_audio is null) return;
        bool muted = _audio.ToggleMute();
        _muteBtn.Text = MuteText(muted);
        _muteBtn.Kind = muted ? RoundButton.Style.Alert : RoundButton.Style.Secondary;
        SetLiveStatus(muted);
        if (!Visible) _tray.ShowBalloonTip(1500, "Jour Censored", muted ? "Mikrofon susturuldu" : "Mikrofon açıldı", ToolTipIcon.Info);
    }

    private string MuteText(bool muted) =>
        (muted ? "Mikrofonu aç" : "Sustur") + (string.IsNullOrEmpty(_cfg.PanicHotkey) ? "" : $"  {DisplayKey(_cfg.PanicHotkey)}");

    private void SetLiveStatus(bool muted)
    {
        if (muted) _status.Set("SUSTURULDU · mikrofon yayına gitmiyor", StatusPill.State.Muted);
        else _status.Set($"YAYINDA · {_cfg.DelayMs / 1000.0:0.0} sn gecikme", StatusPill.State.Live);
    }

    private void CaptureHotkey(TextBox box)
    {
        if (_poller is null) return;
        // Bekleyen atamanın iptali (eski değeri geri yükler) arayüz kuyruğuna girer; yeni atama ondan sonra başlasın.
        _poller.CancelCapture();
        TryUi(() =>
        {
            var before = box.Tag as string ?? "";
            box.Text = "Tuşa basın… (Esc: iptal, 10 sn)";
            _poller.Capture(key => TryUi(() =>
            {
                var k = key ?? before;
                box.Text = DisplayKey(k);
                box.Tag = k;
                if (key is not null && HotkeyParser.IsTypingKey(key))
                    Log($"UYARI: '{DisplayKey(key)}' yazı yazarken de (oyun sohbeti, arama) tetiklenir. " +
                        "İstemiyorsanız F tuşu, fare yan tuşu veya Ctrl/Alt kombinasyonu atayın.");
            }));
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint type);

    /// <summary>Dizilime göre değişen tuşlar için gerçek harfi de göster: "Oem1 (Ş)".</summary>
    private static string DisplayKey(string key)
    {
        if (string.IsNullOrEmpty(key) || !HotkeyParser.TryParse(key, out _, out var vk) || vk < 0xBA) return key;
        uint ch = MapVirtualKeyW(vk, 2) & 0x7FFF; // MAPVK_VK_TO_CHAR
        return ch is > 0x20 and < 0xFFFF ? $"{key} ({char.ToUpper((char)ch, new System.Globalization.CultureInfo("tr-TR"))})" : key;
    }

    private void OnHotkey(string action, bool pressed)
    {
        // Programın kendi yazı kutusunda yazarken kısayol tetiklenmesin (bırakma olayları geçsin).
        if (pressed && ContainsFocus && ActiveControl is TextBoxBase { ReadOnly: false }) return;
        switch (action)
        {
            case "mute" when pressed: ToggleMute(); break;
            case "hold_mute": _audio?.HoldMute(pressed); break;
            case "hold_beep": _audio?.HoldBeep(pressed); break;
            case "start_stop" when pressed: if (_audio is null && _video is null) StartAll(quiet: true); else StopAll(); break;
            case "test_beep" when pressed: _audio?.TestBeep(); break;
            case "toggle_window" when pressed: ToggleVideoWindow(); break;
        }
    }

    private void ToggleVideoWindow()
    {
        if (_video is null) return;
        bool hidden = _video.ToggleWindowHidden();
        _hideBtn.Text = hidden ? "Görüntüyü göster" : "Görüntüyü gizle";
        UpdateDashboard();
        _cfg.VideoWindowHidden = hidden;
        try { _cfg.Save(_cfgPath); } catch { }
    }

    // ------------------------------------------------------------------ kayıt
    public void Log(string msg)
    {
        _logQ.Enqueue(msg); // her iş parçacığından güvenli
        CrashGuard.Write(msg); // program çökse de dosyada kalsın
    }

    private static readonly System.Text.RegularExpressions.Regex AsrSpeed =
        new(@"pencere başına (\d+) ms.*gecikme: (\d+) ms", System.Text.RegularExpressions.RegexOptions.Compiled);

    private void Poll()
    {
        bool any = false;
        while (_logQ.TryDequeue(out var msg))
        {
            any = true;
            var time = DateTime.Now.ToString("HH:mm:ss");
            bool beep = msg.StartsWith("[BİP]"), warn = msg.StartsWith("UYARI") || msg.StartsWith("HATA") || msg.StartsWith("!!");
            var color = beep ? Theme.BeepText : warn ? Theme.Warn : Theme.Text;
            _log.SelectionStart = _log.TextLength;
            _log.SelectionLength = 0;
            _log.SelectionColor = color;
            _log.AppendText($"{time}  {msg}\n");
            if (beep) _lastBeepAt = DateTime.Now;
            if (AsrSpeed.Match(msg) is { Success: true } m)
            {
                _asrMs = int.Parse(m.Groups[1].Value);
                _asrRecMs = int.Parse(m.Groups[2].Value);
            }
            // Ana sayfada yalnız önemli olaylar: ayrıntılı tanı ve "Duyulan" satırları Kayıt'ta kalır.
            if (!msg.StartsWith(' ') && !msg.StartsWith("Duyulan"))
                _events.Add(time, msg, beep ? Theme.BeepText : warn ? Theme.Warn : Theme.TextSoft);
        }
        if (any)
        {
            // Satır sayısı: Lines dizisi kurmadan (her mesajda bütün metni kopyalardı).
            if (_log.GetLineFromCharIndex(_log.TextLength) > 2000)
            {
                _log.Select(0, _log.GetFirstCharIndexFromLine(500));
                _log.SelectedText = "";
            }
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }
        if (_page == PHome && Visible && WindowState != FormWindowState.Minimized) UpdateLiveStats();
        // Sorun giderme: yayın sürerken 10 sn'de bir alınan/çizilen fps yalnız kayıt dosyasına.
        if (_video is { } vid && (DateTime.Now - _lastFpsLog).TotalSeconds >= 10)
        {
            _lastFpsLog = DateTime.Now;
            CrashGuard.Write($"  görüntü: oyundan alınan {vid.CapturedFps:0} fps, pencereye çizilen {vid.RenderFps:0} fps" +
                             (vid.MonitorHz > 0 ? $", pencerenin monitörü {vid.MonitorHz:0} Hz, kaçan {vid.MissedPerSecond:0} kare/sn" : "") +
                             (_keepAlive is null ? "" : " (akıcı yakalama açık)"));
        }
    }

    private static void SetText(Control c, string text) { if (c.Text != text) c.Text = text; }
    private static void SetColor(Control c, Color color) { if (c.ForeColor != color) c.ForeColor = color; }

    /// <summary>Ana sayfadaki canlı kartlar (100 ms'de bir; yalnız Ana Sayfa görünürken).</summary>
    private void UpdateLiveStats()
    {
        var a = _audio;
        var v = _video;
        _statMic.Value = a is null ? 0 : a.MicLevel * 2;
        SetText(_statMicSub, a is null ? "Durdu" : a.Muted ? "Susturuldu — yayına gitmiyor" : $"Çıkış: {_cfg.OutputDevice}");
        SetColor(_statMicSub, a?.Muted == true ? Theme.Warn : Theme.Muted);
        SetText(_statBeeps, (a?.Beeps ?? _lastBeeps).ToString());
        SetText(_statBeepSub, _lastBeepAt is DateTime t ? $"son: {Ago(DateTime.Now - t)}" : "henüz yok");
        SetText(_statFps, v is null ? "—" : $"{v.RenderFps:0} fps");
        if (v is null)
        {
            SetColor(_statFpsSub, Theme.Muted);
            SetText(_statFpsSub, $"{(_res.SelectedIndex == 1 ? "720p" : _res.SelectedIndex == 2 ? "kaynak boyutu" : "1080p")} · {_delay.Value / 1000m:0.0} sn gecikme");
        }
        else
        {
            // Yakalanan ve pencereye çizilen ayrı: çizim düşükse yayın takılır.
            bool slow = v.RenderFps > 0 && v.RenderFps < _cfg.Fps * 0.8;
            // Çizim düşükken sebebi göster: oyundan az kare mi geliyor, ekran kartı mı yetişmiyor?
            string why = !slow ? "" :
                v.CapturedFps < _cfg.Fps * 0.8 ? " · oyun az kare veriyor" :
                v.MissedPerSecond >= 3 ? " · ekran kartı yetişmiyor" : "";
            SetText(_statFpsSub, $"oyundan alınan {v.CapturedFps:0} fps" + why + (v.AdapterName.Length > 0 ? $" · {v.AdapterName}" : ""));
            SetColor(_statFpsSub, slow ? Theme.Warn : Theme.Muted);
        }
        if (_asrMs is int ms && _asrRecMs is int rec)
        {
            SetText(_statAsr, $"{ms} ms");
            bool enough = _cfg.DelayMs >= rec;
            SetText(_statAsrSub, enough ? $"Gecikme yeterli (öneri ≥ {rec} ms)" : $"Gecikmeyi en az {rec} ms yapın");
            SetColor(_statAsrSub, enough ? Theme.Ok : Theme.Warn);
        }
        else
        {
            SetText(_statAsr, "—");
            SetText(_statAsrSub, a is null ? "Başlatınca ölçülür" : SelectedEngine == "vosk" ? "Vosk" : "ölçülüyor…");
            SetColor(_statAsrSub, Theme.Muted);
        }
    }

    private static string Ago(TimeSpan d) =>
        d.TotalSeconds < 60 ? $"{Math.Max(0, (int)d.TotalSeconds)} sn önce" : d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} dk önce" : $"{(int)d.TotalHours} sa önce";

    /// <summary>Hazırlık listesi ve canlı kartlar.</summary>
    private void UpdateDashboard()
    {
        var items = new List<ChecklistView.Item>();
        var outDev = _out.SelectedItem as string ?? "";
        bool cableOut = outDev.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase);
        items.Add(!_hasCable
            ? new(false, "VB-Cable kurulu değil", "vb-audio.com/Cable — kurup yeniden başlatın", PSettings)
            : cableOut ? new(true, "VB-Cable hazır", "Çıkış: CABLE Input", PAudio)
                       : new(false, "Çıkış CABLE Input değil", "Ses sayfasında Çıkış'ı CABLE Input yapın", PAudio));

        if (SelectedEngine == "whisper")
        {
            bool ready = WhisperModels.IsDownloaded(_base, SelectedWhisperModel);
            var label = WhisperModels.Label(SelectedWhisperModel);
            items.Add(ready
                ? new(true, "Whisper hazır", label + (_wGpu.Checked ? " · ekran kartı" : " · işlemci"), PCensor)
                : new(false, "Whisper modeli indirilmedi", "Sansür sayfasında modeli indirin", PCensor));
        }
        else
        {
            items.Add(ModelReady ? new(true, "Vosk hazır", "Hafif motor; küfürlerin çoğunu bilmez", PCensor)
                                 : new(false, "Vosk modeli indirilmedi", "Ayarlar sayfasında indirin", PSettings));
        }

        var src = _source.SelectedIndex >= 0 ? _sourceValues[_source.SelectedIndex] : "";
        items.Add(src.Length == 0
            ? new(false, "Görüntü kaynağı seçilmedi", "Görüntü sayfasında oyunu seçin", PVideo)
            : new(true, "Görüntü kaynağı", _source.SelectedItem as string ?? src, PVideo));

        items.Add(_wordCount > 0
            ? new(true, "Yasaklı kelimeler", $"{_wordCount} kayıt", PWords)
            : new(false, "Yasaklı kelime listesi boş", "Hazır Türkçe listeyi ekleyin", PWords));

        bool screen = src.StartsWith("monitor:", StringComparison.Ordinal) || src.StartsWith("game:", StringComparison.Ordinal);
        bool hidden = _video?.WindowHidden ?? _cfg.VideoWindowHidden;
        items.Add(!screen
            ? new(true, "Yayın Görüntüsü penceresi", "Live Studio: Pencere yakalama", PVideo)
            : hidden ? new(true, "Yayın Görüntüsü gizli", "Ekran yakalamada doğru ayar", PVideo)
                     : new(false, "Yayın Görüntüsü gizli değil", "Gizleyin (yoksa sonsuz ayna)", PVideo));
        _checklist.SetItems(items);
        UpdateLiveStats();
    }

    /// <summary>Önceki oturum çöktüyse kayda yazar ve bir kez söyler; sonra bu oturumun işaretini koyar.</summary>
    private void ReportPreviousCrash()
    {
        var lines = CrashGuard.PreviousCrash();
        CrashGuard.MarkSession("açık");
        if (lines is null) return;
        foreach (var l in lines) Log(l.StartsWith(' ') ? l : "UYARI: " + l);
        Log($"  Kayıt dosyası: {CrashGuard.LogFile}");
        Shown += (_, _) => BeginInvoke(() => Warn("Önceki oturum",
            lines[0] + "\n\nAyrıntılar Kayıt sayfasında. Tekrarlarsa Kayıt → \"Kaydı kopyala\" ile gönderin.", _startHidden, PLog));
    }

    // ------------------------------------------------------------------ sihirbaz
    private void OpenWizard()
    {
        if (_audio is not null || _video is not null || _starting)
        {
            Warn("Kurulum sihirbazı", "Sihirbazı açmak için önce sansürü durdurun (Durdur).", quiet: false);
            return;
        }
        ShowNormal();
        LoadSources();
        var sources = _source.Items.Cast<string>().Zip(_sourceValues).Where(p => !p.First.EndsWith("(şu an kapalı)")).ToList();
        using var w = new SetupWizard(_base, Collect(), sources);
        _wizardOpen = true;
        bool ok;
        try { ok = w.ShowDialog(this) == DialogResult.OK; }
        finally { _wizardOpen = false; }
        // İptal edilse de bir daha her açılışta kendiliğinden açılmasın.
        if (!File.Exists(_cfgPath)) try { _cfg.Save(_cfgPath); } catch { }
        if (!ok || w.Result is not { } r) return;

        // Sihirbazın seçimlerini asıl denetimlere yaz; kaydetme/doğrulama her zamanki yoldan.
        LoadDevices();
        void Pick(ComboBox cb, string value) { if (cb.Items.Contains(value)) cb.SelectedItem = value; }
        Pick(_mic, r.Mic);
        Pick(_game, r.Game);
        Pick(_out, r.Output);
        _engine.SelectedIndex = 0; // Whisper
        _wModel.SelectedIndex = Math.Max(0, Array.IndexOf(AppConfig.WhisperModels, r.WhisperModel));
        _wGpu.Checked = r.Gpu;
        int si = _sourceValues.IndexOf(r.SourceValue);
        if (si >= 0) _source.SelectedIndex = si;
        UpdateWhisperState();
        bool hiddenBefore = _cfg.VideoWindowHidden;
        _cfg.VideoWindowHidden = r.HideView;
        // Önce ayarlar (doğrulama burada); kaydedilemezse kelime listesine dokunma.
        if (!SaveSettings(showStatus: true))
        {
            _cfg.VideoWindowHidden = hiddenBefore;
            return;
        }
        if (r.AddDefaultList) AddDefaultProfanity(); // listeyi de kaydeder
        Log("Kurulum sihirbazı tamamlandı.");
        ShowPage(PHome);
        if (r.StartNow) StartAll();
    }

    // ------------------------------------------------------------------ güncelleme
    private async Task CheckUpdateLater()
    {
        await Task.Delay(5000); // açılışı yavaşlatmasın
        var r = await Updater.CheckAsync();
        if (r is null || _exiting || IsDisposed) return;
        _release = r;
        _updateText.Text = $"Yeni sürüm hazır: {r.Tag.TrimStart('v')} (şu an {Updater.Current.ToString(3)}). Ayarlarınız ve kelime listeleriniz korunur.";
        _updateBar.Visible = true;
        Log($"Yeni sürüm var: {r.Tag}. Ana Sayfa'dan Güncelle'ye basın.");
    }

    private async Task InstallUpdate()
    {
        if (_release is not { } r) return;
        if (_audio is not null || _video is not null || _starting)
        {
            Warn("Güncelleme", "Güncellemek için önce sansürü durdurun (Durdur).", quiet: false);
            return;
        }
        if (!SaveSettings(showStatus: false)) return; // kaydedilemeyen değişiklik kaybolmasın
        SaveWords();
        _updating = true;
        _updateBtn.Enabled = _startBtn.Enabled = false;
        try
        {
            await Updater.InstallAsync(r, new Progress<double>(p => _updateText.Text = $"İndiriliyor… %{p * 100:0}"), CancellationToken.None);
            _updateText.Text = "Kuruluyor; program kapanıp yeniden açılacak…";
            await Task.Delay(300);
            ExitApp();
        }
        catch (Exception e)
        {
            _updating = false;
            _updateBtn.Enabled = _startBtn.Enabled = true;
            _updateText.Text = "Güncelleme indirilemedi.";
            MessageBox.Show(this, $"{e.Message}\n\nİnternet bağlantınızı kontrol edip tekrar deneyin ya da GitHub'dan elle indirin.",
                            "Güncelleme", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ------------------------------------------------------------------ tepsi
    private void SetupTray()
    {
        _tray.Icon = Icon;
        _tray.Text = "Jour Censored";
        _tray.Visible = true;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Göster", null, (_, _) => ShowNormal());
        menu.Items.Add("Sustur / Aç", null, (_, _) => ToggleMute());
        menu.Items.Add("Yayın Görüntüsü gizle / göster", null, (_, _) => ToggleVideoWindow());
        menu.Items.Add("Başlat / Durdur", null, (_, _) => { if (_audio is null && _video is null) StartAll(); else StopAll(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowNormal();
    }

    private void ShowNormal()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    protected override void SetVisibleCore(bool value)
    {
        // --tray ile açılınca ilk gösterimi atla; pencere tepsiden açılır.
        if (_startHidden && !_shownOnce)
        {
            _shownOnce = true;
            value = false;
            if (!IsHandleCreated) CreateHandle();
        }
        base.SetVisibleCore(value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(Handle);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exiting && _toTray.Checked && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray.ShowBalloonTip(3000, "Jour Censored", "Program sistem tepsisinde çalışmaya devam ediyor. Çıkmak için simgeye sağ tıklayın.", ToolTipIcon.Info);
            }
            return;
        }
        _exiting = true;
        _timer.Stop();
        StopAll();
        _poller?.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        CrashGuard.EndSession();
        base.OnFormClosing(e);
    }
}
