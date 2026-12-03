using System.Diagnostics;
using JourCensored.Audio;
using JourCensored.Video;
using JourCensored.UI.Controls;

namespace JourCensored.UI;

/// <summary>Sihirbazın seçtikleri; yalnız Bitir'de ana pencereye uygulanır (İptal hiçbir şeyi değiştirmez).</summary>
public sealed record WizardResult(string Mic, string Game, string Output, string WhisperModel, bool Gpu,
                                  string SourceValue, bool HideView, bool AddDefaultList, bool StartNow);

/// <summary>İlk kurulum: VB-Cable, ses, Whisper, görüntü, kelimeler, Live Studio. 6 adım.</summary>
public sealed class SetupWizard : Form
{
    private const string DefaultDevice = "(Windows varsayılanı)";
    private static readonly string[] StepNames = { "VB-Cable", "Ses", "Konuşma tanıma", "Görüntü", "Kelimeler", "Live Studio" };

    private readonly string _base;
    private readonly AppConfig _cfg;
    private readonly IReadOnlyList<(string Label, string Value)> _sources;
    private readonly Panel[] _steps = new Panel[6];
    private readonly Label[] _stepLabels = new Label[6];
    private int _step;

    private readonly RoundButton _back = new() { Text = "Geri", Size = new Size(100, 38) };
    private readonly RoundButton _next = new(RoundButton.Style.Primary) { Text = "İleri", Size = new Size(120, 38) };
    private readonly RoundButton _cancel = new() { Text = "İptal", Size = new Size(100, 38) };

    // 1
    private readonly Label _cableState = new() { AutoSize = true, Font = Theme.Strong, MaximumSize = new Size(470, 0) };
    // 2
    private readonly ComboBox _mic = Combo(), _game = Combo(), _out = Combo();
    // 3
    private readonly ComboBox _model = Combo();
    private readonly CheckBox _gpu = new() { Text = "Ekran kartını kullan", AutoSize = true, Checked = true };
    private readonly Label _gpuInfo = Info("");
    private readonly Label _modelState = new() { AutoSize = true, Font = Theme.Strong };
    private readonly RoundButton _download = new() { Text = "Modeli indir", AutoSize = true };
    private readonly ProgressBar _bar = new() { Width = 300, Height = 10, Visible = false };
    private bool _downloading;
    // 4
    private readonly ComboBox _source = Combo();
    private readonly CheckBox _hide = new() { Text = "Yayın Görüntüsü penceresini gizle", AutoSize = true };
    private readonly Label _sourceInfo = Info("");
    // 5
    private readonly CheckBox _addList = new() { Text = "Hazır Türkçe küfür listesini ekle (önerilen)", AutoSize = true, Checked = true };
    // 6
    private readonly CheckBox _startNow = new() { Text = "Bitirince sansürü başlat", AutoSize = true, Checked = true };

    public WizardResult? Result { get; private set; }

    public SetupWizard(string baseDir, AppConfig cfg, IReadOnlyList<(string Label, string Value)> sources)
    {
        _base = baseDir;
        _cfg = cfg;
        _sources = sources;
        if (Theme.AppIcon(32) is { } icon) Icon = icon;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Jour Censored — Kurulum sihirbazı";
        ClientSize = new Size(860, 560);
        MinimumSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterParent;
        Font = Theme.Base;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        ShowInTaskbar = false;
        MaximizeBox = MinimizeBox = false;

        BuildSteps();
        BuildChrome();
        Theme.Apply(this);
        ResumeLayout(false);
        FillDevices();
        FillModels();
        FillSources();
        ShowStep(0);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(Handle);
    }

    private static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 470 };
    private static Label Info(string t) => new() { Text = t, AutoSize = true, ForeColor = Theme.Muted, MaximumSize = new Size(500, 0), Margin = new Padding(0, 4, 0, 12) };
    private static Label Title(string t) => new() { Text = t, AutoSize = true, Font = Theme.H1, Margin = new Padding(0, 0, 0, 6) };
    private static Label Field(string t) => new() { Text = t, AutoSize = true, ForeColor = Theme.TextSoft, Margin = new Padding(0, 10, 0, 4) };

    private static Panel Step(params Control[] cs)
    {
        var f = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Visible = false };
        f.Controls.AddRange(cs);
        return f;
    }

    private void BuildSteps()
    {
        var recheck = new RoundButton { Text = "Yeniden kontrol et", AutoSize = true, Margin = new Padding(0, 0, 10, 0) };
        recheck.Click += (_, _) => FillDevices();
        var site = new RoundButton { Text = "VB-Cable'ı indir (vb-audio.com)", AutoSize = true };
        site.Click += (_, _) => Process.Start(new ProcessStartInfo("https://vb-audio.com/Cable/") { UseShellExecute = true });
        var row1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        row1.Controls.AddRange(new Control[] { recheck, site });
        _steps[0] = Step(Title("VB-Audio Virtual Cable"),
            Info("Sansürlü ses Live Studio'ya bu ücretsiz sanal kablo üzerinden gider. Kurduktan sonra bilgisayarı yeniden başlatın."),
            _cableState, row1);

        _steps[1] = Step(Title("Ses"),
            Info("Konuşmanızın ve oyun sesinin geldiği cihazlar. Çıkış CABLE Input olmalı."),
            Field("Mikrofon"), _mic, Field("Oyun sesi (oyunu duyduğunuz kulaklık/hoparlör)"), _game, Field("Çıkış"), _out);

        _download.Click += async (_, _) => await Download();
        _model.SelectedIndexChanged += (_, _) => UpdateModelState();
        var dl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
        _modelState.Margin = new Padding(0, 8, 14, 0);
        dl.Controls.AddRange(new Control[] { _modelState, _download });
        _bar.Margin = new Padding(0, 10, 0, 0);
        _steps[2] = Step(Title("Konuşma tanıma (Whisper)"),
            Info("Küfürleri tanıyan model bilgisayarınızda çalışır; sesiniz internete gitmez. Büyük model daha isabetli ama daha yavaştır."),
            Field("Model"), _model, _gpu, _gpuInfo, dl, _bar);

        _source.SelectedIndexChanged += (_, _) => UpdateSourceInfo();
        _steps[3] = Step(Title("Görüntü"),
            Info("Yayına gecikmeli gidecek oyun görüntüsü. Oyunu kenarlıksız pencere modunda çalıştırın; tam ekran oyunlar için \"Oyun yakalama\" seçin."),
            Field("Kaynak"), _source, _hide, _sourceInfo);

        _steps[4] = Step(Title("Yasaklı kelimeler"),
            Info("Hazır liste yaygın Türkçe küfürleri ve ekli hallerini içerir. Sonra Yasaklı Kelimeler sayfasından kendi kelimelerinizi ekleyebilir, " +
                 "masum kelimeleri (ör. götür*) sağdaki izin listesine yazabilirsiniz."),
            _addList);

        _steps[5] = Step(Title("TikTok LIVE Studio"),
            Info("Live Studio'da şunları yapın:"),
            Info($"1. Kaynak ekle → Pencere yakalama → \"{DelayedVideo.WindowTitle}\"; ekranı dolduracak kadar büyütün."),
            Info("2. Mikrofon: CABLE Output (VB-Audio Virtual Cable)."),
            Info("3. Live Studio'nun kendi oyun / masaüstü / sistem sesi yakalamasını KAPATIN (yoksa oyun sesi gecikmesiz de gider)."),
            Info("4. Başka oyun yakalama, ekran yakalama veya gerçek mikrofon kaynağı OLMASIN (sansürsüz ses/görüntü sızar)."),
            Info("Yayından önce: Başlat'a basın, Test bip ile yayın önizlemesinde bip'i duyduğunuzu kontrol edin."),
            _startNow);
    }

    private void BuildChrome()
    {
        var side = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = Theme.Sidebar, Padding = new Padding(20, 24, 12, 16) };
        var list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        for (int i = 0; i < StepNames.Length; i++)
        {
            _stepLabels[i] = new Label { Text = $"{i + 1}.  {StepNames[i]}", AutoSize = true, Margin = new Padding(0, 0, 0, 16) };
            list.Controls.Add(_stepLabels[i]);
        }
        side.Controls.Add(list);
        side.Controls.Add(new Label { Text = "Kurulum", Font = Theme.H2, Dock = DockStyle.Top, Height = 40 });

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(32, 26, 24, 8) };
        foreach (var s in _steps) content.Controls.Add(s);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 64, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 10, 24, 14) };
        _next.Margin = new Padding(10, 0, 0, 0);
        _back.Margin = new Padding(10, 0, 0, 0);
        bottom.Controls.AddRange(new Control[] { _next, _back, _cancel });
        _next.Click += (_, _) => Next();
        _back.Click += (_, _) => ShowStep(_step - 1);
        _cancel.Click += (_, _) => Close();
        AcceptButton = null;

        Controls.Add(content);
        Controls.Add(bottom);
        Controls.Add(side);
    }

    private void ShowStep(int i)
    {
        _step = Math.Clamp(i, 0, _steps.Length - 1);
        for (int k = 0; k < _steps.Length; k++)
        {
            _steps[k].Visible = k == _step;
            _stepLabels[k].ForeColor = k == _step ? Theme.Text : k < _step ? Theme.Ok : Theme.Faint;
            _stepLabels[k].Font = k == _step ? Theme.Strong : Theme.Base;
        }
        _back.Enabled = _step > 0 && !_downloading;
        _next.Text = _step == _steps.Length - 1 ? "Bitir" : "İleri";
        ActiveControl = _next;
    }

    private void Next()
    {
        if (_downloading) return;
        if (_step == 2 && !WhisperModels.IsDownloaded(_base, SelectedModel) &&
            MessageBox.Show(this, "Seçili Whisper modeli indirilmedi. Model olmadan sansür başlamaz.\n\nYine de devam edilsin mi?",
                            "Model", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (_step < _steps.Length - 1) { ShowStep(_step + 1); return; }
        Result = new WizardResult(
            Mic: _mic.SelectedItem as string ?? DefaultDevice,
            Game: _game.SelectedItem as string ?? DefaultDevice,
            Output: _out.SelectedItem as string ?? "",
            WhisperModel: SelectedModel,
            Gpu: _gpu.Checked,
            SourceValue: _source.SelectedIndex >= 0 ? _sources[_source.SelectedIndex].Value : "",
            HideView: _hide.Checked,
            AddDefaultList: _addList.Checked,
            StartNow: _startNow.Checked && WhisperModels.IsDownloaded(_base, SelectedModel));
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_downloading && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; // indirme yarıda kalmasın
            return;
        }
        base.OnFormClosing(e);
    }

    // ---------------------------------------------------------------- adımların verileri
    private void FillDevices()
    {
        List<string> mics, spks;
        try { (mics, spks) = (Devices.Microphones(), Devices.Speakers()); }
        catch { (mics, spks) = (new(), new()); }

        static void Fill(ComboBox cb, IEnumerable<string> items, string wanted, string? fallback)
        {
            cb.Items.Clear();
            cb.Items.AddRange(items.Cast<object>().ToArray());
            var match = cb.Items.Cast<string>().FirstOrDefault(v => wanted.Length > 0 && v.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            cb.SelectedItem = match ?? fallback;
            if (cb.SelectedIndex < 0 && cb.Items.Count > 0) cb.SelectedIndex = 0;
        }

        Fill(_mic, mics.Prepend(DefaultDevice), _cfg.MicDevice, DefaultDevice);
        Fill(_game, spks.Prepend(DefaultDevice), _cfg.GameDevice, DefaultDevice);
        var cable = spks.FirstOrDefault(s => s.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));
        // Sihirbazda çıkış her zaman CABLE Input'a çekilir (varsa).
        Fill(_out, spks, cable ?? _cfg.OutputDevice, cable);

        bool ok = cable is not null;
        _cableState.Text = ok ? "✓  VB-Cable kurulu: " + cable : "!  VB-Cable bulunamadı. İndirip kurun, bilgisayarı yeniden başlatın, sonra \"Yeniden kontrol et\".";
        _cableState.ForeColor = ok ? Theme.Ok : Theme.Warn;
    }

    private string SelectedModel => AppConfig.WhisperModels[Math.Max(0, _model.SelectedIndex)];

    private void FillModels()
    {
        _model.Items.AddRange(AppConfig.WhisperModels.Select(WhisperModels.Label).Cast<object>().ToArray());
        string gpuName = "";
        bool discrete = false, strong = false;
        try
        {
            using var a = D3D.HighPerformanceAdapter();
            if (a is not null)
            {
                var d = a.Description1;
                gpuName = d.Description;
                discrete = d.VendorId is 0x10DE or 0x1002 && (long)d.DedicatedVideoMemory >= 3L << 30;
                // En büyük model kartı oyun + yayın görüntüsüyle paylaşır; orta kartta (ör. 8 GB) yayın fps'i oynuyordu.
                strong = discrete && (ulong)d.DedicatedVideoMemory >= 10UL << 30;
            }
        }
        catch { }
        // Ekran kartı varsa önerilen model; yoksa hızlı model. Daha önce seçilmiş/indirilmiş model varsa o kalır.
        string pick = WhisperModels.IsDownloaded(_base, _cfg.WhisperModel) ? _cfg.WhisperModel : strong ? "large-v3-turbo" : discrete ? "small" : "base";
        _model.SelectedIndex = Math.Max(0, Array.IndexOf(AppConfig.WhisperModels, pick));
        _gpu.Checked = _cfg.WhisperGpu;
        _gpuInfo.Text = gpuName.Length == 0
            ? "Ekran kartı bilgisi okunamadı."
            : strong ? $"Ekran kartı: {gpuName}. {WhisperModels.Label("large-v3-turbo")} önerilir; gecikme 3000 ms."
            : discrete ? $"Ekran kartı: {gpuName}. {WhisperModels.Label("small")} önerilir (oyun ve yayın görüntüsüne ekran kartında yer kalsın); gecikme 3000 ms."
                       : $"Ekran kartı: {gpuName}. Güçlü ayrı ekran kartı görünmüyor: \"Hızlı\" model ve 3000 ms gecikme önerilir.";
        UpdateModelState();
    }

    private void UpdateModelState()
    {
        bool ready = WhisperModels.IsDownloaded(_base, SelectedModel);
        _modelState.Text = ready ? "✓  Model hazır" : "Model indirilmedi";
        _modelState.ForeColor = ready ? Theme.Ok : Theme.Warn;
        _download.Visible = !ready;
    }

    private async Task Download()
    {
        _downloading = true;
        _download.Enabled = _model.Enabled = _next.Enabled = _back.Enabled = _cancel.Enabled = false;
        _bar.Visible = true;
        try
        {
            await WhisperModels.DownloadAsync(_base, SelectedModel, new Progress<double>(p => _bar.Value = (int)(p * 100)), CancellationToken.None);
        }
        catch (Exception e)
        {
            MessageBox.Show(this, $"{e.Message}\n\nİnternet bağlantınızı ve antivirüsünüzü kontrol edip tekrar deneyin.",
                            "İndirme hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        _downloading = false;
        _bar.Visible = false;
        _download.Enabled = _model.Enabled = _next.Enabled = _back.Enabled = _cancel.Enabled = true;
        UpdateModelState();
    }

    private void FillSources()
    {
        _source.Items.AddRange(_sources.Select(s => (object)s.Label).ToArray());
        int idx = -1;
        for (int i = 0; i < _sources.Count; i++) if (_sources[i].Value == _cfg.CaptureTarget) idx = i;
        if (idx < 0) idx = _sources.ToList().FindIndex(s => s.Value.StartsWith("monitor:", StringComparison.Ordinal));
        if (idx < 0 && _sources.Count > 0) idx = 0;
        _source.SelectedIndex = idx;
        _hide.Checked = _cfg.VideoWindowHidden;
        UpdateSourceInfo();
    }

    private void UpdateSourceInfo()
    {
        var v = _source.SelectedIndex >= 0 ? _sources[_source.SelectedIndex].Value : "";
        bool screen = v.StartsWith("game:", StringComparison.Ordinal) || v.StartsWith("monitor:", StringComparison.Ordinal);
        if (screen) _hide.Checked = true;
        _sourceInfo.Text = screen
            ? "Ekran yakalanırken Yayın Görüntüsü penceresi gizli olmalı; yoksa görüntü kendini tekrar tekrar yakalar."
            : "Pencere yakalamada Yayın Görüntüsü oyunun arkasında açık kalabilir; isterseniz gizleyin.";
    }
}
