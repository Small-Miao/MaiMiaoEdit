using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    readonly SimaiBuffer code = new("");
    string? scriptSnapshot;
    Document? scriptDoc;
    int scriptLevel, scriptId;
    bool scriptHidden;
    SimaiHighlight lastHighlight;

    void SyncSimaiPage()
    {
        if (page != simaiPage || welcome != null)
        {
            if (scriptSnapshot != null) Signal("script-pane", "");
            scriptCaretTime = null;
            scriptSnapshot = null;
            scriptDoc = null;
            return;
        }
        if (scriptSnapshot != doc.Text || scriptDoc != doc || scriptLevel != doc.Level || repairOffset.HasValue)
        {
            scriptSnapshot = doc.Text;
            scriptDoc = doc;
            scriptLevel = doc.Level;
            scriptCaretTime = null;
            scriptId = ++serial;
            scriptHidden = false;
            lastHighlight = default;
            int offset = repairOffset ?? chart.Notes.LastOrDefault(n => n.Time <= Time)?.Position ?? 0;
            var data = new TextRequest(body, offset, doc.Level, title, doc.Text, levels[doc.Level] + "    " + level, repairOffset.HasValue);
            repairOffset = null;
            Signal("script-pane", JsonSerializer.Serialize(new BrowserRequest(scriptId, data), WebJson.Default.BrowserRequest));
        }
        bool hidden = full || modal || popup != null;
        if (scriptHidden != hidden)
        {
            scriptHidden = hidden;
            Signal("script-hide", hidden ? "1" : "0");
        }
        var active = hidden ? default : ScriptHighlight();
        if (lastHighlight != active)
        {
            lastHighlight = active;
            Signal("script-playhead", $"{scriptId},{active.Row},{active.Column},{active.Length}");
        }
    }

    static Studio ScriptOwner(int id)
    {
        var app = Instance;
        if (app.page != simaiPage || app.scriptId != id || app.scriptDoc != app.doc ||
            app.doc.Level != app.scriptLevel || app.scriptSnapshot != app.doc.Text)
            throw new InvalidOperationException(Ui.Tr("当前难度已更改"));
        return app;
    }

    [JSExport]
    public static string ScriptHistory(int id, bool forward)
    {
        var app = ScriptOwner(id);
        app.doc.Undo(forward);
        app.scriptSnapshot = app.doc.Text;
        app.ApplyScriptSnapshot(app.doc.Read());
        return app.body;
    }

    [JSExport]
    public static string FormatMeasures(string text, int start, int end)
    {
        var next = SimaiFormatter.ByMeasure(text, Instance.meter);
        var result = new FormatResult(next, SimaiFormatter.Position(text, next, start),
            SimaiFormatter.Position(text, next, end, end > start));
        return JsonSerializer.Serialize(result, WebJson.Default.FormatResult);
    }

    [JSExport]
    public static string ScriptChanged(int id, string text)
    {
        var app = ScriptOwner(id);
        if (Document.ContainsField(text)) return "null";
        var value = app.doc.Text.Contains("\r\n") ? text.TrimEnd().ReplaceLineEndings("\r\n") : text.TrimEnd();
        var next = Document.Set(app.doc.Text, app.doc.Key, value);
        var editing = new Document(next) { Level = app.doc.Level };
        var parsed = editing.Read();
        if (next != app.doc.Text)
        {
            app.scriptSnapshot = next;
            app.doc.Change(next);
            app.ApplyScriptSnapshot(parsed);
        }
        var errors = parsed.Errors.Take(100).Select(e => new SyntaxError(e.DisplayMessage,
            value[..Math.Clamp(e.Position, 0, value.Length)].ReplaceLineEndings("\n").Length)).ToArray();
        return JsonSerializer.Serialize(new CheckResult(parsed.Notes.Count, errors), WebJson.Default.CheckResult);
    }

    [JSExport]
    public static void ScriptCaret(int id, int row, int column)
    {
        var app = Instance;
        if (app.page != simaiPage || app.scriptId != id || app.scriptDoc != app.doc ||
            app.doc.Level != app.scriptLevel || app.scriptSnapshot != app.doc.Text) return;
        app.scriptCaretTime = app.scriptPlayhead.CaretTime(app.ScriptPosition(row, column));
    }

    [JSExport]
    public static void ScriptLocate(int id, int row, int column, bool play)
    {
        var app = Instance;
        if (app.page != simaiPage || app.scriptId != id) return;
        if (!play && !app.cfg.FollowSimai) return;
        if (play && app.Playing) { app.Toggle(); return; }
        if (app.chart.Errors.Count != 0) return;
        var target = app.scriptPlayhead.Locate(app.ScriptPosition(row, column));
        app.Seek(target?.Time ?? 0);
        if (play) app.Toggle();
    }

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
        var options = SimaiCompletion.At(input, manual);
        return options == null ? "null" : JsonSerializer.Serialize(options, WebJson.Default.SimaiCompletion);
    }

    [JSExport]
    public static string CheckBody(string source, int level, string body)
    {
        var value = source.Contains("\r\n", StringComparison.Ordinal) ? body.ReplaceLineEndings("\r\n") : body;
        var next = Document.Set(source, "inote_" + level, value);
        var map = new Document(next) { Level = level }.Read();
        var errors = map.Errors.Take(100).Select(e => new SyntaxError(e.DisplayMessage,
            value[..Math.Clamp(e.Position, 0, value.Length)].ReplaceLineEndings("\n").Length)).ToArray();
        return JsonSerializer.Serialize(new CheckResult(map.Notes.Count, errors), WebJson.Default.CheckResult);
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
