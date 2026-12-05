using JourCensored.Audio;
using JourCensored.Video;
using JourCensored.UI.Controls;

namespace JourCensored.UI;
public sealed partial class MainForm
{
    // ------------------------------------------------------------------ değerler
    private static decimal Clamp(NumericUpDown n, double v) => Math.Clamp((decimal)v, n.Minimum, n.Maximum);

    private void LoadValues()
    {
        _loadingValues = true;
        try { LoadValuesCore(); }
        finally { _loadingValues = false; }
    }

    private void LoadValuesCore()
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
        _excludedNames.Clear();
        foreach (var n in AppAudioPlan.ParseNames(_cfg.ExcludeApps)) _excludedNames.Add(Title(n));
        RefreshApps();
        _beepHz.Value = Clamp(_beepHz, _cfg.BeepHz);
        _beepVol.Value = (int)Math.Round(_cfg.BeepVolume * 100);
        _pad.Value = Clamp(_pad, _cfg.PadMs);
        _grammar.Checked = _cfg.GrammarMode;
        _engine.SelectedIndex = EngineIndex(_cfg.AsrEngine);
        _evrenKey.Text = ""; // anahtar gösterilmez; boş bırakılırsa kayıtlı olan kalır
        _evrenKey.PlaceholderText = _cfg.EvrenKey.Length > 0 ? "Kayıtlı (değiştirmek için yenisini yapıştırın)" : "EVREN panelindeki API anahtarını yapıştırın";
        _wModel.SelectedIndex = Math.Max(0, Array.IndexOf(AppConfig.WhisperModels, _cfg.WhisperModel));
        _wGpu.Checked = _cfg.WhisperGpu;
        _logTranscript.Checked = _cfg.LogTranscript;
        _censorGame.Checked = _cfg.CensorGameAudio;
        _censorScope.SelectedIndex = _cfg.CensorGameScope == "discord" ? 1 : 0;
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

    private bool _appsFilling;

    private string ExcludedText() => string.Join(", ", _excludedNames.OrderBy(n => n, StringComparer.OrdinalIgnoreCase));

    private static string Title(string name) => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];

    /// <summary>
    /// Yayına giden uygulamalar listesi: oyun sesi cihazında şu an ses çalanlar + daha önce
    /// çıkarılanlar (kapalı olsalar da işaretsiz görünür). İşaretsiz = yayına gitmez.
    /// </summary>
    private void RefreshApps()
    {
        var running = _game.SelectedItem is string dev ? AppSessions.On(dev) : new List<string>();
        var names = running.Select(n => Title(AppAudioPlan.ParseNames(n).FirstOrDefault() ?? n))
                           .Concat(_excludedNames)
                           .Distinct(StringComparer.OrdinalIgnoreCase)
                           .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        _appsFilling = true;
        try
        {
            _apps.BeginUpdate();
            _apps.Items.Clear();
            foreach (var n in names) _apps.Items.Add(n, !_excludedNames.Contains(n));
        }
        finally
        {
            _apps.EndUpdate();
            _appsFilling = false;
        }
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
        c.ExcludeApps = ExcludedText();
        c.BeepHz = (double)_beepHz.Value;
        c.BeepVolume = _beepVol.Value / 100.0;
        c.PadMs = (double)_pad.Value;
        c.GrammarMode = _grammar.Checked;
        c.AsrEngine = SelectedEngine;
        if (_evrenKey.Text.Trim().Length > 0) c.EvrenKey = SecretStore.Protect(_evrenKey.Text);
        c.WhisperModel = SelectedWhisperModel;
        c.WhisperGpu = _wGpu.Checked;
        c.LogTranscript = _logTranscript.Checked;
        c.CensorGameAudio = _censorGame.Checked;
        c.CensorGameScope = _censorScope.SelectedIndex == 1 ? "discord" : "all";
        foreach (var (action, _) in HotkeyActions) SetHotkey(c, action, (_hkBoxes[action].Tag as string ?? "").Trim());
        c.AutoStart = _autoStart.Checked;
        c.CloseToTray = _toTray.Checked;
        c.CheckUpdates = _checkUpdates.Checked;
        c.Clamp();
        return c;
    }

    /// <param name="auto">Otomatik kayıt: hatalı ayarda pencere açma, alt çubukta göster.</param>
    private bool SaveSettings(bool showStatus, bool quiet = false, bool auto = false)
    {
        var c = Collect();
        bool Fail(string msg, string page)
        {
            if (auto) SetSaveNote("Kaydedilmedi: " + msg, warn: true);
            else Warn("Ayarlar", msg, quiet, page);
            return false;
        }
        foreach (var (action, label) in HotkeyActions)
        {
            var key = HotkeyOf(c, action);
            if (key.Length > 0 && !HotkeyParser.TryParse(key, out _, out _))
                return Fail($"Kısayol geçersiz ({label}): {key}", PKeys);
        }
        var dup = HotkeyMatcher.Duplicates(HotkeyActions.Select(a => HotkeyOf(c, a.Action)));
        if (dup.Count > 0)
            return Fail($"Aynı kısayol birden çok işleve atanmış: {string.Join(", ", dup)}", PKeys);
        if (c.CensorMode == "sound" && !File.Exists(c.CensorSound))
            return Fail("Sansür ses dosyası bulunamadı. Gözat… ile bir WAV dosyası seçin.", PCensor);
        if (_video?.WindowLocation is Point p) { c.VideoWindowX = p.X; c.VideoWindowY = p.Y; }
        _cfg = c;
        _cfg.Save(_cfgPath);
        try { if (_winStart.Enabled && _winStart.Checked != AutoStart.IsEnabled()) AutoStart.Set(_winStart.Checked); }
        catch (Exception e) { Log($"UYARI: Otomatik başlatma ayarlanamadı: {e.Message}"); }
        if (_evrenKey.Text.Length > 0)
        {
            _evrenKey.Text = "";
            _evrenKey.PlaceholderText = "Kayıtlı (değiştirmek için yenisini yapıştırın)";
        }
        _poller?.SetBindings(Bindings(_cfg));
        _muteBtn.Text = MuteText(_audio?.Muted == true);
        ApplyDelayLive();
        ApplyLive();
        SetSaveNote($"Ayarlar otomatik kaydedildi ({DateTime.Now:HH:mm:ss}).", warn: false);
        if (showStatus && _audio is null) _status.Set("Ayarlar kaydedildi", StatusPill.State.Idle);
        return true;
    }

    // ------------------------------------------------------------------ otomatik kayıt ve canlı uygulama
    private readonly System.Windows.Forms.Timer _autoSave = new() { Interval = 600 };
    private readonly System.Windows.Forms.Timer _wordsSave = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _restart = new() { Interval = 1500 };
    private readonly Label _saveNote = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 10, 0, 0),
                                               Text = "Ayarlar otomatik kaydedilir ve yayın sürerken hemen uygulanır." };
    private bool _loadingValues;
    // Ayar dosyasından anlaşılmayan yeniden başlatma nedenleri (uygulama listesi, Vosk kelimeleri).
    private readonly List<string> _pendingRestart = new();
    /// <summary>Çalışan yayının ayarları (ses ve görüntü bunu paylaşır); canlı uygulananlar buna yazılır.</summary>
    private AppConfig? _runCfg;

    private void SetSaveNote(string text, bool warn)
    {
        _saveNote.Text = text;
        _saveNote.ForeColor = warn ? Theme.Warn : Theme.Muted;
    }

    /// <summary>Ayar sayfalarındaki her denetim değişince kısa bir beklemeden sonra kaydet ve uygula.</summary>
    private void WireAutoSave()
    {
        void Changed()
        {
            if (_loadingValues || _appsFilling) return;
            _autoSave.Stop();
            _autoSave.Start();
        }
        void Walk(Control root)
        {
            foreach (Control c in root.Controls)
            {
                switch (c)
                {
                    case NumericUpDown n: n.ValueChanged += (_, _) => Changed(); break;
                    case CheckedListBox l: l.ItemCheck += (_, _) => Changed(); break;
                    case ComboBox cb: cb.SelectedIndexChanged += (_, _) => Changed(); break;
                    case CheckBox ch: ch.CheckedChanged += (_, _) => Changed(); break;
                    case TrackBar t: t.ValueChanged += (_, _) => Changed(); break;
                    // Anahtar yarım yazılıyken kaydedilmesin: kutudan çıkınca ya da Enter'da.
                    case TextBox tb when ReferenceEquals(tb, _evrenKey):
                        tb.Leave += (_, _) => { if (tb.Text.Trim().Length > 0) Changed(); };
                        tb.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && tb.Text.Trim().Length > 0) Changed(); };
                        break;
                    case TextBox tb: tb.TextChanged += (_, _) => Changed(); break;
                }
                Walk(c);
            }
        }
        foreach (var page in new[] { PAudio, PVideo, PCensor, PKeys, PSettings })
            if (_pages.TryGetValue(page, out var p)) Walk(p);
        _autoSave.Tick += (_, _) => { _autoSave.Stop(); SaveSettings(showStatus: false, quiet: true, auto: true); };

        // Kelime listeleri de yazarken kaydedilir (Whisper/EVREN ~1 sn içinde yeniden okur).
        void WordsChanged() { if (!_loadingValues) { _wordsSave.Stop(); _wordsSave.Start(); } }
        _words.TextChanged += (_, _) => WordsChanged();
        _allow.TextChanged += (_, _) => WordsChanged();
        _wordsSave.Tick += (_, _) => { _wordsSave.Stop(); SaveWords(); };

        _restart.Tick += (_, _) => RestartForSettings();
    }

    /// <summary>
    /// Yayın sürerken: durmadan uygulanabilenleri uygula; ses/görüntü hattını baştan kurmayı
    /// gerektirenler değiştiyse yayını kendisi yeniden başlatır (ayarlar art arda değişirken bir kez).
    /// </summary>
    private void ApplyLive()
    {
        if (_audio is not { } a || _video is not { } v || _runCfg is not { } run) return;
        var c = _cfg;
        bool appsOk = a.ApplyLive(c);
        v.ApplyLive(c.VideoOffsetMs, c.ShowCursor);
        if (!appsOk) ScheduleRestart("yayına giden uygulamalar");
        else if (LiveSettings.RestartReasons(run, c).Count > 0) ScheduleRestart(null);
    }

    /// <summary>Yeniden başlatmayı biraz ertele: art arda değişen ayarlar tek yeniden başlatmada toplansın.</summary>
    private void ScheduleRestart(string? reason)
    {
        if (reason is not null && !_pendingRestart.Contains(reason)) _pendingRestart.Add(reason);
        _restart.Stop();
        _restart.Start();
    }

    private void RestartForSettings()
    {
        _restart.Stop();
        if (_starting) { _restart.Start(); return; } // başlatma bitsin, sonra yeni ayarlarla
        if (_audio is null || _video is null || _runCfg is not { } run) { _pendingRestart.Clear(); return; }
        var why = LiveSettings.RestartReasons(run, _cfg).Concat(_pendingRestart).ToList(); // ayar bu arada geri alınmış olabilir
        _pendingRestart.Clear();
        if (why.Count == 0) return;
        // Yeni ayarlarla başlatılamayacaksa (model inmemiş, anahtar yok…) çalışan yayını durdurma.
        string? blocked = StartBlocker()?.Message ??
                          (_updating || _wizardOpen ? "güncelleme ya da kurulum sihirbazı sürüyor" : null) ??
                          (string.IsNullOrEmpty(_cfg.CaptureTarget) ? "görüntü kaynağı seçili değil" : null);
        if (blocked is not null)
        {
            Log($"UYARI: Ayar değişikliği ({string.Join(", ", why)}) uygulanamadı: {blocked} Yayın eski ayarlarla sürüyor.");
            return;
        }
        Log($"Ayar değişti ({string.Join(", ", why)}); yayın yeniden başlatılıyor, birkaç saniye sessiz kalır…");
        StopAll();
        StartAll(quiet: true);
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
        if (!hasCable) Log("UYARI: VB-Audio Virtual Cable bulunamadı. Ses sayfasındaki bağlantıdan kurun.");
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
}
