namespace JourCensored.Core.Vosk;

/// <summary>
/// Vosk model klasörü denetimi (yarım indirme yerel çökmeye yol açar). İki yerleşim vardır:
/// yeni (am/final.mdl + graph/) ve eski düz (final.mdl + HCLr.fst/HCLG.fst kökte;
/// vosk-model-small-tr-0.3 böyledir).
/// </summary>
public static class ModelFiles
{
    public static bool LooksValid(string modelPath)
    {
        string P(params string[] parts) => Path.Combine(parts.Prepend(modelPath).ToArray());
        bool acoustic = File.Exists(P("am", "final.mdl")) || File.Exists(P("final.mdl"));
        bool graph = Directory.Exists(P("graph")) || File.Exists(P("HCLr.fst")) || File.Exists(P("HCLG.fst"));
        return acoustic && graph;
    }
}
