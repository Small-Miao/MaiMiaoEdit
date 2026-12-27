namespace MaiEditor;

public partial class Studio
{
    readonly record struct Target(Note Note, string Mode, int Branch = -1)
    {
        public bool Head => Mode == "move";
        public string Label => Mode switch
        {
            "tail" => AlphaStroke.ToolFor(Note) is { } hold ? AlphaWorkbench.ToolName(hold) + Ui.Tr(" 尾点") :
                Note.Touch ? Ui.Tr("Touch Hold 尾点") : Ui.Tr("Hold 尾点"),
            "slide-start" => Ui.F($"Slide {Branch + 1}  起滑"),
            "slide-tail" => Ui.F($"Slide {Branch + 1}  尾点"),
            _ => AlphaStroke.ToolFor(Note) is { } tool ? AlphaWorkbench.ToolName(tool) : Ui.Tr(Note.Kind)
        };
        public string Hint => Note.Raw.Length <= 14 ? Note.Raw : Note.Raw[..13] + "…";
    }
    static Target TailTarget(TailHit t) => new(t.Note, t.Branch < 0 ? "tail" : t.Start ? "slide-start" : "slide-tail", t.Branch);
    readonly List<Target> pickGroup = [];
    readonly HashSet<(int Position, int Branch, string Mode)> pickKeys = [];
    readonly List<(Target Hit, float Distance)> nearby = [];
    Target? picked, onClick;
    Vector2 pickOrigin;
    double hoverStarted;
    bool crossedThreshold, fixedPick;
    void ResetPicks()
    {
        if (chooser)
            ClosePopup();
        pickGroup.Clear();
        pickKeys.Clear();
        picked = null;
    }

    // 以实际绘制坐标命中。同一区域内保持初次排序，鼠标微抖不会重排分支。
    void CollectPicks(Vector2 p)
    {
        int lane = NoteTracks.At(p.Y);
        nearby.Clear();
        foreach (var (note, x, y, size) in timelineHits)
        {
            float dx = Math.Abs(x - p.X), dy = Math.Abs(y - p.Y);
            // A selected sibling must not capture a drag on another visible row.
            if (Edits.BranchIndex(note) >= 0 && dy > Math.Max(4, size * .6f)) continue;
            if (NoteTracks.Lane(note) == lane && dx <= Math.Max(5, size * .6f))
                nearby.Add((new(note, "move"), dx * dx + dy * dy));
        }
        foreach (var tail in timelineTails)
        {
            float dx = Math.Abs(tail.X - p.X);
            if (NoteTracks.Lane(tail.Note) != lane || dx > 8) continue;
            for (int i = 0; i < tail.Copies; i++)
            {
                float dy = tail.Y - p.Y + (i - (tail.Copies - 1) * .5f) * tail.Spacing;
                nearby.Add((TailTarget(tail with { Branch = tail.Branch + i }), dx * dx + dy * dy));
            }
        }
        if (nearby.Count == 0 && pickGroup.Count == 0)
            return;
        if (Vector2.Distance(p, pickOrigin) < 4 && nearby.Count == pickGroup.Count &&
            nearby.All(x => pickKeys.Contains((x.Hit.Note.Position, x.Hit.Branch, x.Hit.Mode))))
            return;
        ResetPicks();
        pickOrigin = p;
        hoverStarted = Clock.CurrentTime;
        // 同距优先物件头；时间和源码位置区分同一拍的不同词元。
        pickGroup.AddRange(nearby.OrderBy(x => MathF.Round(x.Distance, 2)).ThenByDescending(x => x.Hit.Head)
            .ThenBy(x => x.Hit.Note.Position).ThenBy(x => x.Hit.Branch).Select(x => x.Hit));
        foreach (var hit in pickGroup)
            pickKeys.Add((hit.Note.Position, hit.Branch, hit.Mode));
    }
    Target CurrentPick() => selected.Count == 0 ? pickGroup[0] : picked is { } current && selected.Contains(current.Note) && pickGroup.Contains(current)
        ? current : pickGroup.FirstOrDefault(t => selected.Contains(t.Note), pickGroup[0]);

    bool BeginTimelineDrag(bool extend, bool preferTail)
    {
        CollectPicks(down);
        if (pickGroup.Count == 0)
            return false;
        var hit = CurrentPick();
        bool cycle = pickGroup.Count > 1 && !preferTail && !extend && selected.Count == 1 && selected.Contains(hit.Note);
        if (preferTail)
            hit = pickGroup.FirstOrDefault(t => !t.Head, hit);
        else if (extend)
            hit = pickGroup.FirstOrDefault(t => !selected.Contains(t.Note), hit);
        var next = cycle ? pickGroup[(pickGroup.IndexOf(hit) + 1) % pickGroup.Count] : hit;
        bool reduce = !extend && !preferTail && selected.Count > 1;
        StartPick(hit, extend);
        if (cycle || reduce)
            onClick = next;
        return true;
    }
    void StartPick(Target hit, bool extend, bool fromList = false)
    {
        if (chooser)
            ClosePopup();
        picked = hit;
        hoverStarted = Clock.CurrentTime;
        if (fromList)
            down = mouse;
        BeginObjectDrag(hit.Note, hit.Mode, hit.Branch, extend);
        fixedPick = pickGroup.Count > 1 || fromList;
    }
    void Choose(Target hit)
    {
        selected.Clear();
        selected.Add(hit.Note);
        picked = hit;
        hoverStarted = Clock.CurrentTime;
    }
    void UpdatePicks()
    {
        if (drag != "" || Playing || DrawingExtension || pending.Active || session != null)
        {
            if (!ObjectDrag)
                ResetPicks();
            return;
        }
        if (chooser)
        {
            if (InPopup(mouse) || Math.Abs(mouse.Y - popupAnchor.Y) < 26 && Math.Abs(mouse.X - popupAnchor.X) < 18)
                return;
            ClosePopup();
            CollectPicks(mouse);
        }
        if (!Over(NoteTracks.Gutter, NoteTracks.MenuHeight, trackWidth, NoteTracks.Height))
        {
            ResetPicks();
            return;
        }
        if (pickGroup.Count < 2)
            return;
        var hit = CurrentPick();
        float x = Math.Clamp(pickOrigin.X - 30, NoteTracks.Gutter + 21, timelineW - 21);
        float y = Math.Max(53, pickOrigin.Y - 18);
        Box(x - 20, y - 10, 40, 20, ink, .98f, 6);
        Label($"{pickGroup.IndexOf(hit) + 1}/{pickGroup.Count}", x, y, 13, cyan, true, true, 38);
        if (cfg.HoverDelay > 0 && Clock.CurrentTime - hoverStarted >= cfg.HoverDelay)
            ShowPopup(Ui.F($"重叠物件   ·   {pickGroup.Count}"), pickGroup.Select(t =>
                new Option((t == hit ? "●  " : "    ") + PickLabel(t), () => StartPick(t, menuExtend, true), t.Hint, () => PreviewNote(t.Note))), pickOrigin, true);
    }

    void ClearPreview()
    {
        previewDivisor = null;
        if (!ObjectDrag)
        {
            dragGhosts.Clear();
            ghostPaths.Clear();
            ghostRows = [];
        }
    }
    void PreviewNote(Note n)
    {
        dragGhosts.Add(n);
        ghostRows = NoteTracks.Layout(dragGhosts);
    }
}
