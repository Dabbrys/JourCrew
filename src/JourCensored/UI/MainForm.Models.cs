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
        bool whisper = SelectedEngine == "whisper";
        // EVREN durursa yerel Whisper'a geçilir: model ayarları onun için de açık kalır.
        _wModel.Enabled = _wGpu.Enabled = SelectedEngine != "vosk";
        _logTranscript.Enabled = SelectedEngine != "vosk";
        _evrenKey.Enabled = SelectedEngine == "evren";
        _grammar.Enabled = SelectedEngine == "vosk";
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
}
