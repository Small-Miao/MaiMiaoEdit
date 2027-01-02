using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    readonly List<AlphaToken> designSelection = [];
    AlphaToken[] copiedEffects = [];
#if !WEB
    bool ShiftDown => GetContainingInputManager()?.CurrentState.Keyboard is { } kb &&
        (kb.Keys.IsPressed(Key.ShiftLeft) || kb.Keys.IsPressed(Key.ShiftRight));
#endif

    void SetDesignSelection(IEnumerable<AlphaToken> selectedEvents, bool reveal = false)
    {
        var next = selectedEvents.Where(InDesignStream).Select(t => FoldedRun(t)?.Anchor ?? t).DistinctBy(t => t.Position).OrderBy(t => t.Time).ThenBy(t => t.Position).ToArray();
        designSelection.Clear();
        designSelection.AddRange(next);
        UpdateDesignHighlight();
        designShelf?.SelectEffect(reveal);
    }

    void InspectDesign(AlphaToken token, bool extend = false)
    {
        if (page != 3 || modal || !InDesignStream(token)) return;
        if (Playing) Toggle();
        if (!extend) SetDesignSelection([token], true);
        else SetDesignSelection(designSelection.Contains(token) ? designSelection.Where(e => e != token) : [.. designSelection, token]);
    }

    void AddEffect(string name, string initial, double? at = null)
    {
        if (chart.Errors.Count > 0) { ShowEditorAt(chart.Errors[0].Position); return; }
        if (Playing) Toggle();
        double time = at ?? DesignTime(Time);
        int stream = DesignTarget;
        EnsureLayerWritable(stream);
        if (name == "TEXT" && chart.Alpha != null)
        {
            var occupied = chart.Alpha.Captions.Where(c => c.time * 1000 <= time &&
                (c.duration < 0 || (c.time + c.duration) * 1000 > time) && c.text.Length > 0).Select(c => c.index).ToHashSet();
            int free = 0;
            while (occupied.Contains(free)) free++;
            var field = AlphaArgument.Parse(initial).FirstOrDefault(a => a.Label == "图层");
            if (field != null) initial = field.Replace(initial, free.ToString());
        }
        string text = AlphaEditing.Write(body, chart, time, stream, initial);
        CommitDesign(text, [(initial, time, stream)]);
    }

    void CommitDesign(string text, IEnumerable<(string Raw, double Time, int Stream)> wanted)
    {
        var remember = wanted.ToArray();
        foreach (var item in remember)
            if (layers.Locked(item.Stream)) EnsureLayerWritable(item.Stream);
        var map = new Codec().Parse(text, (double)doc.FirstMilliseconds(doc.Level));
        if (map.Errors.Count != 0) throw new FormatException(map.Errors[0].DisplayMessage);
        var candidates = map.Alpha?.Tokens.Where(AlphaClip.IsDesignEvent).ToList() ?? [];
        var keep = new List<AlphaToken>();
        foreach (var (raw, time, stream) in remember.Reverse())
        {
            int i = candidates.FindLastIndex(t => t.Raw == raw && t.Stream == stream && Math.Abs(t.Time - time) < .01);
            if (i < 0) throw new FormatException(Ui.Tr("在目标拍格找不到事件"));
            keep.Add(candidates[i]);
            candidates.RemoveAt(i);
        }
        if (text != body) Commit(text);
        if (text == body)
        {
            // 用户在属性中将事件迁到另一流时，跟随其新归属。
            if (keep.Count > 0 && keep.Any(t => !InDesignStream(t)))
                ChooseDesignStream(keep.All(t => t.Stream == keep[0].Stream) ? keep[0].Stream : allStreams);
            SetDesignSelection(keep, true);
        }
    }

    void ClearEffects() => SetDesignSelection([]);

    static IEnumerable<AlphaToken> PlacedSelection(AlphaToken[] placements, IReadOnlyList<AlphaToken> selection)
    {
        var positions = selection.Select(t => t.Position).ToHashSet();
        return placements.Where(t => positions.Contains(t.Position));
    }

    // 媒体的起止必须一起平移或删除。若结束点本身也被选中，只处理一次。
    AlphaToken[] WithMediaEnds(IEnumerable<AlphaToken> selection)
    {
        var active = selection.ToHashSet();
        foreach (var item in active.ToArray())
            if (FoldedRun(item) is { } run) active.UnionWith(run.Members);
        foreach (var clip in designRowsCache.SelectMany(r => r.Clips))
            if (clip.Stop != null && active.Contains(clip.Token)) active.Add(clip.Stop);
        return active.OrderBy(t => t.Position).ToArray();
    }

    void DeleteEffects()
    {
        if (designSelection.Count == 0) return;
        var events = WithMediaEnds(designSelection);
        string text = AlphaEditing.EditEvents(body, chart, (double)doc.FirstMilliseconds(doc.Level), events, remove: true);
        CommitDesign(text, []);
    }

    void CopyDesignTo(AlphaToken[] items, double start)
    {
        if (items.Length == 0) return;
        foreach (var item in items) EnsureLayerWritable(item.Stream);
        double delta = start - items.Min(t => t.Time);
        double first = (double)doc.FirstMilliseconds(doc.Level);
        var updated = AlphaEditing.PasteEvents(body, chart, first, items, delta);
        CommitDesign(updated, items.Select(t => (t.Raw, t.Time + delta, t.Stream)));
    }

    void DesignMenu()
    {
        if (full || modal || designShelf == null || mouse.X >= timelineW || designDrag != null) return;
        if (Playing) Toggle();
        var hit = DesignHitAt(mouse);
        double at = DesignTime(mouse.X < trackGutter ? Time : Ms(mouse.X));
        Option paste = new(Ui.Tr("粘贴到此拍"), copiedEffects.Length > 0 ? () => CopyDesignTo(copiedEffects, at) : null, Shortcut(Cmd.Paste));
        if (hit.Clip != null)
        {
            var t = hit.Clip.Token;
            if (!designSelection.Contains(t)) InspectDesign(t, ShiftDown);
            string title = designSelection.Count == 1 ? AlphaWorkbench.NameOf(t.Name) : Ui.F($"已选 {designSelection.Count} 个事件");
            var actions = new List<Option>
            {
                CommandOption(Cmd.Cut, Ui.Tr("剪切")),
                CommandOption(Cmd.Copy, Ui.Tr("复制")),
                paste,
                CommandOption(Cmd.Duplicate, Ui.Tr("复制一份")),
                new(Ui.Tr("定位到开头"), () => Seek(t.Time)),
                CommandOption(Cmd.Delete, Ui.Tr("删除"), danger: true)
            };
            if (automationByPoint.TryGetValue(t.Position, out var run))
            {
                bool folded = FoldedRun(t) != null;
                string action = folded ? run.IsPair ? Ui.Tr("展开事件") : Ui.Tr("展开原始点") :
                    run.IsPair ? Ui.Tr("折叠事件") : Ui.Tr("折叠曲线");
                actions.Insert(0, new(action, () => ToggleRun(run)));
                if (folded) actions.Insert(0, new(run.IsPair ? Ui.Tr("时长与自动化") : Ui.Tr("编辑曲线"),
                    () => EditAutomation(run.Anchor, run.Target, run)));
            }
            if (designPicks.Count > 1)
            {
                Vector2 origin = mouse;
                actions.Insert(0, new(Ui.Tr("切换重叠事件"), () => ShowDesignChoices(origin, false), designPicks.Count.ToString()));
            }
            ShowPopup(title, actions, mouse);
            return;
        }

        int i = designOffset + (int)(mouse.Y - NoteTracks.Top) / designHeight;
        var row = designRowsCache.ElementAtOrDefault(i);
        var options = new List<Option> { paste };
        if (row != null)
            options.Add(new(Ui.Tr("添加") + AlphaWorkbench.NameOf(row.Type),
                () => ShowAlpha(at: at, category: AlphaWorkbench.GroupOf(row.Type), effect: row.Type)));
        options.Add(new(Ui.Tr("定位到此拍"), () => Seek(at)));
        if (row?.Clips.Length > 0)
            options.Add(new(Ui.Tr("选择此轨事件"), () => SetDesignSelection(row.Clips.Select(c => c.Token))));
        options.Add(CommandOption(Cmd.All, Ui.Tr("全选事件"), designRowsCache.Any(r => r.Clips.Length > 0)));
        if (designSelection.Count > 0) options.Add(new(Ui.Tr("取消选择"), ClearEffects));
        ShowPopup(row?.Name ?? Ui.Tr("事件"), options, mouse);
    }

    bool DesignCommand(Cmd cmd)
    {
        if (page != 3 || full || modal) return false;
        switch (cmd)
        {
            case Cmd.All:
                SetDesignSelection(chart.Alpha?.Tokens.Where(AlphaClip.IsDesignEvent) ?? []);
                return true;
            case Cmd.Delete: DeleteEffects(); return true;
            case Cmd.Cut:
            case Cmd.Copy:
                if (designSelection.Count == 0) return true;
                copiedEffects = WithMediaEnds(designSelection);
                if (cmd == Cmd.Cut) DeleteEffects();
                return true;
            case Cmd.Paste: CopyDesignTo(copiedEffects, Snap(Time)); return true;
            case Cmd.Duplicate:
                if (designSelection.Count > 0)
                {
                    var selectedEvents = WithMediaEnds(designSelection);
                    // 紧接已选片段的末尾，避免长字幕的副本遮掉原字幕。瞬时事件至少间隔一格。
                    var selectedSet = selectedEvents.ToHashSet();
                    double last = selectedEvents.Max(t => t.Time);
                    double end = designRowsCache.SelectMany(r => r.Clips).Where(c => selectedSet.Contains(c.Token))
                        .Select(c => c.End).DefaultIfEmpty(last).Max();
                    double next = BeatGrid.Snap(Ruler, end, divisor);
                    if (next < end - .00001 || next <= last + .00001) next = BeatGrid.Step(Ruler, end, divisor, 1);
                    CopyDesignTo(selectedEvents, next);
                }
                return true;
            case Cmd.MoveHere:
                if (designSelection.Count > 0)
                {
                    double delta = Snap(Time) - designSelection.Min(t => t.Time);
                    var text = AlphaEditing.EditEvents(body, chart, (double)doc.FirstMilliseconds(doc.Level),
                        WithMediaEnds(designSelection), delta, out var placements);
                    if (text != body)
                        CommitDesign(text, PlacedSelection(placements, designSelection).Select(t => (t.Raw, t.Time, t.Stream)));
                }
                return true;
            case Cmd.Mirror or Cmd.Flip or Cmd.Left45 or Cmd.Right45 or Cmd.EditSlide or Cmd.Append or Cmd.Split or Cmd.NewBranch:
                return true;
            default: return false;
        }
    }

#if !WEB
    sealed partial class AlphaWorkbench
    {
        public void AddEffect(int category, string? name, double? at = null)
        {
            var item = items.First(e => e.Group == category && (name == null || name == e.Name));
            app.AddEffect(item.Name, item.Variants[0], at);
        }

        public void SelectEffect(bool reveal)
        {
            var next = app.designSelection.FirstOrDefault();
            if (token?.Position != next?.Position || token?.Stream != next?.Stream || token?.Name != next?.Name)
            {
                ResetFields();
                if (token?.Position != next?.Position || token?.Stream != next?.Stream) propertyTarget = "";
            }
            if (token != next && !changingMode) modeValues.Clear();
            original = app.chart;
            source = app.body;
            first = (double)app.doc.FirstMilliseconds(app.doc.Level);
            firstEvent = -1;
            token = app.designSelection.Count == 1 ? app.designSelection[0] : null;
            // 已提交的操作沿用编辑器撤销栈，右侧只显示当前所选的实际原文。
            hint = "";
            changing = false;
            bar = null;
            sliderPending = null;
            dialog.Status.Text = "";
            preview = null;
            if (token == null)
            {
                title = raw = "";
                Library();
                if (app.designSelection.Count > 1) MultipleEffects();
                else RefreshShelf();
                return;
            }
            if (reveal && group != GroupOf(token.Name))
            {
                group = app.designGroup = GroupOf(token.Name);
                offset = 0;
                search = "";
            }
            if (reveal)
            {
                int at = Array.FindIndex(items.Where(e => e.Group == group).ToArray(), e => e.Name == token.Name);
                if (at >= 0 && (at < offset || at >= offset + 11)) offset = Math.Max(0, at - 5);
            }
            time = token.Time;
            stream = token.Stream;
            if (title != token.Name || examples.Length == 0)
            {
                page = current = 0;
                examples = token.Command == null ? [token.Raw] : Templates(token.Command);
            }
            title = token.Name;
            raw = token.Raw;
            if (examples.Length == 0) examples = [raw];
            variant = Math.Max(0, Array.IndexOf(examples, raw));
            preview = source;
            isNote = false;
            Library();
            Properties();
        }

        void MultipleEffects()
        {
            right.Clear();
            right.Add(Block(0, 0, 360, app.workHeight, SidebarColour));
            right.Add(Block(0, 0, 360, 60, EditorTheme.Heading));
            var selectedEvents = app.designSelection;
            Text(right, Ui.Tr("已选事件    ") + selectedEvents.Count, 18, 30, 22, cyan, true);
            ActionButton(right, Ui.Tr("取消选择"), 237, 12, 108, 38, app.ClearEffects, muted);
            Text(right, Stamp(selectedEvents[0].Time) + "   –   " + Stamp(selectedEvents[^1].Time), 18, 92, 18, muted, true);
            int row = 0;
            foreach (var e in selectedEvents.Take(9))
            {
                string color = EventColour(e);
                int y = 127 + row++ * 47;
                ActionButton(right, "", 16, y, 326, 41, () => app.InspectDesign(e, app.ShiftDown), color, true);
                Text(right, NameOf(e.Name), 30, y + 20, 17, color, true, 174);
                Text(right, Stamp(e.Time), 226, y + 20, 16, bright);
            }
            if (selectedEvents.Count > row) Text(right, "+ " + (selectedEvents.Count - row), 18, 565, 16, muted);
            ActionButton(right, Ui.Tr("复制"), 16, 593, 105, 40, () => app.DesignCommand(Cmd.Copy), cyan, true);
            ActionButton(right, Ui.Tr("移至当前拍"), 128, 593, 111, 40, () => app.DesignCommand(Cmd.MoveHere), cyan, true);
            ActionButton(right, Ui.Tr("删除"), 260, 593, 82, 40, app.DeleteEffects, warning).Framed(EditorTheme.Delete);
            Solid(right, Ui.Tr("取消选择   Esc"), 16, 667, 326, 43, app.ClearEffects);
        }

        void CommitFieldEdit()
        {
            if (token == null || app.body != source) throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
            if (raw == "") { app.DeleteEffects(); return; }
            try
            {
                string updated = AlphaEditing.Write(source, original, time, stream, raw, token);
                app.CommitDesign(updated, [(raw, time, stream)]);
            }
            catch
            {
                SelectEffect(false);
                throw;
            }
        }
    }
#endif
}
