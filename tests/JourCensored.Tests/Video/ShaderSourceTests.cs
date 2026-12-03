namespace JourCensored.Tests.Video;

public class ShaderSourceTests
{
    [Fact]
    public void ShaderSource_IsAscii()
    {
        // D3DCompile'a uzunluk karakter sayısıyla gidiyor; ASCII dışı harf kaynağın sonunu keser
        // ("unexpected end of file") ve görüntü hiç açılmaz. Kaynak dosyadan okunur (Windows projesi).
        var file = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "JourCensored", "Video", "DelayedVideo.cs");
        var text = File.ReadAllText(file);
        int i = text.IndexOf("ShaderSource = @\"", StringComparison.Ordinal);
        int j = text.IndexOf("\";", i, StringComparison.Ordinal);
        Assert.True(i > 0 && j > i);
        Assert.All(text[i..j], c => Assert.True(c < 128, $"ASCII dışı karakter: {c}"));
    }
}
