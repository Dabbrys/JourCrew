using JourCensored.UI.Controls;

namespace JourCensored.UI;
public sealed partial class MainForm
{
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
            var time = DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            bool beep = msg.StartsWith("[BİP]", StringComparison.Ordinal);
            bool warn = msg.StartsWith("UYARI", StringComparison.Ordinal) || msg.StartsWith("HATA", StringComparison.Ordinal);
            var color = beep ? Theme.BeepText : warn ? Theme.Warn : Theme.Text;
            _log.SelectionStart = _log.TextLength;
            _log.SelectionLength = 0;
            _log.SelectionColor = color;
            _log.AppendText($"{time}  {msg}\n");
            if (beep) _lastBeepAt = DateTime.Now;
            if (AsrSpeed.Match(msg) is { Success: true } m)
            {
                _asrMs = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                _asrRecMs = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                // O anki gecikmeyle karşılaştır (yayın sürerken değişmiş olabilir).
                if (_audio is not null && _cfg.DelayMs < _asrRecMs)
                    Log($"UYARI: Gecikme {_cfg.DelayMs} ms; Whisper bu hızda küfrün başını kaçırabilir. Gecikmeyi en az {_asrRecMs} ms yapın ya da daha hızlı model seçin.");
            }
            // Ana sayfada yalnız önemli olaylar: ayrıntılı tanı ve "Duyulan" satırları Kayıt'ta kalır.
            if (!msg.StartsWith(' ') && !msg.StartsWith("Duyulan", StringComparison.Ordinal))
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
}
