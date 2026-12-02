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
    private readonly Button _startBtn = new() { Text = "▶ Başlat", Width = 110, Height = 32 };
    private readonly Label _status = new() { Text = "Durdu", AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(0, 8, 0, 0) };
    private readonly Button _muteBtn = new() { Text = "🔇 Sustur", Width = 130, Height = 32, Enabled = false };
    private readonly Button _testBtn = new() { Text = "Test bip", Width = 80, Height = 32, Enabled = false };
    private readonly Label _beepLbl = new() { Text = "Bip: 0", AutoSize = true, Padding = new Padding(8, 8, 0, 0) };
    private readonly Label _fpsLbl = new() { Text = "", AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(8, 8, 0, 0) };
    private readonly ProgressBar _level = new() { Width = 140, Height = 18, Maximum = 100 };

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
    private readonly Label _vram = new() { AutoSize = true, ForeColor = Color.Gray };
    private readonly Label _monWarn = new() { AutoSize = true, ForeColor = Color.FromArgb(0xd3, 0x54, 0x00), MaximumSize = new Size(560, 0) };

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
    private readonly Label _wordsInfo = new() { AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(6, 6, 0, 0) };

    // Kayıt
    private readonly RichTextBox _log = new() { ReadOnly = true, Dock = DockStyle.Fill, Font = new Font("Consolas", 10), BackColor = SystemColors.Window };

    // Genel
    private readonly Button _hideBtn = new() { Text = "Görüntüyü gizle", Width = 120, Height = 32, Enabled = false };
    private readonly CheckBox _winStart = new() { Text = "Windows açılınca çalıştır (sistem tepsisinde)", AutoSize = true };
    private readonly CheckBox _autoStart = new() { Text = "Program açılınca sansürü otomatik başlat", AutoSize = true };
    private readonly CheckBox _toTray = new() { Text = "Pencere kapatılınca sistem tepsisinde çalışmaya devam et", AutoSize = true };
    private readonly Label _modelLbl = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _modelBtn = new() { Text = "Modeli indir (~35 MB)", AutoSize = true };
    private readonly ProgressBar _modelBar = new() { Width = 160, Visible = false, Maximum = 100 };
    private readonly Label _cableWarn = new() { AutoSize = true, ForeColor = Color.FromArgb(0xc0, 0x39, 0x2b), Visible = false, Text = "VB-Audio Virtual Cable bulunamadı. Kurup bilgisayarı yeniden başlatın:" };
    private readonly LinkLabel _cableLink = new() { AutoSize = true, Text = "https://vb-audio.com/Cable/", Visible = false };

    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _logTab = new("Kayıt");
    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };

    public MainForm(bool startHidden)
    {
        _startHidden = startHidden;
        Directory.SetCurrentDirectory(_base);
        _cfgPath = Path.Combine(_base, "config.json");
        var (cfg, warnings) = AppConfig.Load(_cfgPath);
        _cfg = cfg;
        _cfg.ModelPath = Path.Combine(_base, "models", ModelDownloader.ModelName);
        if (!File.Exists(_cfg.WordsFile)) File.WriteAllText(_cfg.WordsFile, WordsTemplate);

        Text = "Jour Censored";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application;
        ClientSize = new Size(800, 640);
        MinimumSize = new Size(700, 560);
        Font = new Font("Segoe UI", 9.5f);

        BuildLayout();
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

        _timer.Tick += (_, _) => Poll();
        // Atama beklerken oyuna geçilirse ilk oyun tuşu kısayol olarak kaydedilmesin.
        Deactivate += (_, _) => _poller?.CancelCapture();
        _timer.Start();
        _ = Handle; // gizli açılışta da BeginInvoke çalışsın
        if (_cfg.AutoStart) BeginInvoke(StartAll);
    }

    // ------------------------------------------------------------------ yerleşim
    private static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private static NumericUpDown Num(int min, int max, int inc) => new() { Minimum = min, Maximum = max, Increment = inc, Width = 90 };
    private static TrackBar Track(int max) => new() { Minimum = 0, Maximum = max, TickFrequency = max / 10, Width = 300, AutoSize = false, Height = 30 };

    private static TableLayoutPanel Grid()
    {
        var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoScroll = true, Padding = new Padding(10) };
        g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return g;
    }

    private static void Row(TableLayoutPanel g, string label, Control c, Control? hint = null)
    {
        int r = g.RowCount++;
        g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        g.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 6, 8, 0) }, 0, r);
        g.Controls.Add(c, 1, r);
        if (hint is not null) g.Controls.Add(hint, 2, r);
    }

    private static Label Hint(string text) => new() { Text = text, AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(6, 6, 0, 0) };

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

    private void BuildLayout()
    {
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(8, 6, 8, 0), WrapContents = false };
        top.Controls.AddRange(new Control[] { _startBtn, _status, _muteBtn, _testBtn, _hideBtn, _beepLbl, _fpsLbl,
            new Label { Text = "Mikrofon:", AutoSize = true, Padding = new Padding(12, 8, 0, 0) }, _level });
        _level.Margin = new Padding(4, 10, 0, 0);
        _startBtn.Click += (_, _) => { if (_audio is null && _video is null) StartAll(); else StopAll(); };
        _muteBtn.Click += (_, _) => ToggleMute();
        _testBtn.Click += (_, _) => _audio?.TestBeep();
        _hideBtn.Click += (_, _) => ToggleVideoWindow();

        // Ses
        var ses = Grid();
        var refresh = new Button { Text = "Cihazları yenile", AutoSize = true };
        refresh.Click += (_, _) => LoadDevices();
        Row(ses, "Mikrofon", _mic);
        Row(ses, "Oyun sesi", _game, Hint("oyunu duyduğunuz kulaklık/hoparlör"));
        Row(ses, "Çıkış", _out, Hint("CABLE Input olmalı"));
        Row(ses, "", refresh);
        Row(ses, "Gecikme (ms)", _delay, Hint("kelimenin tanınması için ses ve görüntü bu kadar bekletilir"));
        Row(ses, "", _gameOn);
        Row(ses, "Mikrofon seviyesi", _micVol, Pct(_micVol));
        Row(ses, "Oyun sesi seviyesi", _gameVol, Pct(_gameVol));
        AddTab("Ses", ses);

        // Görüntü
        var gor = Grid();
        var refreshSrc = new Button { Text = "Yenile", AutoSize = true };
        refreshSrc.Click += (_, _) => LoadSources();
        _res.Items.AddRange(new object[] { "1080p (1920x1080)", "720p (1280x720)", "Kaynak boyutu" });
        Row(gor, "Kaynak", _source, refreshSrc);
        Row(gor, "", _monWarn);
        Row(gor, "FPS", _fps, Hint($"{AppConfig.MinFps}–{AppConfig.MaxFps}; yüksek FPS daha akıcı ama daha çok ekran kartı belleği ister"));
        Row(gor, "Çözünürlük", _res);
        Row(gor, "Görüntü ince ayarı (ms)", _offset, Hint("ses görüntüden önce geliyorsa azaltın, sonra geliyorsa artırın"));
        Row(gor, "", _cursor);
        Row(gor, "", _vram);
        Row(gor, "", Hint($"TikTok LIVE Studio: Kaynak ekle → Pencere yakalama → \"{DelayedVideo.WindowTitle}\".\n" +
                          "Oyunu \"kenarlıksız pencere\" modunda çalıştırın; tam ekran (exclusive) oyunlar yakalanamayabilir."));
        _source.SelectedIndexChanged += (_, _) => OnSourceChanged();
        _fps.ValueChanged += (_, _) => UpdateVram();
        _res.SelectedIndexChanged += (_, _) => UpdateVram();
        _delay.ValueChanged += (_, _) => UpdateVram();
        AddTab("Görüntü", gor);

        // Sansür
        var san = Grid();
        _censorMode.Items.AddRange(new object[] { "Bip", "Sessizlik", "Ses dosyası (WAV)" });
        _censorMode.Width = 200;
        var browse = new Button { Text = "Gözat…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "WAV dosyası (*.wav)|*.wav", Title = "Sansür sesi seç" };
            if (d.ShowDialog(this) == DialogResult.OK) { _soundPath.Text = d.FileName; _censorMode.SelectedIndex = 2; }
        };
        _engine.Items.AddRange(new object[] { "Whisper (önerilen; küfürleri tanır)", "Vosk (hafif; küfürlerin çoğunu bilmez)" });
        _wModel.Items.AddRange(AppConfig.WhisperModels.Select(WhisperModels.Label).Cast<object>().ToArray());
        Row(san, "Tanıma motoru", _engine);
        Row(san, "Whisper modeli", _wModel);
        Row(san, "", _wGpu);
        Row(san, "", _logTranscript);
        Row(san, "", Flow(_wModelLbl, _wModelBtn, _wModelBar));
        Row(san, "", Hint("Whisper için gecikme (Ses sekmesi) en az 2000 ms, ekran kartı yoksa 3000 ms önerilir.\n" +
                          "Program başlayınca ölçtüğü hıza göre önerilen gecikmeyi Kayıt sekmesine yazar."));
        _engine.SelectedIndexChanged += (_, _) => UpdateWhisperState();
        _wModel.SelectedIndexChanged += (_, _) => UpdateWhisperState();
        _wModelBtn.Click += async (_, _) => await DownloadWhisperModel();
        Row(san, "Sansür sesi", _censorMode);
        Row(san, "Ses dosyası", Flow(_soundPath, browse));
        Row(san, "Bip tonu (Hz)", _beepHz);
        Row(san, "Sansür sesi seviyesi", _beepVol, Pct(_beepVol));
        Row(san, "Pay (ms)", _pad, Hint("kelimenin önüne/arkasına eklenir"));
        Row(san, "", _grammar);
        AddTab("Sansür", san);

        // Kelimeler
        var kel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), RowCount = 3 };
        kel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kel.Controls.Add(new Label { Text = "Her satıra bir kelime. Ekli halleri de yakalamak için kökün sonuna * koyun (ör. kelime*).", AutoSize = true }, 0, 0);
        kel.Controls.Add(_words, 0, 1);
        var saveW = new Button { Text = "Kaydet", AutoSize = true };
        var checkW = new Button { Text = "Model sözlüğünde kontrol et", AutoSize = true };
        var addDefault = new Button { Text = "Hazır Türkçe küfür listesini ekle", AutoSize = true };
        addDefault.Click += (_, _) => AddDefaultProfanity();
        saveW.Click += (_, _) => SaveWords();
        checkW.Click += (_, _) => CheckWords();
        _words.TextChanged += (_, _) => CountWords();
        kel.Controls.Add(Flow(saveW, addDefault, checkW, _wordsInfo), 0, 2);
        AddTab("Yasaklı Kelimeler", kel);

        // Kayıt
        _logTab.Controls.Add(_log);
        _tabs.TabPages.Add(_logTab);

        // Genel
        var gen = Grid();
        foreach (var (action, label) in HotkeyActions)
        {
            var box = new TextBox { Width = 170, ReadOnly = true };
            var assign = new Button { Text = "Ata", AutoSize = true };
            var clear = new Button { Text = "Temizle", AutoSize = true };
            assign.Click += (_, _) => CaptureHotkey(box);
            clear.Click += (_, _) => { _poller?.CancelCapture(); box.Text = ""; box.Tag = ""; };
            _hkBoxes[action] = box;
            Row(gen, label, Flow(box, assign, clear));
        }
        Row(gen, "", Hint("Ata'ya basıp tuşa veya kombinasyona basın (Ctrl/Alt/Shift, fare yan tuşları dahil; Esc: iptal).\n" +
                          "Kısayollar oyun açıkken de çalışır ve tuşu oyundan almaz."));
        Row(gen, "", _winStart);
        Row(gen, "", _autoStart);
        Row(gen, "", _toTray);
        Row(gen, "Konuşma modeli", Flow(_modelLbl, _modelBtn, _modelBar));
        Row(gen, "", _cableWarn);
        Row(gen, "", _cableLink);
        _modelBtn.Click += async (_, _) => await DownloadModel();
        _cableLink.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(_cableLink.Text) { UseShellExecute = true });
        AddTab("Genel", gen);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(8, 4, 8, 4), FlowDirection = FlowDirection.RightToLeft };
        var save = new Button { Text = "Ayarları kaydet", AutoSize = true };
        save.Click += (_, _) => SaveSettings(showStatus: true);
        bottom.Controls.Add(save);

        Controls.Add(_tabs);
        Controls.Add(bottom);
        Controls.Add(top);
    }

    private void AddTab(string title, Control content)
    {
        var p = new TabPage(title);
        p.Controls.Add(content);
        _tabs.TabPages.Add(p);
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
                Warn("Ayarlar", $"Kısayol geçersiz ({label}): {key}", quiet);
                return false;
            }
        }
        var dup = HotkeyMatcher.Duplicates(HotkeyActions.Select(a => HotkeyOf(c, a.Action)));
        if (dup.Count > 0)
        {
            Warn("Ayarlar", $"Aynı kısayol birden çok işleve atanmış: {string.Join(", ", dup)}", quiet);
            return false;
        }
        if (c.CensorMode == "sound" && !File.Exists(c.CensorSound))
        {
            Warn("Ayarlar", "Sansür ses dosyası bulunamadı. Gözat… ile bir WAV dosyası seçin.", quiet, 2);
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
            _status.Text = _audio is null ? "Ayarlar kaydedildi" : "Kaydedildi. Etkin olması için Durdur → Başlat yapın.";
            _status.ForeColor = Color.Gray;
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
                _source.Items.Add($"Oyun yakalama (tam ekran oyunlar dahil) — Ekran {i + 1} ({name.TrimStart('\\', '.')})");
                _sourceValues.Add($"game:{name}");
            }
            for (int i = 0; i < mons.Count; i++)
            {
                var name = mons[i].Name;
                _source.Items.Add($"Ekranın tamamı {i + 1} ({name.TrimStart('\\', '.')})");
                _sourceValues.Add($"monitor:{name}");
            }
        }
        catch (Exception e) { Log($"Pencereler okunamadı: {e.Message}"); }

        int idx = _sourceValues.IndexOf(current);
        foreach (var prefix in new[] { "monitor:", "game:" })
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
    }

    private void UpdateMonitorWarning()
    {
        var v = _source.SelectedIndex >= 0 ? _sourceValues[_source.SelectedIndex] : "";
        bool mon = v.StartsWith("monitor:", StringComparison.Ordinal) || v.StartsWith("game:", StringComparison.Ordinal);
        _monWarn.Text = mon
            ? $"Ekran yakalanıyor: \"{DelayedVideo.WindowTitle}\" penceresini GİZLEYİN (üst çubuk/kısayol) ya da başka monitöre koyun; " +
              "yoksa görüntü kendini tekrar tekrar yakalar (sonsuz ayna)." +
              (v.StartsWith("game:", StringComparison.Ordinal) ? "\nOyun yakalamada fare imleci görünmez." : "")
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
        CountWords();
    }

    private void SaveWords()
    {
        File.WriteAllText(_cfg.WordsFile, _words.Text);
        CountWords();
        if (_audio is not null) _wordsInfo.Text += " — etkin olması için Durdur → Başlat yapın.";
    }

    private void CountWords() => _wordsInfo.Text = $"{new WordList(_words.Lines).Count} kayıt";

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
        _wModelLbl.ForeColor = ready ? Color.Green : Color.FromArgb(0xc0, 0x39, 0x2b);
        _wModelBtn.Visible = whisper && !ready;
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
        _modelLbl.ForeColor = ModelReady ? Color.Green : Color.FromArgb(0xc0, 0x39, 0x2b);
        _modelBtn.Visible = !ModelReady;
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
    private void Warn(string title, string msg, bool quiet, int? tab = null)
    {
        if (quiet)
        {
            Log($"UYARI: {title}: {msg}");
            _tray.ShowBalloonTip(3000, "Jour Censored — " + title, msg, ToolTipIcon.Warning);
            return;
        }
        ShowNormal();
        if (tab is int t) _tabs.SelectedIndex = t;
        MessageBox.Show(this, msg, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void StartAll() => StartAll(quiet: false);

    private void StartAll(bool quiet)
    {
        if (_audio is not null || _video is not null || _starting) return;
        if (SelectedEngine == "whisper" && !WhisperModels.IsDownloaded(_base, SelectedWhisperModel))
        {
            Warn("Model yok", "Önce Sansür sekmesinden Whisper modelini indirin.", quiet, 2);
            return;
        }
        if (SelectedEngine == "vosk" && !ModelReady)
        {
            Warn("Model yok", "Önce Genel sekmesinden Vosk konuşma modelini indirin.", quiet, _tabs.TabPages.Count - 1);
            return;
        }
        if (!SaveSettings(showStatus: false, quiet)) return;
        if (string.IsNullOrEmpty(_cfg.CaptureTarget))
        {
            Warn("Kaynak yok", "Görüntü sekmesinden oyun penceresini seçin.", quiet, 1);
            return;
        }
        SaveWords();
        _starting = true;
        _startBtn.Enabled = false;
        _status.Text = "Başlatılıyor...";
        _status.ForeColor = Color.Gray;
        _tabs.SelectedTab = _logTab;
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
        audio.Stopped += () => TryUi(StopAll);
        video.Failed += _ => TryUi(StopAll);
        _startBtn.Text = "■ Durdur";
        _startBtn.Enabled = _muteBtn.Enabled = _testBtn.Enabled = _hideBtn.Enabled = true;
        _hideBtn.Text = video.WindowHidden ? "Görüntüyü göster" : "Görüntüyü gizle";
        _status.Text = $"YAYINDA — gecikme {cfg.DelayMs} ms";
        _status.ForeColor = Color.Green;
        _tray.Text = "Jour Censored — YAYINDA";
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
        v?.Dispose(); // pencere: arayüz iş parçacığında
        // Ses + Whisper kapatma (yerel kod bitene kadar 5 sn'ye kadar sürebilir) arayüzü dondurmasın;
        // sonraki Başlat bunun bitmesini bekler (iki model aynı anda yüklenmesin).
        if (a is not null) _stopTask = Task.Run(a.Dispose);
        OnStopped();
    }

    private void OnStopped()
    {
        _starting = false;
        _level.Value = 0;
        _startBtn.Text = "▶ Başlat";
        _startBtn.Enabled = true;
        _muteBtn.Enabled = _testBtn.Enabled = _hideBtn.Enabled = false;
        _muteBtn.Text = MuteText(false);
        _muteBtn.BackColor = SystemColors.Control;
        _status.Text = "Durdu";
        _status.ForeColor = Color.Gray;
        _fpsLbl.Text = "";
        _tray.Text = "Jour Censored";
    }

    private void ToggleMute()
    {
        if (_audio is null) return;
        bool muted = _audio.ToggleMute();
        _muteBtn.Text = MuteText(muted);
        _muteBtn.BackColor = muted ? Color.FromArgb(0xf5, 0xb7, 0xb1) : SystemColors.Control;
        _status.Text = muted ? "SUSTURULDU" : $"YAYINDA — gecikme {_cfg.DelayMs} ms";
        _status.ForeColor = muted ? Color.FromArgb(0xc0, 0x39, 0x2b) : Color.Green;
        if (!Visible) _tray.ShowBalloonTip(1500, "Jour Censored", muted ? "Mikrofon susturuldu" : "Mikrofon açıldı", ToolTipIcon.Info);
    }

    private string MuteText(bool muted) =>
        (muted ? "🔊 Aç" : "🔇 Sustur") + (string.IsNullOrEmpty(_cfg.PanicHotkey) ? "" : $" ({_cfg.PanicHotkey})");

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
        _cfg.VideoWindowHidden = hidden;
        try { _cfg.Save(_cfgPath); } catch { }
    }

    // ------------------------------------------------------------------ kayıt
    public void Log(string msg) => _logQ.Enqueue(msg); // her iş parçacığından güvenli

    private void Poll()
    {
        while (_logQ.TryDequeue(out var msg))
        {
            var color = msg.StartsWith("[BİP]") ? Color.FromArgb(0xc0, 0x39, 0x2b)
                : msg.StartsWith("UYARI") || msg.StartsWith("HATA") ? Color.FromArgb(0xd3, 0x54, 0x00)
                : _log.ForeColor;
            _log.SelectionStart = _log.TextLength;
            _log.SelectionLength = 0;
            _log.SelectionColor = color;
            _log.AppendText($"{DateTime.Now:HH:mm:ss}  {msg}\n");
            _log.ScrollToCaret();
            if (_log.Lines.Length > 2000) { _log.Select(0, _log.GetFirstCharIndexFromLine(500)); _log.SelectedText = ""; }
        }
        if (_audio is { } a)
        {
            _level.Value = (int)Math.Min(100, a.MicLevel * 200);
            _beepLbl.Text = $"Bip: {a.Beeps}";
        }
        if (_video is { } v) _fpsLbl.Text = $"Görüntü: {v.CapturedFps:0} fps";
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
        base.OnFormClosing(e);
    }
}
