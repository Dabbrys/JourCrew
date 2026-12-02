using System.Collections.Concurrent;
using System.Text.Json;
using Vosk;
using YayinSansuru.Core;

namespace YayinSansuru.Audio;

/// <summary>
/// Vosk ile gerçek zamanlı kelime yakalama (tamamen bilgisayarda, internetsiz).
/// Vosk işlemcide (CPU) çalışır; ekran kartından bağımsızdır.
/// </summary>
public sealed class Spotter : IDisposable
{
    public const int Rate = 16000;

    private readonly WordList _words;
    private readonly Action<string, double, double> _onHit;
    private readonly Action<string> _log;
    private readonly BlockingCollection<byte[]> _queue = new();
    private readonly HashSet<(string, int)> _seen = new();
    private readonly Model _model;
    private readonly VoskRecognizer _rec;
    private readonly Thread _thread;

    public Spotter(string modelPath, WordList words, bool grammarMode,
                   Action<string, double, double> onHit, Action<string> log)
    {
        _words = words;
        _onHit = onHit;
        _log = log;
        Vosk.Vosk.SetLogLevel(-1);
        _model = new Model(modelPath);
        string? grammar = null;
        if (grammarMode)
        {
            var (gwords, missing) = words.Grammar(WordList.LoadModelVocab(modelPath));
            if (missing.Count > 0)
                log("UYARI: Şu kayıtlar modelin sözlüğünde yok, tanınamayabilir: " + string.Join(", ", missing));
            if (gwords.Count == 0)
                throw new InvalidOperationException("Yasaklı listede modelin tanıdığı hiçbir kelime yok.");
            grammar = JsonSerializer.Serialize(gwords.Append("[unk]"));
        }
        _rec = grammar is null ? new VoskRecognizer(_model, Rate) : new VoskRecognizer(_model, Rate, grammar);
        _rec.SetWords(true);
        _rec.SetPartialWords(true);
        _thread = new Thread(Run) { IsBackground = true, Name = "asr" };
        _thread.Start();
    }

    public void Feed(byte[] pcm16)
    {
        if (!_queue.IsAddingCompleted) _queue.Add(pcm16);
    }

    private void Handle(JsonElement items)
    {
        if (items.ValueKind != JsonValueKind.Array) return;
        foreach (var w in items.EnumerateArray())
        {
            var word = w.TryGetProperty("word", out var wv) ? wv.GetString() ?? "" : "";
            if (word == "[unk]" || !w.TryGetProperty("start", out var sv) || !w.TryGetProperty("end", out var ev)) continue;
            if (!_words.Matches(word)) continue;
            double start = sv.GetDouble(), end = ev.GetDouble();
            // Aynı kelime ara sonuçlarda tekrar tekrar gelir; bir kez bildir.
            if (!_seen.Add((word, (int)(start * 5)))) continue;
            _onHit(word, start, end);
        }
    }

    private void Run()
    {
        try
        {
            foreach (var data in _queue.GetConsumingEnumerable())
            {
                if (_rec.AcceptWaveform(data, data.Length))
                {
                    using var doc = JsonDocument.Parse(_rec.Result());
                    if (doc.RootElement.TryGetProperty("result", out var r)) Handle(r);
                    _seen.Clear();
                }
                else
                {
                    using var doc = JsonDocument.Parse(_rec.PartialResult());
                    if (doc.RootElement.TryGetProperty("partial_result", out var r)) Handle(r);
                }
            }
        }
        catch (Exception e)
        {
            _log($"HATA: Konuşma tanıma durdu: {e.Message}");
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(2000);
        _rec.Dispose();
        _model.Dispose();
    }
}
