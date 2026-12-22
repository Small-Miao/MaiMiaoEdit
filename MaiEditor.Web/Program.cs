using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("browser")]

namespace MaiEditor;

public static partial class WebEditor
{
    public static void Main() { }

    [JSExport]
    public static string Version() => typeof(WebEditor).Assembly.GetName().Version!.ToString(3);

    [JSExport]
    public static string Validate(string text, int level)
    {
        var song = new Document(text);
        if (level is >= 1 and <= 7) song.Level = level;
        var map = Studio.CurrentChart(text, song.Level) ?? song.Read();
        return string.Join("\n", map.Errors.Select(e => e.Message));
    }

    [JSExport]
    public static string Example() => Document.Demo;

    [JSExport]
    public static bool IsBuiltinExample(string source) => source == Document.Demo || source == Document.AlphaDemo;

    [JSExport]
    public static string NewSong(string name) => Document.Set(Document.Empty, "title", name.ReplaceLineEndings(" "));

    [JSExport]
    public static byte[] ExampleAudio() => File.ReadAllBytes(DemoTrack.Create(Path.GetTempPath()));

    [JSExport]
    public static string ExportText(string source) => new Document(source).ExportText();
}
