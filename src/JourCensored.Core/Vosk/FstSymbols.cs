using System.Text;

namespace JourCensored.Core.Vosk;

/// <summary>
/// OpenFst ikili dosyasına gömülü sembol tablosunu (kelime sözlüğünü) okur.
/// Eski Vosk modellerinde (ör. vosk-model-small-tr-0.3) words.txt yoktur; kelimeler
/// Gr.fst'nin başlığındaki sembol tablosundadır.
/// </summary>
public static class FstSymbols
{
    private const int FstMagic = 2125659606;
    private const int SymbolTableMagic = 2125658996;
    private const int HasInputSymbols = 1, HasOutputSymbols = 2;

    /// <summary>Kelime kümesi; dosya FST değilse veya sembol tablosu yoksa null.</summary>
    public static HashSet<string>? Read(string path)
    {
        try
        {
            using var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
            if (r.ReadInt32() != FstMagic) return null;
            Str(r); Str(r);                 // fst türü, yay türü
            r.ReadInt32();                  // sürüm
            int flags = r.ReadInt32();
            r.ReadUInt64(); r.ReadInt64(); r.ReadInt64(); r.ReadInt64(); // özellikler, başlangıç, durum, yay
            // Giriş tablosu varsa önce o gelir; kelimeler çıkış tablosundadır ama G'de ikisi aynıdır.
            if ((flags & (HasInputSymbols | HasOutputSymbols)) == 0) return null;
            if ((flags & HasInputSymbols) != 0 && (flags & HasOutputSymbols) != 0)
                SkipTable(r);
            return ReadTable(r);
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or UnauthorizedAccessException
                                    or InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    private static string Str(BinaryReader r)
    {
        int n = r.ReadInt32();
        if (n < 0 || n > 1 << 20) throw new InvalidDataException("geçersiz metin uzunluğu");
        return Encoding.UTF8.GetString(r.ReadBytes(n));
    }

    private static long Header(BinaryReader r)
    {
        if (r.ReadInt32() != SymbolTableMagic) throw new InvalidDataException("sembol tablosu yok");
        Str(r);             // tablo adı
        r.ReadInt64();      // sonraki boş anahtar
        long size = r.ReadInt64();
        if (size < 0 || size > 50_000_000) throw new InvalidDataException("geçersiz tablo boyutu");
        return size;
    }

    private static void SkipTable(BinaryReader r)
    {
        long size = Header(r);
        for (long i = 0; i < size; i++)
        {
            int n = r.ReadInt32();
            if (n < 0) throw new InvalidDataException("geçersiz metin uzunluğu");
            r.BaseStream.Seek(n + 8, SeekOrigin.Current);
        }
    }

    private static HashSet<string> ReadTable(BinaryReader r)
    {
        long size = Header(r);
        var words = new HashSet<string>((int)Math.Min(size, 1_000_000), StringComparer.Ordinal);
        for (long i = 0; i < size; i++)
        {
            words.Add(Str(r));
            r.ReadInt64(); // anahtar
        }
        return words;
    }
}
