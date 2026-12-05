namespace JourCensored.UI;
public sealed partial class MainForm
{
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
        _wordsInfo.Text += " — kaydedildi";
        if (_audio is not { } a) return;
        if (a.ReloadsWordsLive) _wordsInfo.Text += ", yaklaşık 1 sn içinde geçerli olur.";
        else
        {
            // Vosk kelimeleri başlarken derler: yayını kendisi yeniden başlatsın.
            _wordsInfo.Text += ", yayın yeniden başlatılıyor (Vosk).";
            ScheduleRestart("kelime listesi");
        }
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
            MessageBox.Show(this, "Önce Ayarlar sayfasındaki Vosk bölümünden modeli indirin.", "Kontrol");
            return;
        }
        var (words, missing) = WordList.FromFile(_cfg.WordsFile).Grammar(vocab);
        var msg = $"Aranacak kelime biçimi: {words.Count}\n\n" + (missing.Count > 0
            ? "Modelin sözlüğünde OLMAYANLAR (tanınamaz):\n" + string.Join("\n", missing)
            : "Bütün kelimeler modelin sözlüğünde var.");
        MessageBox.Show(this, msg, "Kontrol");
    }
}
