namespace MaiEditor;

public partial class Studio
{
    readonly Dictionary<int, AutomationRun> automationByPoint = [];
    readonly HashSet<(int Stream, string Name, string Target, double Time)> expandedAutomation = [];
    AlphaTimeline? automationMap;
    Document? automationOwner;
    int automationLevel, automationVersion;

    static (int, string, string, double) RunKey(AutomationRun run) =>
        (run.Anchor.Stream, run.Anchor.Name, run.Target, run.Anchor.Time);

    void IndexAutomation()
    {
        if (automationMap == chart.Alpha && automationOwner == doc && automationLevel == doc.Level) return;
        if (automationOwner != doc || automationLevel != doc.Level) expandedAutomation.Clear();
        automationOwner = doc;
        automationLevel = doc.Level;
        automationMap = chart.Alpha;
        automationByPoint.Clear();
        foreach (var run in AlphaAutomation.Recognize(chart))
            foreach (var item in run.Members) automationByPoint[item.Position] = run;
    }

    AutomationRun? FoldedRun(AlphaToken token)
    {
        IndexAutomation();
        return automationByPoint.TryGetValue(token.Position, out var run) && !expandedAutomation.Contains(RunKey(run)) ? run : null;
    }

    void ToggleRun(AutomationRun run)
    {
        var key = RunKey(run);
        if (!expandedAutomation.Add(key)) expandedAutomation.Remove(key);
        automationVersion++;
        designReady = false;
        SetDesignSelection([run.Anchor]);
    }

    // 移动折叠事件时只变更指令的时刻和流号，绝不根据拟合曲线重采样。
    void MoveAutomation(AutomationRun run, int stream, double at)
    {
        var anchor = run.Anchor;
        if (FoldedRun(anchor) != run || !designSelection.Contains(anchor))
            throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
        var grid = EventGrid(stream);
        double when = Math.Max(at, grid.Cells.FirstOrDefault()?.Time ?? grid.Tempos[0].Time);
        double delta = when - anchor.Time;
        if (stream == anchor.Stream && Math.Abs(delta) < .00001) { Seek(when); return; }
        double first = (double)doc.FirstMilliseconds(doc.Level);
        var group = run.Members.ToArray();
        string removed = AlphaEditing.EditEvents(body, chart, first, group, remove: true);
        var destination = new Codec().Parse(removed, first);
        var moved = group.Select(t => t with { Stream = stream }).ToArray();
        string result = AlphaEditing.PasteEvents(removed, destination, first, moved, delta);
        CommitDesign(result, [(anchor.Raw, when, stream)]);
        Seek(when);
    }

    AlphaClip[] FoldClips(AlphaClip[] clips)
    {
        IndexAutomation();
        if (automationByPoint.Count == 0) return clips;
        List<AlphaClip> visible = [];
        foreach (var clip in clips)
        {
            var run = FoldedRun(clip.Token);
            if (run == null) visible.Add(clip);
            else if (run.Anchor == clip.Token) visible.Add(clip.MediaOn ? clip : clip.Fold(run));
        }
        return visible.ToArray();
    }

    sealed partial class AlphaWorkbench
    {
        int listedVersion;
        bool AutomationSummary(AlphaToken item)
        {
            // 附加音频和画面保留专用的资源选择、微移和联动时长控件。
            if (item.Command?.category == MajdataCore.AlphaCommandCategory.Media || app.FoldedRun(item) is not { } run) return false;
            int footer = app.workHeight - 53;
            void Label(string value, int x, int y, int size, string colour, bool bold = false, int width = 318)
            {
#if WEB
                app.Label(value, x, y, size, colour, bold, false, width);
#else
                Text(right, value, x, y, size, colour, bold, width);
#endif
            }
            void Button(string name, int x, int y, int width, Action click, EditorTheme.Tone? tone = null)
            {
#if WEB
                app.OutlineButton(name, x, y, width, 37, click, tone ?? EditorTheme.Subtle, 15);
#else
                ActionButton(right, name, x, y, width, 37, click, size: 15).Framed(tone ?? EditorTheme.Subtle);
#endif
            }
            string label = run.IsPair ? Ui.Tr("开启 → 关闭") : Ui.Tr(run.Label.Trim());
            string target = run.Target.Length == 0 ? "" : "  ·  " + TargetName(run.Target);
            Label(run.IsPair ? Ui.Tr("定时事件") : Ui.Tr("自动化曲线"), 18, 89, 19, cyan, true, 170);
            if (app.chart.Alpha?.Streams.Length > 0)
            {
#if WEB
                Button(StreamName(item.Stream) + "   ›", 197, 71, 147, () => PickStream(item));
#else
                Button(StreamName(item.Stream) + "   ›", 197, 71, 147, SelectStream);
#endif
            }
            else Label(StreamName(item.Stream), 202, 89, 15, muted, true, 138);
            Label(Stamp(item.Time) + "  →  " + Stamp(item.Time + run.Duration), 18, 125, 17, bright);
            Label(label + target, 18, 167, 16, muted);
            string duration = Number(Math.Round(run.Duration / 1000, 4)) + " s";
            Label(run.IsPair ? duration : Number(run.Values[0]) + "  →  " + Number(run.Values[^1]), 18, 201, 22, bright, true);
            Label(Ui.F($"保留 {run.EventCount} 条原始指令"), 18, 244, 15, muted);
            Label((run.IsPair ? "" : duration + "  ·  ") + (run.Stop == null ? Ui.Tr("结束后保持数值") : Ui.Tr("结束时关闭")), 18, 275, 15, muted);
            Button(run.IsPair ? Ui.Tr("时长与自动化") : Ui.Tr("编辑曲线"), 16, 306, 159, () => app.EditAutomation(item, run.Target, run), EditorTheme.Current);
            Button(run.IsPair ? Ui.Tr("展开事件") : Ui.Tr("展开原始点"), 181, 306, 163, () => app.ToggleRun(run));
            Label(Ui.Tr("展开后可独立选择和编辑每个点"), 18, 369, 14, muted);
            Label(Ui.Tr("拖动顶部片段的右端调整时长"), 18, 389, 14, muted);
            Label(Ui.Tr("首条指令"), 18, 414, 14, muted);
            Label(Summary(item.Raw, 42), 18, 444, 15, EditorTheme.Code);
            Label(Ui.Tr("末条指令"), 18, 488, 14, muted);
            Label(Summary((run.Stop ?? run.Points[^1]).Raw, 42), 18, 518, 15, EditorTheme.Code);
            double Snapped() => app.Snap(app.Time, AlphaEditing.DesignGrid(app.chart, app.EventGrid(item.Stream), app.Time));
            Button(Ui.Tr("移至当前拍"), 16, 542, 159, () => app.MoveAutomation(run, item.Stream, Snapped()));
            Button(Ui.Tr("定位到末尾"), 181, 542, 163, () => app.Seek(item.Time + run.Duration));
            Button(Ui.Tr("定位"), 16, 590, 93, () => app.Seek(item.Time));
            Button(Ui.Tr("播放 / 暂停"), 116, 590, 111, app.Toggle);
            Button(Ui.Tr("删除整组"), 245, 590, 99, () => app.Confirm(Ui.Tr("删除整组事件？"), run.IsPair ? Ui.Tr("将同时删除开启与关闭事件，可撤销。") : Ui.Tr("这会移除整条曲线，可撤销。"), Ui.Tr("删除"), app.DeleteEffects), EditorTheme.Delete);
            Button(Ui.Tr("事件列表   Esc"), 16, footer, 155, app.ClearEffects);
            Button(Ui.Tr("复制到当前拍"), 178, footer, 166, () => app.CopyDesignTo(app.WithMediaEnds([item]), Snapped()));
            return true;
        }
    }
}
