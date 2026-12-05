using JourCensored.Audio;
using System.Diagnostics;
using JourCensored.Video;
using JourCensored.UI.Controls;

namespace JourCensored.UI;
public sealed partial class MainForm
{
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

    /// <summary>Etiket + denetim satırı; etiketi döndürür (metni sonradan değişebilsin, satır gizlenebilsin).</summary>
    private static Label Row(TableLayoutPanel g, string label, Control c, Control? hint = null)
    {
        int r = g.RowCount++;
        g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var lbl = new Label { Text = label, AutoSize = true, ForeColor = Theme.TextSoft, Padding = new Padding(0, 7, 16, 0) };
        g.Controls.Add(lbl, 0, r);
        // Denetim her zaman kendi boyunu koruyan bir sütun içinde: tabloya doğrudan konunca birden çok
        // sütuna yayılan kutu (açılır liste, sayı kutusu) sıfır genişliğe sıkışıp görünmez oluyordu.
        // Açıklama denetimin altına (dar pencerede yanda kelime kelime kırılıyordu).
        var col = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(3, 3, 3, 0),
        };
        c.Margin = new Padding(0, 0, 0, hint is null ? 8 : 0);
        col.Controls.Add(c);
        if (hint is not null)
        {
            hint.Padding = new Padding(0, 2, 0, 0);
            hint.Margin = new Padding(0, 0, 0, 8);
            hint.Font = Theme.Small;
            col.Controls.Add(hint);
        }
        g.Controls.Add(col, 1, r);
        g.SetColumnSpan(col, 2);
        return lbl;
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
        if (!_pages.ContainsKey(name)) return;
        _page = name;
        _pagesHost.SuspendLayout();
        foreach (var (n, p) in _pages) p.Visible = n == name;
        _pagesHost.ResumeLayout();
        foreach (var (n, b) in _nav) b.Selected = n == name;
        // Sayfa açılınca ilk kutu seçili (mavi) görünmesin: odak menü düğmesinde kalsın.
        if (_nav.TryGetValue(name, out var navBtn)) ActiveControl = navBtn;
        if (name == PHome) UpdateDashboard();
        // Kayıt'ta ayar yok; kelime listeleri kendi bilgi satırında kaydedildiğini gösterir.
        if (_saveBar is not null) _saveBar.Visible = name is not (PLog or PWords);
    }

    private Control? _saveBar;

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
        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 76, ColumnCount = 7, RowCount = 1, Padding = new Padding(28, 18, 28, 10) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _startBtn.Margin = Padding.Empty;
        foreach (var b in new[] { _evrenBtn, _muteBtn, _testBtn, _hideBtn }) { b.Height = 40; b.Margin = new Padding(10, 0, 0, 0); }
        top.Controls.Add(_startBtn, 0, 0);
        top.Controls.Add(_status, 1, 0);
        top.Controls.Add(_evrenBtn, 3, 0);
        top.Controls.Add(_muteBtn, 4, 0);
        top.Controls.Add(_testBtn, 5, 0);
        top.Controls.Add(_hideBtn, 6, 0);
        _evrenBtn.Click += (_, _) => _audio?.ReturnToEvren();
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
        var cable = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty };
        cable.Controls.AddRange(new Control[] { _cableWarn, _cableLink });
        Row(ses, "", cable);
        Section(ses, "Gecikme ve seviye");
        Row(ses, "Gecikme (ms)", _delay, Hint("kelimenin tanınması için ses ve görüntü bu kadar bekletilir"));
        Row(ses, "", _gameOn);
        Row(ses, "Yayına giden uygulamalar", Flow(_apps, _appsRefresh),
            Hint("İşaretli olanların sesi yayına gider. İşareti kaldırılan (ör. Spotify) kulaklıkta duyulur, yayına ve hoparlör sansürüne gitmez.\n" +
                 "Listede o an oyun sesi cihazında ses çalan uygulamalar görünür; yoksa uygulamayı açıp Yenile'ye basın.\n" +
                 (AppLoopback.Supported ? "Windows 11 gerekir. Yayın sürerken değiştirilirse hemen uygulanır."
                                        : "BU WINDOWS'TA ÇALIŞMAZ (Windows 11 gerekir): bütün uygulamaların sesi yayına gider. " +
                                          "Spotify'ı çıkarmak için Windows ses ayarlarında onu başka bir çıkışa yönlendirin.")));
        // Windows 10'da uygulama seçimi çalışmaz: liste işe yarıyormuş gibi görünmesin.
        _gameOn.CheckedChanged += (_, _) => _apps.Enabled = _appsRefresh.Enabled = _gameOn.Checked && AppLoopback.Supported;
        if (!AppLoopback.Supported) _apps.Enabled = _appsRefresh.Enabled = false;
        _appsRefresh.Click += (_, _) => RefreshApps();
        _game.SelectedIndexChanged += (_, _) => RefreshApps();
        _apps.ItemCheck += (_, e) =>
        {
            if (_appsFilling) return;
            var name = (string)_apps.Items[e.Index];
            if (e.NewValue == CheckState.Checked) _excludedNames.Remove(name); else _excludedNames.Add(name);
        };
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
                                     "Bu seçenek yalnız yakalanan monitörün köşesine görünmez 1 piksel koyup Windows'u çizmeye zorlar."));
        Row(gor, "", _vram);
        Row(gor, "", Hint($"TikTok LIVE Studio: Kaynak ekle → Pencere yakalama → \"{DelayedVideo.WindowTitle}\".\n" +
                          "En akıcısı oyunu \"kenarlıksız pencere\" modunda çalıştırmak. Tam ekran oyun pencere olarak görüntü vermezse\n" +
                          "oyunun monitörü otomatik yakalanır; oyundan çıkınca görüntü donar, masaüstü yayına gitmez."));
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
        _engine.Items.AddRange(new object[] { "Whisper (önerilen; küfürleri tanır)", "Vosk (hafif; küfürlerin çoğunu bilmez)",
                                              "EVREN bulut (ekran kartı kullanmaz; kredi harcar)" });
        _wModel.Items.AddRange(AppConfig.WhisperModels.Select(WhisperModels.Label).Cast<object>().ToArray());
        Section(san, "Konuşma tanıma");
        Row(san, "Tanıma motoru", _engine);
        _evrenKeyLbl = Row(san, "EVREN API anahtarı", _evrenKey, Hint("Yalnız bu Windows kullanıcısı için şifreli saklanır. Bulutta tanıma oyunun fps'ini etkilemez;\n" +
                                                         "ses dakikası başına kredi harcar (hafta içi 09–18 arası 2 katı). EVREN'e ulaşılamazsa yerel Whisper'a geçilir."));
        _wModelRowLbl = Row(san, "Whisper modeli", _wModel);
        Row(san, "", _wGpu);
        _censorScope.Items.AddRange(new object[] { "Bütün hoparlör sesi", "Yalnız Discord (oyun sesi kesilmez)" });
        Row(san, "Hoparlör sansürü kapsamı", _censorScope, Hint("Yalnız Discord: tanıyıcı yalnız Discord'u dinler, bip yalnız Discord sesine uygulanır;\n" +
                                                                 "müzik/efektte yanlış bip olmaz, yük ve kredi düşer. Windows 11 gerekir."));
        Row(san, "", _censorGame, Hint("Hoparlörden gelen konuşmaları da tanır ve yayında bip'ler; siz normal duyarsınız. Ses sayfasında \"Oyun sesi\" açık olmalı.\n" +
                                       "İkinci bir tanıyıcı çalışır: Whisper'da ekran kartı yükü, EVREN'de kredi yaklaşık iki katına çıkar. Müzik ve efektlerde yanlış bip olabilir."));
        Row(san, "", _logTranscript);
        Row(san, "", Flow(_wModelLbl, _wModelBtn, _wModelBar));
        Row(san, "", Hint("Yayın başlayınca tanıma hızı (Whisper ya da EVREN) ölçülür; önerilen en düşük gecikme Ana Sayfa'da\n" +
                          "\"Tanıma hızı\" kartında ve Kayıt'ta görünür. Gecikmeyi (Ses sayfası) en az bu değere ayarlayın."));
        _gameOn.CheckedChanged += (_, _) => _censorGame.Enabled = _gameOn.Checked; // hoparlör sesi yayına gitmiyorsa sansürü de yok
        _censorGame.CheckedChanged += (_, _) => _censorScope.Enabled = _censorGame.Checked;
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
        var checkW = new Button { Text = "Model sözlüğünde kontrol et", AutoSize = true };
        var addDefault = new Button { Text = "Hazır Türkçe küfür listesini ekle", AutoSize = true };
        addDefault.Click += (_, _) => AddDefaultProfanity();
        checkW.Click += (_, _) => CheckWords();
        _words.TextChanged += (_, _) => CountWords();
        _allow.TextChanged += (_, _) => CountWords();
        var wordsBar = Flow(addDefault, checkW, _wordsInfo);
        wordsBar.Margin = new Padding(0, 10, 0, 0);
        kel.Controls.Add(wordsBar, 0, 1);
        AddPage(PWords, Page(PWords, "Her satıra bir kelime; ekli halleri için kökün sonuna * koyun (ör. kelime*). Masum kelimeleri (götür*, ama) sağa yazın.", kel));

        // Kısayollar
        var keys = Grid();
        Section(keys, "Kısayollar");
        foreach (var (action, label) in HotkeyActions)
        {
            var box = new TextBox { Width = 200, ReadOnly = true };
            box.KeyPress += (_, e) => e.Handled = true; // salt okunur kutuya basılan tuş "ding" çalmasın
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
        // Odak kayıttayken basılan tuş (ör. bas-konuş tuşu) salt okunur kutuda Windows uyarı sesi çalıyordu.
        _log.KeyPress += (_, e) => e.Handled = true;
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
        Row(gen, "", _checkUpdates);
        Section(gen, "Pencere");
        Row(gen, "", _toTray);
        Section(gen, "Vosk (eski, hafif motor)");
        Row(gen, "Konuşma modeli", Flow(_modelLbl, _modelBtn, _modelBar));
        _modelBtn.Click += async (_, _) => await DownloadModel();
        _cableLink.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(_cableLink.Text) { UseShellExecute = true });
        AddPage(PSettings, Page(PSettings, "Program açılışı ve diğer ayarlar", gen));

        // ---- alt çubuk
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(28, 6, 28, 12), FlowDirection = FlowDirection.RightToLeft };
        bottom.Controls.Add(_saveNote);
        _saveBar = bottom;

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
        _qModelLbl = QLabel("Whisper modeli");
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
            Text = "Değişiklikler otomatik kaydedilir ve hemen uygulanır; motor ya da model değişirse yayın birkaç saniyeliğine yeniden başlar." };
        foreach (var c in new Control[] { Heading("Hızlı ayarlar"), delayHead, _qDelay, QLabel("Sansür sesi"), segs,
                                          QLabel("Tanıma motoru"), _qEngine, _qModelLbl, _qModel, QLabel("Görüntü kaynağı"), _qSource, qHint })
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
            if (_audio is not null) { _delayApply.Stop(); _delayApply.Start(); }
        };
        _delayApply.Tick += (_, _) => ApplyDelayLive();
        _censorMode.SelectedIndexChanged += (_, _) =>
        {
            for (int i = 0; i < _qSounds.Length; i++) _qSounds[i].Selected = i == _censorMode.SelectedIndex;
        };
        _qEngine.Items.AddRange(new object[] { "Whisper (yerel)", "Vosk (hafif)", "EVREN (bulut)" });
        _qEngine.SelectedIndexChanged += (_, _) => { if (!_syncing && _qEngine.SelectedIndex >= 0) _engine.SelectedIndex = _qEngine.SelectedIndex; };
        _engine.SelectedIndexChanged += (_, _) => { _syncing = true; _qEngine.SelectedIndex = _engine.SelectedIndex; _syncing = false; };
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
}
