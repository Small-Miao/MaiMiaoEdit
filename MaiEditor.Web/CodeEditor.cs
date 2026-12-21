using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    readonly SimaiBuffer code = new("");

    [JSExport]
    public static byte[] Highlight(string text, int first, int length)
    {
        var input = Instance.code;
        if (input.Text != text) input.Restore(text);
        return System.Runtime.InteropServices.MemoryMarshal.AsBytes(input.Syntax.Range(first, length)).ToArray();
    }

    [JSExport]
    public static string Complete(string text, int start, int end, bool manual)
    {
        var input = Instance.code;
        if (input.Text != text) input.Restore(text);
        input.Move(start);
        input.Move(end, true);
        return JsonSerializer.Serialize(SimaiCompletion.At(input, manual));
    }

    [JSExport]
    public static string CheckBody(string source, int level, string body)
    {
        var value = source.Contains("\r\n", StringComparison.Ordinal) ? body.ReplaceLineEndings("\r\n") : body;
        var next = Document.Set(source, "inote_" + level, value);
        var map = new Document(next) { Level = level }.Read();
        return JsonSerializer.Serialize(new
        {
            count = map.Notes.Count,
            errors = map.Errors.Take(100).Select(e => new
            {
                message = e.Message,
                offset = value[..Math.Clamp(e.Position, 0, value.Length)].ReplaceLineEndings("\n").Length
            })
        });
    }

    [JSExport]
    public static string SetBody(string source, int level, string body) =>
        Document.Set(source, "inote_" + level, source.Contains("\r\n", StringComparison.Ordinal) ? body.ReplaceLineEndings("\r\n") : body);

    [JSExport]
    public static void PreferenceCommand(string name)
    {
        var a = Instance;
        a.Safe(() =>
        {
            switch (name)
            {
                case "offset": a.OffsetDialog(true); break;
                case "keys": a.ShortcutDialog(); break;
                case "beat": a.CycleBeatMode(); a.Store(); break;
                case "star": a.StarPreviewDialog(); break;
                case "home": a.Home(); break;
                case "text": a.ShowEditor(); break;
            }
        });
    }
}
