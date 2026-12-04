using JourCensored.Audio;
namespace JourCensored.UI;
public sealed partial class MainForm
{
    // ------------------------------------------------------------------ Whisper
    private string SelectedEngine => _engine.SelectedIndex switch { 1 => "vosk", 2 => "evren", _ => "whisper" };
    private static int EngineIndex(string engine) => engine switch { "vosk" => 1, "evren" => 2, _ => 0 };
    private bool HasEvrenKey => SecretStore.Unprotect(_cfg.EvrenKey).Length > 0 || _evrenKey.Text.Trim().Length > 0;
    private string SelectedWhisperModel => AppConfig.WhisperModels[Math.Max(0, _wModel.SelectedIndex)];

    private void UpdateWhisperState()
    {
        string engine = SelectedEngine;
        bool evren = engine == "evren", vosk = engine == "vosk";
        // EVREN durursa yerel Whisper'a geçilir: Whisper satırları EVREN'de "yedek" olarak kalır, Vosk'ta gizlenir.
        _wModel.Enabled = _wGpu.Enabled = _logTranscript.Enabled = !vosk;
        _evrenKey.Enabled = evren;
        _grammar.Enabled = vosk;
        if (_evrenKeyLbl is not null) SetRowVisible(_evrenKeyLbl, _evrenKey, evren);
        if (_wModelRowLbl is not null)
        {
            SetRowVisible(_wModelRowLbl, _wModel, !vosk);
            _wModelRowLbl.Text = evren ? "Yedek Whisper modeli" : "Whisper modeli";
        }
        _wGpu.Visible = !vosk;
        if (_qModelLbl is not null) _qModelLbl.Visible = _qModel.Visible = engine == "whisper";
        bool ready = WhisperModels.IsDownloaded(_base, SelectedWhisperModel);
        string what = evren ? "Yedek Whisper (EVREN'e ulaşılamazsa)" : "Whisper modeli";
        _wModelLbl.Text = ready ? $"{what}: hazır ✓" : $"{what}: indirilmedi";
        _wModelLbl.ForeColor = ready ? Theme.Ok : evren ? Theme.Warn : Theme.Danger;
        if (_wModelLbl.Parent is { } flow) flow.Visible = !vosk;
        _wModelBtn.Visible = !ready && !vosk;
        UpdateDashboard();
    }

    /// <summary>Row ile eklenmiş satırı (etiket + denetimin sütunu) gizler/gösterir.</summary>
    private static void SetRowVisible(Label label, Control c, bool visible)
    {
        label.Visible = visible;
        if (c.Parent is { } col) col.Visible = visible;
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
}
