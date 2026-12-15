using System.Text.RegularExpressions;
namespace MaiEditor;

public partial class Studio
{
    readonly record struct TailHit(Note Note, int Branch, float X, float Y, float Radius, string Tint, bool Start);
    readonly List<TailHit> timelineTails = [];
    readonly List<Note> dragGhosts = [];
    readonly Dictionary<(Slide, int), Geometry> ghostPaths = [];
    NoteTracks.Entry[] ghostRows = [];
    double lastDragTarget = double.NaN;
    int dragBranch;
    double dragScale, moveStart, moveTarget;
    bool SlideDrag => drag is "slide-start" or "slide-tail";
    bool ObjectDrag => SlideDrag || drag is "move" or "lane" or "tail";

    TailHit? PickTail(Vector2 p)
    {
        TailHit? hit = null;
        float best = float.MaxValue;
        int lane = NoteTracks.At(p.Y);
        foreach (var tail in timelineTails)
        {
            float dx = Math.Abs(tail.X - p.X), dy = Math.Abs(tail.Y - p.Y);
            if (lane != NoteTracks.Lane(tail.Note) || dx > 8 || dy > 8)
                continue;
            float score = dx * dx + dy * dy;
            if (score < best)
            {
                hit = tail;
                best = score;
            }
        }
        return hit;
    }

    void BeginObjectDrag(Note n, string mode, int branch = -1, bool extend = false)
    {
        if (Playing)
            Toggle();
        // 拖动期间固定缩放，延迟自动定位，避免按下后物件跳到播放线。
        targetZoom = startZoom = zoom;
        dragScale = zoom / trackWidth;
        if (mode is "tail" or "slide-tail" or "slide-start" || !extend && (mode == "lane" || !selected.Contains(n)))
            selected.Clear();
        if (!selected.Add(n) && extend)
        {
            selected.Remove(n);
            return;
        }
        grabbed = n;
        drag = mode;
        dragBranch = branch;
        moveStart = moveTarget = selected.Min(a => a.Time);
    }

    bool BeginTimelineDrag(bool extend, bool preferTail)
    {
        var head = PickTimeline(down);
        if (PickTail(down) is { } tail && (head == null || preferTail || selected.Contains(tail.Note) && !selected.Contains(head)))
            BeginObjectDrag(tail.Note, tail.Branch < 0 ? "tail" : tail.Start ? "slide-start" : "slide-tail", tail.Branch);
        else if (head != null)
            BeginObjectDrag(head, "move", extend: extend);
        else
            return false;
        return true;
    }

    bool BeginStarDrag()
    {
        if (pending.Active || activeNode != null || tool is not (0 or 3))
            return false;
        var star = guideStars.Where(s => Vector2.Distance(s.Position, down) < Math.Max(20, s.Width / 2))
            .OrderBy(s => Vector2.Distance(s.Position, down)).FirstOrDefault();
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
        drag = "";
        grabbed = null;
        lastDragTarget = double.NaN;
        ghostRows = [];
        dragGhosts.Clear();
        ghostPaths.Clear();
    }

    int TouchDragTarget()
    {
        var sensor = SensorAt(mouse);
        return sensor.Zone[0] * 10 + sensor.Lane;
    }

    string LaneRaw(Note n)
    {
        if (!grabbed!.Touch)
            return Edits.Transform(n.Raw, Lane(mouse) - grabbed.Lane, false);
        var z = SensorAt(mouse);
        return n.Touch ? Regex.Replace(n.Raw, @"^[ABCDE]\d?", z.Zone + (z.Lane == 0 ? "" : z.Lane)) : n.Raw;
    }

    // 预览和提交共用同一份吸附结果，仅松手时改动文档。
    void UpdateObjectDrag()
    {
        if (!ObjectDrag || grabbed is not { } n)
            return;
        float dx = mouse.X - down.X;
        bool active = (drag == "lane" ? Vector2.Distance(mouse, down) : Math.Abs(dx)) >= 4;
        double delta = dx * dragScale;
        double beat = chart.At(n.Time).Beat;
        double target = !active ? double.NaN : drag switch
        {
            "move" => Snap(moveStart + delta),
            "lane" when n.Touch => TouchDragTarget(),
            "lane" => Lane(mouse),
            "tail" => Snap(n.End + delta),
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
                var preview = Codec.ParseNote(source.Raw, source.Position, time, chart.At(time).Beat);
                preview.Speed = source.Speed;
                dragGhosts.Add(preview);
            }
            return;
        }
        if (drag == "lane")
        {
            foreach (var source in selected)
            {
                var preview = Codec.ParseNote(LaneRaw(source), source.Position, source.Time, chart.At(source.Time).Beat);
                preview.Speed = source.Speed;
                dragGhosts.Add(preview);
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
            raw = n.Raw.Split('[')[0] + "[" + SlideTiming.Span(length, beat, divisor) + "]";
        }
        if (raw == n.Raw)
            return;
        var resized = Codec.ParseNote(raw, n.Position, n.Time, beat);
        resized.Speed = n.Speed;
        dragGhosts.Add(resized);
    }

    void FinishObjectDrag()
    {
        try
        {
            UpdateObjectDrag();
            if (grabbed is not { } n || !chart.Notes.Contains(n))
                return;
            if (dragGhosts.Count == 0)
            {
                if (cfg.AutoSeek && drag is "move" or "lane" && Vector2.Distance(mouse, down) < 4)
                    Seek(n.Time);
                return;
            }
            if (drag == "move")
                Paste(moveTarget, selected, true);
            else if (drag == "lane")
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
        if (full || page != 1)
            return;
        foreach (var n in dragGhosts)
        {
            if (drag != "lane" && (now > n.End + 320 || n.Time - now > Lead(n, cfg)))
                continue;
            Vector2 At(double t) => KeyAt(n.Lane, n.Zone, n.Touch ? 1 : (float)Math.Clamp(1 + (now - t) * Speed(n, cfg) / 4800, 1.225 / 4.8, 1));
            var head = At(n.Time);
            if (n.IsHold && !n.Touch)
                HoldBody("hold", head, At(n.End), R * .23f, .55f);
            else if (n.Touch)
                Draw(Glyph(n), head.X, head.Y, R * .21f, R * .21f, cyan, .75f);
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
                    if (drag is "lane" or "move")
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
