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
    int? projectCursor;
    SimaiHighlight lastHighlight;

    void SyncSimaiPage()
    {
        if (page != simaiPage || welcome != null)
        {
            if (scriptSnapshot != null) Signal("script-pane", "");
            scriptSnapshot = null;
            scriptDoc = null;
            return;
        }
        if (scriptSnapshot != doc.Text || scriptDoc != doc || scriptLevel != doc.Level || repairOffset.HasValue || !SameScriptRevision || projectCursor.HasValue)
        {
            if (projectCursor == null) OpenProjectScript();
            scriptSnapshot = doc.Text;
            scriptDoc = doc;
            scriptLevel = doc.Level;
            scriptId = ++serial;
            scriptHidden = false;
            lastHighlight = default;
            int raw = repairOffset ?? focus?.Position ?? chart.Notes.LastOrDefault(n => n.Time <= Time)?.Position ?? 0;
            int offset = projectCursor ?? projectScript?.FromReference(raw) ?? raw;
            projectCursor = null;
            var data = new TextRequest(projectScript?.Text ?? body, offset, doc.Level, title, IsProjectScript ? "" : doc.Text,
                levels[doc.Level] + "    " + level, repairOffset.HasValue,IsProjectScript,StandardPreview,projectScript?.Summary ?? "");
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
            app.doc.Level != app.scriptLevel || app.scriptSnapshot != app.doc.Text || !app.SameScriptRevision)
            throw new InvalidOperationException("当前难度已更改");
        return app;
    }

    [JSExport]
    public static void ScriptView(int id, int cursor, bool preview)
    {
        var app = ScriptOwner(id);
        if (!app.IsProjectScript || app.StandardPreview == preview || !app.CheckProjectDraft()) return;
        app.projectCursor = app.ToggleProjectScript(cursor,preview);
        app.SyncSimaiPage();
    }

    [JSExport]
    public static string ScriptReport(int id)
    {
        var app = ScriptOwner(id);
        SyntaxError[] errors = app.ProjectDraftError && app.projectIssue is { } e ? [new(e.Message,e.Position)] : [];
        return JsonSerializer.Serialize(new CheckResult(app.chart.Notes.Count,errors,app.projectScript?.Summary),WebJson.Default.CheckResult);
    }

    [JSExport]
    public static string ScriptHistory(int id, bool forward)
    {
        var app = ScriptOwner(id);
        if (app.StandardPreview) return app.projectScript!.Text;
        bool project = app.IsProjectScript;
        if (!app.ProjectDraftError) app.doc.Undo(forward);
        app.scriptSnapshot = app.doc.Text;
        app.ApplyScriptSnapshot(app.doc.Reference?.Chart ?? app.doc.Read());
        app.OpenProjectScript();
        if (project != app.IsProjectScript) app.scriptSnapshot = null;
        return app.projectScript?.Text ?? app.body;
    }

    [JSExport]
    public static string ScriptChanged(int id, string text)
    {
        var app = ScriptOwner(id);
        if (app.StandardPreview) throw new InvalidOperationException("标准预览只读");
        if (Document.ContainsField(text)) return "null";
        if (app.IsProjectScript)
        {
            var draft = ExpandDraft(text,(double)app.doc.FirstMilliseconds(app.doc.Level),app.doc.ProjectLevel!,app.doc.Project!.Presets);
            app.ApplyProjectDraft(draft.Parsed,draft.Build);
            return ScriptReport(id);
        }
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
        var errors = parsed.Errors.Take(100).Select(e => new SyntaxError(e.Message,
            value[..Math.Clamp(e.Position, 0, value.Length)].ReplaceLineEndings("\n").Length)).ToArray();
        return JsonSerializer.Serialize(new CheckResult(parsed.Notes.Count, errors), WebJson.Default.CheckResult);
    }

    [JSExport]
    public static void ScriptLocate(int id, int offset, bool play)
    {
        var app = Instance;
        if (app.page != simaiPage || app.scriptId != id) return;
        if (play && app.Playing) { app.Toggle(); return; }
        if (app.chart.Errors.Count != 0 || app.ProjectDraftError) return;
        if (app.IsProjectScript)
        {
            app.LocateProjectScript(offset);
            if (play) app.Toggle();
            return;
        }
        int pos = 0;
        for (int i = 0; i < offset && pos < app.body.Length; i++)
        {
            if (app.body[pos] == '\r' && pos + 1 < app.body.Length && app.body[pos + 1] == '\n') pos++;
            pos++;
        }
        var target = app.scriptPlayhead.Locate(pos);
        app.selected.Clear();
        if (target?.Note is { } note && !app.LayerLocked(note.Stream)) app.selected.Add(note);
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
    public static string Complete(string? text, int start, int end, bool manual)
    {
        var input = Instance.code;
        // 自动补全紧接同一个 input 事件的高亮，避免跨 WASM 再传一次整份正文。
        if (text != null && input.Text != text) input.Restore(text);
        input.Move(start);
        input.Move(end, true);
        var options = SimaiCompletion.At(input, manual, Instance.page == simaiPage && Instance.IsProjectScript);
        return options == null ? "null" : JsonSerializer.Serialize(options, WebJson.Default.SimaiCompletion);
    }

    [JSExport]
    public static string CheckBody(string source, int level, string body)
    {
        var value = source.Contains("\r\n", StringComparison.Ordinal) ? body.ReplaceLineEndings("\r\n") : body;
        var next = Document.Set(source, "inote_" + level, value);
        var map = new Document(next) { Level = level }.Read();
        var errors = map.Errors.Take(100).Select(e => new SyntaxError(e.Message,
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
