#if !WEB
using osu.Framework.Input.Events;
#endif
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    SlideEditor? session;
    SlideEditor.Piece? copiedPart;
    bool splitting, wasCompact;
    int insertAt, partScroll, branchScroll;
    Segment? connection;
    Action<Segment?>? retryConnection;
    Vector2 plusPoint;
    const int partRows = 6;

    int returnAfterSlide;
    void StartSlideEdit(Note note, int branch = 0, int part = 0)
    {
        int index = Edits.BranchIndex(note);
        if (index >= 0)
        {
            branch = index;
            note = Edits.Source(note);
        }
        if (session != null || pending.Active || !chart.Notes.Contains(note) || note.Slides.Count == 0)
            return;
        if (Codec.Extended(note.Raw) && page == 1)
        {
            ShowAlpha(note: note);
            return;
        }
        if (Playing)
            Toggle();
        if (ObjectDrag)
            ClearObjectDrag();
#if !ANDROID && !WEB
        if (InRoom)
        {
            try { Reserve([note]); }
            catch (InvalidOperationException e) { Msg(e.Message); return; }
        }
#endif
        ResetPicks();
        ClosePopup();
        selected.Clear();
        selected.Add(note);
        wasCompact = compact;
        compact = false;
        tool = 0;
        returnAfterSlide = page;
        page = 1;
        activeNode = null;
        drag = "";
        session = new SlideEditor(note, GridFor(note).At(note.Time).Beat, divisor, s => DraftPath(s).Length);
        LayoutTimeline();
        SelectPart(branch, part);
        Seek(note.Time);
    }
    void EndSlideEdit(bool commit)
    {
        if (session is not { } edit)
            return;
        if (commit && (pending.Active || connection != null || splitting))
        {
            Msg(Ui.Tr("请先完成当前操作，或按 Esc 取消该操作"));
            return;
        }
        if (commit && edit.Changed)
            ReplaceOne(edit.Original, edit.Current.Raw);
        CancelDrawing();
        session = null;
#if !ANDROID && !WEB
        ReleaseReservation();
#endif
        page = returnAfterSlide;
        compact = wasCompact;
        LayoutTimeline();
        selected.RemoveWhere(n => !chart.Notes.Contains(Edits.Source(n)));
        Msg(commit ? Ui.Tr("已确认 Slide 编辑") : Ui.Tr("已放弃本次 Slide 编辑"));
    }
    void CancelDrawing()
    {
        if (converting != null)
        {
            selected.Clear();
            selected.Add(converting);
            converting = null;
            tool = 0;
        }
        pending.Clear();
        ResetDrawing();
        splitting = false;
        connection = null;
        retryConnection = null;
        activeNode = null;
        drag = "";
        if (session != null)
            tool = 0;
    }

    void SelectPart(int branch, int part)
    {
        if (session is not { } edit)
            return;
        edit.Select(branch, part);
        activeNode = null;
        splitting = false;
        partScroll = Math.Clamp(partScroll, Math.Max(0, part - partRows + 1), part);
        branchScroll = Math.Clamp(branchScroll, Math.Max(0, branch - 3), branch);
    }

    void BeginInsert(int index)
    {
        if (session is not { } edit)
            return;
        CancelDrawing();
        tool = 3;
        insertAt = index;
        int lane = index <= 0 ? edit.Current.Lane : edit.Path.Parts[index - 1].To;
        pending.Add(lane, "auto", edit.Current.Time);
        if (slideMode == SlideMode.Sensors)
            StartZoneRoute();
    }

    void TryChangePath(Action<Segment?> change, Segment? bridge = null)
    {
        if (session is not { } edit)
            return;
        try
        {
            change(bridge);
            CancelDrawing();
            SelectPart(edit.Branch, edit.Part);
        }
        catch (SlideEditor.InvalidConnection ex)
        {
            connection = ex.Proposal;
            retryConnection = change;
            activeNode = null;
            Msg(ex.Message);
        }
    }

    void CommitInsert()
    {
        if (session is not { } edit || !pending.Complete)
            return;
        Segment[] segments = [.. pending.Segments];
        if (insertAt < 0)
            TryChangePath(_ => edit.AddBranch(segments));
        else
            TryChangePath(bridge => edit.Insert(insertAt, segments, bridge));
    }
    void StartSplit()
    {
        if (session is not { } edit)
            return;
        if (edit.Section.Shape == "w")
            throw new FormatException(Ui.Tr("扇形 Slide 不支持拆分"));
        CancelDrawing();
        splitting = true;
    }
    void RunSlideCommand(Cmd cmd)
    {
        if (session is not { } edit)
            return;
        if (cmd == Cmd.Mute)
        {
            ToggleMute();
            return;
        }
        if (pending.Active || connection != null || splitting)
            return;
        activeNode = null;
        switch (cmd)
        {
            case Cmd.Undo: case Cmd.Redo: case Cmd.RedoAlt:
                edit.Undo(cmd != Cmd.Undo);
                SelectPart(edit.Branch, edit.Part);
                break;
            case Cmd.Append: BeginInsert(edit.Path.Parts.Count); break;
            case Cmd.Split: StartSplit(); break;
            case Cmd.NewBranch: BeginInsert(-1); break;
            case Cmd.Delete: TryChangePath(b => edit.Delete(false, b)); break;
            case Cmd.Copy: case Cmd.Cut:
                copiedPart = edit.CopyPart();
                if (cmd == Cmd.Cut) TryChangePath(b => edit.Delete(false, b));
                else Msg(Ui.Tr("已复制当前段"));
                break;
            case Cmd.Paste: case Cmd.Duplicate:
                if ((cmd == Cmd.Paste ? copiedPart : edit.CopyPart()) is { } piece)
                    TryChangePath(b => edit.Insert(edit.Part + 1, [piece.Curve], b, piece));
                break;
            case Cmd.Previous: case Cmd.Next:
                SelectPart(edit.Branch, Math.Clamp(edit.Part + (cmd == Cmd.Previous ? -1 : 1), 0, edit.Path.Parts.Count - 1));
                break;
        }
    }

    (int Branch, int Part)? HitPart(Vector2 p)
    {
        if (session is not { } edit)
            return null;
        // 在实际箭头之间同样可以点击，优先当前分支。
        (int Branch, int Part)? result = null;
        float best = 23;
        for (int k = 0; k < edit.Current.Slides.Count; k++)
        {
            int b = (k + edit.Branch) % edit.Current.Slides.Count;
            var path = edit.Current.Slides[b];
            for (int i = 0; i < path.Parts.Count; i++)
            {
                var geometry = DraftPath(path.Parts[i] with { Duration = 1 });
                int samples = Math.Clamp((int)(geometry.Length * R / 8), 12, 512);
                for (int j = 0; j <= samples; j++)
                {
                    float distance = Vector2.Distance(p, OnDisc(geometry.Point(j / (double)samples)));
                    if (distance + .5f >= best)
                        continue;
                    result = (b, i);
                    best = distance;
                }
            }
        }
        return result;
    }
    bool SlideDown()
    {
        if (session is not { } edit || pending.Active)
            return false;
        if (connection != null)
            return true;
        if (splitting)
        {
            if ((DiscPointer - centre).Length > R * .72f)
            {
                edit.Split(Lane(DiscPointer));
                SelectPart(edit.Branch, edit.Part);
            }
            else
                Msg(Ui.Tr("请点击外圈键位作为新的连接点"));
            return true;
        }
        if (Vector2.Distance(plusPoint, DiscPointer) < 19 && activeNode == null)
        {
            BeginInsert(edit.Path.Parts.Count);
            return true;
        }
        if (!SelectNode() && HitPart(DiscPointer) is { } hit)
            SelectPart(hit.Branch, hit.Part);
        return true;
    }
    // 框架只向处理过第一次 Click 的控件分发 DoubleClick。
    protected override bool OnClick(ClickEvent e) =>
        !modal && !full && e.Button == MouseButton.Left &&
        (OverLayerName || ComposeSurface && (session != null || (tool == 0 || mouse.Y < NoteTracks.Bottom) && focus is { Slides.Count: > 0 }));

    protected override bool OnDoubleClick(DoubleClickEvent e)
    {
        if (welcome != null || modal || full || pending.Active || popup != null || e.Button != MouseButton.Left)
            return false;
        UpdateMouse(e);
        if (OverLayerName)
        {
            Safe(() => RenameLayer(HoverLayer));
            return true;
        }
        if (!ComposeSurface) return false;
        if (session != null)
        {
            if (connection != null || splitting || (DiscPointer - centre).Length > R * 1.18f)
                return false;
            if (HitPart(DiscPointer) is { } part)
            {
                SelectPart(part.Branch, part.Part);
                Safe(StartSplit);
                return true;
            }
            return false;
        }
        bool timeline = Over(trackGutter, 40, trackWidth, NoteTracks.Height);
        if (timeline ? pickGroup.Count > 1 && pickGroup.Any(t => !t.Head || Edits.Source(t.Note) != Edits.Source(pickGroup[0].Note)) : tool != 0)
            return false;
        var note = timeline ? PickTimeline(mouse) : PickDisc(mouse);
        if (note is not { Slides.Count: > 0 })
            return false;
        StartSlideEdit(note);
        return true;
    }

    void DrawEditing(SlideEditor edit)
    {
        for (int b = 0; b < edit.Current.Slides.Count; b++)
        {
            var path = edit.Current.Slides[b];
            for (int i = 0; i < path.Parts.Count; i++)
            {
                var s = path.Parts[i] with { Duration = 1 };
                bool active = b == edit.Branch && i == edit.Part;
                DrawSegment(s, pending.Active ? .23f : active ? .98f : b == edit.Branch ? .5f : .18f);
                if (active && !pending.Active)
                    foreach (var bar in DraftPath(s).Bars)
                    {
                        var point = OnDisc(bar.Position);
                        Dot(point.X, point.Y, 2.6f, bright, .94f);
                    }
            }
        }
        plusPoint = KeyAt(edit.Path.Parts[^1].To, "", 1.14f);
        if (connection is { } replacement)
        {
            var path = DraftPath(replacement);
            foreach (var bar in path.Bars)
            {
                var point = OnDisc(bar.Position);
                Dot(point.X, point.Y, 6, "FF828A", .95f);
            }
            return;
        }
        if (pending.Active || activeNode != null)
            return;
        if (splitting)
        {
            int via = Lane(DiscPointer);
            var s = edit.Section;
            if (via != s.From && via != s.To && (DiscPointer - centre).Length > R * .72f)
            {
                var preview = edit.SplitPreview(via);
                DrawSegment(preview.First, .68f);
                DrawSegment(preview.Second, .68f);
            }
            for (int lane = 1; lane <= 8; lane++)
            {
                var p = KeyAt(lane);
                bool valid = lane != s.From && lane != s.To;
                Dot(p.X, p.Y, 18, valid ? cyan : blockedZone);
                Label(lane.ToString(), p.X, p.Y, 15, ink, true, true);
            }
            return;
        }
        Dot(plusPoint.X, plusPoint.Y, 17, Vector2.Distance(plusPoint, DiscPointer) < 19 ? bright : cyan);
        Label("+", plusPoint.X, plusPoint.Y, 24, ink, true, true);
    }
}
