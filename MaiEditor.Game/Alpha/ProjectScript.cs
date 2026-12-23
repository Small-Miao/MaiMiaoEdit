namespace MaiEditor;

public partial class Studio
{
    ProjectScriptView? projectScript;
    AlphaProject? scriptRevision;
    Issue? projectIssue;
    bool IsProjectScript => doc.IsProject && !InRoom;
    bool StandardPreview => projectScript?.Output != null;
    // 保存只更新磁盘摘要。正在显示的标准预览、光标与滚动位置应继续沿用。
    bool SameScriptRevision => scriptRevision == doc.Project ||
        IsProjectScript && projectScript != null && ReferenceEquals(projectScript.Reference,doc.Reference);
    bool ProjectDraftError => IsProjectScript && scriptDoc == doc && scriptLevel == doc.Level && projectIssue != null;

    bool OpenProjectEditorAt(int position)
    {
        if (!IsProjectScript) return false;
        if (!CanNavigate()) return true;
        if (page!=simaiPage) lastVmPage = page;
        repairOffset = position;
        SwitchDrawers(simaiPage,SwitchKind.Page);
        return true;
    }

    void OpenProjectScript(bool preview = false)
    {
        scriptRevision = doc.Project;
        projectIssue = null;
        projectScript = IsProjectScript ? new(doc.Reference!,preview ? doc.Compiled : null) : null;
    }

    void SwitchProjectScript(int cursor, bool preview, Action<int> switched)
    {
        var view = projectScript!;
        var link = view.Locate(ProjectScriptView.NativeOffset(view.Text,cursor));
        void Present(AlphaBuild? output)
        {
            if (view != projectScript || page != simaiPage) return;
            projectScript = new(view.Reference,output);
            if (output?.Notice is { Length: > 0 } notice) Msg(notice);
            switched(link != null ? projectScript.Position(link.Value) : 0);
        }
        if (!preview) { Present(null); return; }
        var options = doc.Project!.CompileOptions;
        double first = MotionFirst;
        RunJob("合流与校验标准谱", job =>
        {
            var output = AlphaCompiler.Pack(view.Reference,first,options);
            job.Progress("定位源码");
            return () => Present(output);
        });
    }

    static (string Source, Chart Parsed, AlphaBuild? Build) ExpandDraft(string source, double first,
        AlphaDifficulty previous, EffectPreset[] presets)
    {
        try
        {
            var next = AlphaCompiler.Expand(source,first,previous,presets);
            return (source,next.Chart,next);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException or InvalidOperationException or InvalidDataException)
        {
            var failed = new Chart();
            failed.Errors.Add(new(ex is AlphaSourceException error ? error.Position : 0,ex.Message));
            return (source,failed,null);
        }
    }

    void ApplyProjectDraft(Chart parsed, AlphaBuild? build)
    {
        projectIssue = parsed.Errors.FirstOrDefault();
        if (build == null) return;
        if (build.Difficulty.Source != doc.ProjectLevel?.Source)
        {
            doc.ApplyProjectSource(build);
            scriptSnapshot = doc.Text;
            ApplyScriptSnapshot(build.Chart);
            OpenProjectScript();
        }
    }

    bool CheckProjectDraft()
    {
        if (!ProjectDraftError) return true;
        Msg("Alpha+ 草稿有错误。按 F8 定位，或用 Ctrl+Z 恢复上一次有效版本");
        return false;
    }

    void LocateProjectScript(int cursor)
    {
        if (projectScript is not { } view || ProjectDraftError) return;
        int native = ProjectScriptView.NativeOffset(view.Text,cursor);
        var link = view.Locate(native);
        if (!link.HasValue) return;
        var hit = link.Value;
        var layer = doc.ProjectLevel!.Layers[Math.Clamp(hit.Source.Layer,0,doc.ProjectLevel.Layers.Length-1)];
        selected.Clear();
        var note = chart.Notes.FirstOrDefault(n => n.Position == hit.Start);
        var token = chart.Alpha?.Tokens.FirstOrDefault(t => t.Position == hit.Start);
        if (note == null && token == null && hit.Stream > 0)
            note = chart.Notes.FirstOrDefault(n => n.Stream == hit.Stream && n.Time >= hit.Time - .001);
        if (note != null) selected.Add(note);
        SetDesignSelection(token == null ? [] : [token]);
        double time = note?.Time ?? token?.Time ?? hit.Time;
        Seek(time);
        string name = token != null ? AlphaWorkbench.NameOf(token.Name) : note?.Kind.ToString() ?? "图层";
        Msg($"{layer.Name}  ·  {name}  ·  {Stamp(time)}");
    }
}
