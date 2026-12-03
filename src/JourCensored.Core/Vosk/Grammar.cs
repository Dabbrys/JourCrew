using System.Text.Encodings.Web;
using System.Text.Json;

namespace JourCensored.Core.Vosk;

/// <summary>Vosk gramer listesi.</summary>
public static class Grammar
{
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Kelimeler + "[unk]"; Türkçe harfler \uXXXX'e kaçırılmaz (Vosk'un JSON okuyucusu çözmez).</summary>
    public static string ToJson(IEnumerable<string> words) => JsonSerializer.Serialize(words.Append("[unk]"), Options);
}
