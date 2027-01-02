using System.Text.RegularExpressions;
namespace MaiEditor;

public partial class Studio
{
    readonly record struct TailHit(Note Note, int Branch, float X, float Y, float Radius, string Tint, bool Start,
        int Copies = 1, float Spacing = 0);
    readonly List<TailHit> timelineTails = [];
    readonly List<Note> dragGhosts = [];
    readonly Dictionary<(Slide, int), Geometry> ghostPaths = [];
    NoteTracks.Entry[] ghostRows = [];
    double lastDragTarget = double.NaN;
    int dragBranch;
    Chart? dragRuler;
    double dragScale, moveStart, moveTarget;
    bool SlideDrag => drag is "slide-start" or "slide-tail";
    bool ObjectDrag => SlideDrag || drag is "move" or "lane" or "track" or "tail";
    const double trackHoldMs = 300;
    double pressedAt;
    int dropLane;
    bool movedVertically;
    bool CanHoldTrack => drag == "move" && !crossedThreshold && !pending.Active && session == null;
    bool TrackHoldReady => CanHoldTrack && Clock.CurrentTime - pressedAt >= trackHoldMs;

    void BeginObjectDrag(Note n, string mode, int branch = -1, bool extend = false)
    {
        onClick = null;
        fixedPick = crossedThreshold = false;
        if (Playing)
            Toggle();
        // 拖动期间固定缩放，延迟自动定位，避免按下后物件跳到播放线。
        targetZoom = startZoom = zoom;
        dragScale = zoom / trackWidth;
        if (!extend && (mode is "tail" or "slide-tail" or "slide-start" || !selected.Contains(n)))
            selected.Clear();
        if (extend && Edits.BranchIndex(n) >= 0 && selected.Remove(Edits.Source(n)))
            selected.UnionWith(Edits.VisualNotes(Edits.Source(n)));
        if (extend && n.Slides.Count > 1)
            selected.ExceptWith(Edits.VisualNotes(n));
        if (!selected.Add(n) && extend)
        {
            selected.Remove(n);
            return;
        }
        grabbed = n;
        dragRuler = n.Stream == EditStream ? Ruler : AlphaEditing.Ruler(chart, GridFor(n));
        drag = mode;
        pressedAt = Clock.CurrentTime;
        movedVertically = false;
        dropLane = 0;
        dragBranch = branch;
        moveStart = moveTarget = selected.Min(a => a.Time);
    }

    bool BeginStarDrag()
    {
        if (pending.Active || activeNode != null || tool is not (0 or 3))
            return false;
        var cursor = AlphaLocal(down);
        var star = guideStars.Where(s => Vector2.Distance(s.Position, cursor) < Math.Max(20, s.Width / 2))
            .OrderBy(s => Vector2.Distance(s.Position, cursor)).FirstOrDefault();
        if (star.Note != null)
        {
            BeginObjectDrag(star.Note, "slide-tail", star.Note.Slides.IndexOf(star.Slide));
            return true;
        }
        if (PickDisc(down) is not { Slides.Count: 1 } note)
            return false;
        BeginObjectDrag(note, "slide-tail", 0);
        return true;
    }

    void ClearObjectDrag()
    {
#if !ANDROID && !WEB
        if (session == null) ReleaseReservation();
#endif
        onClick = null;
        drag = "";
        grabbed = null;
        dragRuler = null;
        dropLane = 0;
        lastDragTarget = double.NaN;
        ghostRows = [];
        dragGhosts.Clear();
        ghostPaths.Clear();
    }

    int TouchDragTarget()
    {
        var sensor = SensorAt(AlphaLocal(mouse));
        return sensor.Zone[0] * 10 + sensor.Lane;
    }

    string LaneRaw(Note n)
    {
        if (drag == "track")
            return Edits.Transform(n.Raw, dropLane - NoteTracks.Lane(grabbed!), false);
        if (!grabbed!.Touch)
            return Edits.Transform(n.Raw, (grabbed.DKey ? HalfLane(AlphaLocal(mouse)) : Lane(AlphaLocal(mouse))) - grabbed.Lane, false);
        var z = SensorAt(AlphaLocal(mouse));
        return n.Touch ? Regex.Replace(n.Raw, @"^(?<noise>[Xx]?)[ABCDE]\d?", m => m.Groups["noise"].Value + z.Zone + (z.Lane == 0 ? "" : z.Lane)) : n.Raw;
    }

    // 预览和提交共用同一份吸附结果，仅松手时改动文档。
    void UpdateObjectDrag()
    {
        if (!ObjectDrag || grabbed is not { } n)
            return;
        // 纵向移动不触发轮选，也不打断换轨计时。
        if (drag is "move" or "track" && Math.Abs(mouse.Y - down.Y) >= 4)
        {
            movedVertically = true;
            onClick = null;
        }
        // 先横拖则本次只调时。长按成立后只认纵向轨道，禁止松手轮选或自动跳拍。
        if (TrackHoldReady)
        {
            drag = "track";
            onClick = null;
        }
        if (drag == "track")
        {
            // 也可能从浮层中的某行按下，在明确上下移动前保持原轨。
            int row = NoteTracks.At(mouse.Y);
            dropLane = mouse.X < 0 || mouse.X >= timelineW || row == 0 ? 0
                : movedVertically ? row : NoteTracks.Lane(n);
        }
        float dx = mouse.X - down.X;
        bool active = drag == "track" || (drag == "lane" ? Vector2.Distance(mouse, down) : Math.Abs(dx)) >= 4;
#if !ANDROID && !WEB
        if (active && !crossedThreshold && InRoom)
        {
            try { Reserve(selected); }
            catch { ClearObjectDrag(); throw; }
        }
#endif
        crossedThreshold |= active;
        double delta = dx * dragScale;
        var grid = GridFor(n);
        double beat = grid.At(n.Time).Beat;
        double target = !active ? double.NaN : drag switch
        {
            "move" => Snap(moveStart + delta, dragRuler ?? Ruler),
            "track" => dropLane,
            "lane" when n.Touch => TouchDragTarget(),
            "lane" => n.DKey ? HalfLane(AlphaLocal(mouse)) : Lane(AlphaLocal(mouse)),
            "tail" => Snap(n.End + delta, dragRuler ?? Ruler),
            "slide-start" => SlideTiming.SnapDelay(n.Slides[dragBranch], delta, beat, divisor),
            _ => SlideTiming.SnapTail(n.Slides[dragBranch], delta, beat, divisor)
        };
        if (target.Equals(lastDragTarget))
            return;
        lastDragTarget = target;
        dragGhosts.Clear();
        ghostPaths.Clear();
        ghostRows = [];
        if (!active)
            return;
        BuildGhosts(n, target, delta, beat);
        ghostRows = NoteTracks.Layout(dragGhosts);
    }

    void BuildGhosts(Note n, double target, double delta, double beat)
    {
        if (drag == "move")
        {
            moveTarget = target;
            if (Math.Abs(moveTarget - moveStart) < .00001)
                return;
            foreach (var source in selected)
            {
                double time = moveTarget + source.Time - moveStart;
                var preview = Codec.ParseNote(source.Raw, source.Position, time, GridFor(source).At(time).Beat);
                preview.Speed = source.Speed;
                dragGhosts.Add(preview with { Stream = source.Stream, StreamEach = source.StreamEach });
            }
            return;
        }
        if (drag is "lane" or "track")
        {
            if (drag == "track" && (dropLane == 0 || n.Zone == "C" || dropLane == NoteTracks.Lane(n)))
                return;
            foreach (var source in selected)
            {
                if (drag == "track" && source.Zone == "C")
                    continue;
                var preview = Codec.ParseNote(LaneRaw(source), source.Position, source.Time, GridFor(source).At(source.Time).Beat);
                preview.Speed = source.Speed;
                dragGhosts.Add(preview with { Stream = source.Stream, StreamEach = source.StreamEach });
            }
            return;
        }
        string raw;
        if (drag == "slide-start")
            raw = SlideTiming.SetDelay(n, dragBranch, target, beat);
        else if (drag == "slide-tail")
            raw = SlideTiming.ResizeTail(n, dragBranch, delta, beat, divisor);
        else
        {
            double length = target - n.Time;
            if (length <= 0 || Math.Abs(length - n.Hold) < .00001)
                return;
            raw = AlphaNodes.HoldSpan(n.Raw, SlideTiming.Span(length, beat, divisor));
        }
        if (raw == n.Raw)
            return;
        var resized = Codec.ParseNote(raw, n.Position, n.Time, beat);
        resized.Speed = n.Speed;
        dragGhosts.Add(resized with { Stream = n.Stream, StreamEach = n.StreamEach });
    }

    void FinishObjectDrag()
    {
        try
        {
            UpdateObjectDrag();
            if (grabbed is not { } n || !chart.Notes.Contains(Edits.Source(n)))
                return;
            if (dragGhosts.Count == 0)
            {
                if (!crossedThreshold && onClick is { } target)
                    Choose(target);
                else if (!fixedPick && !crossedThreshold && !movedVertically && cfg.AutoSeek && drag is "move" or "lane" && Vector2.Distance(mouse, down) < 4)
                {
                    if (n.Slides.Count == 0)
                        Seek(n.Time);
                    else
                    {
                        // 给双击保留原始命中位置，避免第一次松手后时间轴跳走。
                        double at = Time;
#if WEB
                        Schedule(() =>
#else
                        Scheduler.AddDelayed(() =>
#endif
                        {
                            if (session == null && !Playing && drag == "" && popup == null && !modal && ComposeSurface &&
                                focus == n && selected.Count == 1 && Math.Abs(Time - at) < .001)
                                Seek(n.Time);
                        }, 260);
                    }
                }
                return;
            }
            if (drag == "move")
                Paste(moveTarget, selected, true);
            else if (drag is "lane" or "track")
            {
                if (selected.Any(a => LaneRaw(a) != a.Raw))
                    Transform(LaneRaw);
            }
            else
                ReplaceOne(n, dragGhosts[0].Raw);
        }
        finally
        {
            ClearObjectDrag();
        }
    }

    void DrawDiscGhosts(double now)
    {
        if (full || !ComposeSurface)
            return;
        foreach (var n in dragGhosts)
        {
            bool anchor = drag == "track" && n.Position == grabbed?.Position;
            if (popup == null && drag != "lane" && !anchor && (now > n.End + 320 || n.Time - now > Lead(n, cfg)))
                continue;
            Vector2 At(double t) => AlphaPoint(n, n.Touch ? n.Alpha?.touchRadius ?? 0 : (float)Math.Clamp(4.8 + (now - t) * Speed(n, cfg) / 1000, 1.225, 4.8));
            var head = At(n.Time);
            if (n.IsHold && !n.Touch)
                HoldBody("hold", head, At(n.End), R * .23f, .55f);
            else if (n.Touch)
                DrawTouchIcon(n, head, R * .25f, .75f);
            else if (!SlideDrag && !n.Hidden)
                Pic(n.Star ? "star" : "tap", head.X, head.Y, R * .23f, 0, .6f);
            if (!SlideDrag)
                Ring(head.X, head.Y, R * .14f, cyan, 16, .8f);
            for (int b = 0; b < n.Slides.Count; b++)
            {
                if (SlideDrag && b != dragBranch)
                    continue;
                var s = n.Slides[b];
                double progress = Math.Clamp((now - n.Time - s.Delay) / s.Duration, 0, 1);
                int width = s.Parts.Count == 1 && s.Parts[0].Shape == "w" ? 1 : 0;
                for (int i = -width; i <= width; i++)
                {
                    if (!ghostPaths.TryGetValue((s, i), out var path))
                        ghostPaths[(s, i)] = path = new Geometry(s, i);
                    if (popup != null || drag is "lane" or "move" or "track")
                        foreach (var bar in path.Bars)
                        {
                            var point = OnDisc(bar.Position);
                            Dot(point.X, point.Y, 3, cyan, .72f);
                        }
                    var star = OnDisc(path.Point(progress));
                    Pic("star", star.X, star.Y, R * .23f, 0, .65f);
                    Ring(star.X, star.Y, R * .14f, cyan, 16, .85f);
                }
            }
        }
    }
}
