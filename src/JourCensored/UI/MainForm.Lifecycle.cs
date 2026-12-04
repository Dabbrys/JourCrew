namespace JourCensored.UI;
public sealed partial class MainForm
{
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
        var sources = _source.Items.Cast<string>().Zip(_sourceValues).Where(p => !p.First.EndsWith("(şu an kapalı)", StringComparison.Ordinal)).ToList();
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
        if (SelectedEngine != "evren") _engine.SelectedIndex = 0; // Whisper (EVREN seçiliyse kalsın)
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
