using JourCensored.Audio;
using JourCensored.Video;
using JourCensored.UI.Controls;

namespace JourCensored.UI;
public sealed partial class MainForm
{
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

    /// <summary>Seçili ayarlarla başlatılamıyorsa nedeni (model yok, anahtar yok); yoksa null.</summary>
    private (string Title, string Message, string Page)? StartBlocker()
    {
        if (SelectedEngine == "whisper" && !WhisperModels.IsDownloaded(_base, SelectedWhisperModel))
            return ("Model yok", "Önce Sansür sayfasından Whisper modelini indirin.", PCensor);
        if (SelectedEngine == "evren" && !HasEvrenKey)
            return ("Anahtar yok", "EVREN için Sansür sayfasına API anahtarını girin.", PCensor);
        if (SelectedEngine == "vosk" && !ModelReady)
            return ("Model yok", "Önce Ayarlar sayfasından Vosk konuşma modelini indirin.", PSettings);
        return null;
    }

    private void StartAll(bool quiet)
    {
        if (_audio is not null || _video is not null || _starting) return;
        // Güncelleme inerken (program birazdan kapanacak) veya sihirbaz açıkken başlatma.
        if (_updating || _wizardOpen) return;
        if (StartBlocker() is { } b)
        {
            Warn(b.Title, b.Message, quiet, b.Page);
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
        CrashGuard.MarkSession("başlatılıyor (" + SelectedEngine switch
        {
            "whisper" => $"Whisper {SelectedWhisperModel}, {(_wGpu.Checked ? "ekran kartı" : "işlemci")}",
            "evren" => "EVREN bulut",
            _ => "Vosk",
        } + (_censorGame.Checked && _gameOn.Checked ? " + hoparlör" : "") + $", kaynak {_cfg.CaptureTarget})");
        _startBtn.Enabled = false;
        _status.Set("Başlatılıyor…", StatusPill.State.Busy);
        _asrMs = _asrRecMs = null;
        _asrName = null;
        _unfocusedWarned = false;
        _lastBeeps = 0;
        _lastBeepAt = null;
        if (!quiet) ShowPage(PHome);
        var cfg = _cfg.Clone();
        _runCfg = cfg; // ses ve görüntü bu nesneyi paylaşır; canlı değişiklikler buna yazılır

        Task.Run(() =>
        {
            AudioEngine? audio = null;
            try
            {
                _stopTask?.Wait(); // önceki Durdur bitmeden ikinci model yüklenmesin
                audio = new AudioEngine(cfg, Log, SecretStore.Unprotect(cfg.EvrenKey));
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
            try { _keepAlive = new Video.CompositionKeepAlive(() => video.SourceScreen); }
            catch (Exception e) { Log($"UYARI: Akıcı yakalama açılamadı: {e.Message}"); }
        }
        _lastFpsLog = DateTime.Now;
        // Yalnız bu oturum hâlâ çalışıyorsa durdur: Durdur'dan sonra kapanan eski motorun geç gelen
        // bildirimi, bu arada başlatılan yeni oturumu durdurmasın.
        void StopIfCurrent() { if (ReferenceEquals(_audio, audio)) StopAll(); }
        audio.Stopped += () => TryUi(StopIfCurrent);
        video.Failed += _ => TryUi(StopIfCurrent);
        _startBtn.Text = StopText;
        _startBtn.Enabled = _muteBtn.Enabled = _testBtn.Enabled = _hideBtn.Enabled = true;
        _hideBtn.Text = video.WindowHidden ? "Görüntüyü göster" : "Görüntüyü gizle";
        SetLiveStatus(muted: false);
        _startBtn.Kind = RoundButton.Style.Neutral;
        UpdateDashboard();
        _tray.Text = "Jour Censored — YAYINDA";
        CrashGuard.MarkSession("yayında (" + (_cfg.AsrEngine switch { "vosk" => "Vosk", "evren" => "EVREN bulut", _ => $"Whisper {_cfg.WhisperModel}" }) + ")");
        Log("Çalışıyor. Live Studio'da Pencere yakalama → \"" + DelayedVideo.WindowTitle + "\" seçili olmalı.");
        if (!audio.Running) StopIfCurrent(); // ses cihazı başlarken durduysa bildirimi kaçmış olabilir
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

    /// <summary>Gecikme kutusu/kaydırıcısı durulunca uygular: sürüklerken her adımda ses kesilmesin.</summary>
    private readonly System.Windows.Forms.Timer _delayApply = new() { Interval = 600 };

    /// <summary>Yayın sürerken gecikme değiştiyse hemen uygular (Durdur → Başlat gerekmez).</summary>
    private void ApplyDelayLive()
    {
        _delayApply.Stop();
        if (_audio is not { } a || _video is not { } v) return;
        int ms = (int)_delay.Value, old = a.DelayMs;
        if (ms == old) return;
        // Önce görüntü: artışta halka büyür; bellek yetmezse ikisi de eski gecikmede kalır.
        if (!v.SetDelay(ms))
        {
            _delay.Value = Clamp(_delay, old);
            if (_cfg.DelayMs != old) { _cfg.DelayMs = old; try { _cfg.Save(_cfgPath); } catch { } }
            return;
        }
        a.SetDelay(ms);
        _cfg.DelayMs = ms;
        try { _cfg.Save(_cfgPath); } catch { }
        SetLiveStatus(a.Muted);
        double diff = Math.Abs(ms - old) / 1000.0;
        Log($"Gecikme {old} → {ms} ms. " + (ms > old
            ? $"Ses ve görüntü {diff:0.0} sn duraklayıp yeni gecikmeyle sürüyor."
            : $"Aradaki {diff:0.0} sn yayına çıkmadan atlandı."));
        if (_asrRecMs is int rec && ms < rec)
            Log($"UYARI: {_asrName ?? "Konuşma tanıma"} bu hızda en az {rec} ms gecikme istiyor; küfrün başı kaçabilir.");
    }

    private void ToggleMute()
    {
        if (_audio is null) return;
        bool muted = _audio.ToggleMute();
        _muteBtn.Text = MuteText(muted);
        _muteBtn.Kind = muted ? RoundButton.Style.Alert : RoundButton.Style.Secondary;
        SetLiveStatus(muted);
        // Balon bildirimi yok: Windows bildirim sesi çalar (oyun sesi cihazından yayına da gider).
        _tray.Text = muted ? "Jour Censored — SUSTURULDU" : "Jour Censored — YAYINDA";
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
            case "return_evren" when pressed: _audio?.ReturnToEvren(); break;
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
}
