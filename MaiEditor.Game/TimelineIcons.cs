namespace MaiEditor;

public partial class Studio
{
    readonly List<(Note Note, float X, float Y, float Size)> timelineHits = [];
    Texture Glyph(Note n)
    {
        string kind = n.Star ? "star" : n.IsHold ? "hold" : "tap";
        return Paint("timeline/" + kind, 96, 96, g =>
        {
#if ANDROID || LINUX
            g.Glyph(kind);
#else
            using var path = new D.Drawing2D.GraphicsPath();
            if (kind == "tap")
                path.AddEllipse(11, 11, 74, 74);
            else
            {
                int count = kind switch
                {
                    "star" => 10,
                    "hold" => 6,
                    _ => 4
                };
                var points = new D.PointF[count];
                for (int i = 0; i < count; i++)
                {
                    var r = kind == "star" && i % 2 == 1 ? 23 : 40;
                    var p = Geometry.Polar(i * Math.Tau / count, r);
                    points[i] = new(48 + p.X, 48 + p.Y);
                }
                path.AddPolygon(points);
            }
            using var pen = new D.Pen(D.Color.White, 7) { LineJoin = D.Drawing2D.LineJoin.Round };
            g.FillPath(D.Brushes.White, path);
            g.DrawPath(pen, path);
            g.CompositingMode = D.Drawing2D.CompositingMode.SourceCopy;
            using var cut = new D.SolidBrush(D.Color.Transparent);
            if (kind == "tap")
                g.FillEllipse(cut, 23, 23, 50, 50);
            if (kind == "hold")
                g.FillRectangle(cut, 25, 42, 46, 12);
            if (kind == "star")
                g.FillEllipse(cut, 38, 38, 20, 20);
#endif
        });
    }

    static readonly string[] touchBar = ["008CFE", "02A559", "FFF100", "FF4B00"];
    NoteTracks.Entry[] trackLayout = [];

    void TimelineNotes()
    {
        timelineHits.Clear();
        timelineTails.Clear();
        if (ShowReferences)
            foreach (var item in referenceTracks)
            {
                if (Tx(item.Note.Time) > timelineW) break;
                if (Tx(item.End) >= NoteTracks.Gutter) DrawTrackNote(item, false, true);
            }
        foreach (var entry in trackLayout)
        {
            if (Tx(entry.Note.Time) > timelineW)
                break;
            if (session != null && session.Original == entry.Note)
                DrawTrackNote(entry with { Note = session.Current, End = session.Current.End }, false);
            else if (Tx(entry.End) >= NoteTracks.Gutter)
                DrawTrackNote(entry, false);
        }
        foreach (var (n, x, y, size) in timelineHits)
        {
            bool moving = HasDragPreview(n);
            if (selected.Contains(n) || session?.Current == n)
                Dot(x, y, size * .61f, cyan, moving ? .35f : 1);
            Dot(x, y, size * .51f, ink);
            float opacity = moving ? .45f : n.Hidden && !n.Carrier ? .35f : 1;
            var tool = AlphaStroke.ToolFor(n);
            DrawTrackHead(n, tool, x, y, size, TrackColour(n, tool), opacity);
            if (n.Flags.Contains('x'))
                Dot(x, y, 1.6f, bright);
        }
        Target? hover = null;
        if (ComposeSurface && drag == "" && !Playing && !modal && session == null && !pending.Active &&
            popup == null && Over(NoteTracks.Gutter, NoteTracks.MenuHeight, trackWidth, NoteTracks.Height))
        {
            CollectPicks(mouse);
            if (pickGroup.Count > 0)
                hover = CurrentPick();
        }
        foreach (var t in timelineTails)
        {
            bool hot = hover == TailTarget(t);
            if (!hot && (!selected.Contains(t.Note) || hover is { Head: true }) &&
                timelineHits.Any(h => Math.Abs(h.X - t.X) < h.Size * .55f && Math.Abs(h.Y - t.Y) < h.Size * .55f))
                continue;
            DrawTail(t, hot, false);
        }
    }

    string DragDuration(double ms, double beat) => cfg.DragTimecode ? Stamp(ms) : $"{ms / beat:0.###} 拍";
    string DragAt(double time, Chart? map = null)
    {
        if (cfg.DragTimecode) return Stamp(time);
        var timing = (map ?? EditMap).At(time);
        return $"第 {1 + (time - timing.Time) / timing.Beat:0.###} 拍";
    }

    void DrawTimelineGhosts()
    {
        if (CanHoldTrack && grabbed is { } pressed && Clock.CurrentTime - pressedAt > 90)
        {
            float x = Math.Clamp(Tx(pressed.Time), NoteTracks.Gutter + 13, timelineW - 13);
            float y = NoteTracks.Y(pressed) + (NoteTracks.Lane(pressed) == NoteTracks.Count ? -12 : 10);
            float progress = (float)Math.Clamp((Clock.CurrentTime - pressedAt) / trackHoldMs, 0, 1);
            Box(x - 13, y - 1, 26, 4, ink);
            Box(x - 12, y, 24 * progress, 2, cyan);
        }
        if (drag == "track" && grabbed is { } source)
            DrawTrackHint(source);
        if (dragGhosts.Count == 0)
            return;
        foreach (var row in ghostRows)
            if (Tx(row.End) >= NoteTracks.Gutter && Tx(row.Note.Time) <= timelineW)
                DrawTrackNote(row, true);
        if (popup != null || drag == "track")
            return;
        var note = dragGhosts[0];
        string info;
        if (SlideDrag || drag == "tail")
        {
            var slide = SlideDrag ? note.Slides[dragBranch] : null;
            double duration = drag == "slide-start" ? slide!.Delay : slide?.Duration ?? note.Hold;
            string title = slide == null ? "Hold" : note.Slides.Count > 1 ? $"分支 {dragBranch + 1}" : "Slide";
            if (drag == "slide-start")
                title += " 等待";
            info = $"{title}   {DragDuration(duration, GridFor(note).At(note.Time).Beat)}";
        }
        else
            info = drag == "move" ? $"{dragGhosts.Count} 个物件    →    {DragAt(moveTarget)}" : $"{note.Kind}    →    {note.Zone}{(note.Lane == 0 ? "" : note.Lane)}";
        float left = Math.Clamp(mouse.X, NoteTracks.Gutter + 118, timelineW - 118);
        float top = mouse.Y < 108 ? mouse.Y + 35 : mouse.Y - 35;
        top = Math.Clamp(top, 58, NoteTracks.Bottom - 16);
        Box(left - 116, top - 14, 232, 28, ink, .97f, 6);
        Label(info, left, top, 14, cyan, true, true, 218);
    }

    bool HasDragPreview(Note note) => dragGhosts.Count > 0 && selected.Contains(note) && (drag != "track" || note.Zone != "C");

    void DrawTrackHint(Note source)
    {
        int from = NoteTracks.Lane(source);
        bool valid = dropLane != 0 && source.Zone != "C";
        float x = Tx(source.Time);
        float y = NoteTracks.Centre(valid ? dropLane : from);
        if (valid && from != dropLane)
            Line(new(x, NoteTracks.Centre(from)), new(x, y), 2, cyan, .55f);
        string info = source.Zone == "C" ? T("C 在圆心，请在圆盘上拖动换区", "Move C on the playfield", "C は円盤で移動")
            : !valid ? T("移回时间轴继续，松开取消", "Release outside to cancel", "範囲外で離すとキャンセル")
            : from == dropLane ? T("已锁定时间，上下拖动换轨", "Drag vertically to change lane", "上下にドラッグしてレーン移動")
            : T($"{from} 轨  →  {dropLane} 轨", $"Lane {from}  →  {dropLane}", $"レーン {from}  →  {dropLane}") + "    ·    " +
                (dragGhosts.Count > 1 ? T($"{dragGhosts.Count} 个物件", $"{dragGhosts.Count} notes", $"{dragGhosts.Count} 個") : DragAt(source.Time));
        float left = x + 248 < timelineW ? x + 20 : x - 248;
        float top = Math.Clamp(y - 14, NoteTracks.Top, NoteTracks.Bottom - 28);
        Box(left, top, 228, 28, ink, .97f, 6);
        Label(info, left + 114, top + 14, 14, valid ? cyan : gold, true, true, 218);
    }

    void DrawTail(TailHit t, bool hot, bool ghost)
    {
        float r = t.Radius + (hot ? 1 : 0);
        float alpha = ghost ? .8f : 1;
        string tint = hot || ghost ? cyan : t.Tint;
        if (t.Start)
        {
            Box(t.X - 2.5f, t.Y - r - 1, 5, 2 * r + 2, ink);
            Box(t.X - 1.5f, t.Y - r, 3, 2 * r, tint, alpha);
        }
        else
        {
            Dot(t.X, t.Y, r + 1, ink);
            Dot(t.X, t.Y, r, tint, alpha);
            if (t.Branch >= 0 && r > 2)
                Dot(t.X, t.Y, r * .46f, ink);
        }
        if (hot)
        {
            foreach (int sign in new[] { -1, 1 })
            {
                float x = t.X + 9 * sign;
                if (x < NoteTracks.Gutter + 2 || x > timelineW - 2)
                    continue;
                Line(new(x, t.Y), new(x - sign * 3, t.Y - 3), 1.6f, cyan);
                Line(new(x, t.Y), new(x - sign * 3, t.Y + 3), 1.6f, cyan);
            }
        }
    }

    void DrawTrackHead(Note note, AlphaTool? tool, float x, float y, float size, string colour, float opacity)
    {
        if (tool is { } kind)
        {
            var glyph = ExtensionGlyph(kind);
            Draw(glyph, x, y, size, size, colour, opacity);
            if (kind == AlphaTool.DSlide && note.DoubleStar)
                Draw(glyph, x, y, size, size, colour, opacity, 45);
            if (kind == AlphaTool.DTap && note.Star)
                Draw(ExtensionGlyph(AlphaTool.DSlide), x, y, size * .52f, size * .52f, colour, opacity);
        }
        else if (note.Touch)
        {
            if (note.Mine || note.Flags.Contains('b'))
                Ring(x, y, size * .48f, colour, 16, opacity);
            DrawTouchIcon(note, new(x, y), size, opacity);
        }
        else
        {
            Draw(Glyph(note), x, y, size, size, colour, opacity);
            if (note.DoubleStar)
                Draw(Glyph(note), x, y, size, size, colour, opacity, 36);
        }
    }

    void DrawTrackNote(NoteTracks.Entry entry, bool ghost, bool reference = false)
    {
        var (n, endTime, y, row) = entry;
        float x = Tx(n.Time), right = Tx(endTime);
        var tool = AlphaStroke.ToolFor(n);
        float size = Math.Min(tool != null ? 16 : n.Star ? 17 : 14, row * .94f);
        float thickness = Math.Min(4, row * .42f);
        string color = TrackColour(n, tool);
        float opacity = reference ? .18f : ghost ? .7f : HasDragPreview(n) ? .38f : .92f;
        void Span(float start, float end, float centreY, float height, string tint)
        {
            float left = Math.Max(NoteTracks.Gutter, start);
            float length = Math.Min(end, timelineW) - left;
            if (length > 0)
                Box(left, centreY - height / 2, length, height, ghost ? cyan : tint, opacity);
        }
        void Tail(float end, float centreY, float radius, string tint, int branch, bool startGrip = false)
        {
            if (reference || end < NoteTracks.Gutter + radius || end >= timelineW - radius)
                return;
            var tail = new TailHit(n, branch, end, centreY, radius, tint, startGrip);
            if (ghost)
                DrawTail(tail, false, true);
            else
                timelineTails.Add(tail);
        }
        if (n.Hold > 0)
        {
            bool rainbow = n.Touch && !n.Noise && !n.Carrier;
            if (rainbow && !ghost)
            {
                float step = (right - x) / 4;
                for (int i = 0; i < 4; i++)
                    Span(x + step * i, x + step * (i + 1), y, thickness, touchBar[i]);
            }
            else
                Span(x, right, y, thickness, color);
            Tail(right, y, 3.6f, rainbow ? touchBar[3] : color, -1);
        }
        for (int b = 0; b < n.Slides.Count; b++)
        {
            if (ghost && SlideDrag && b != dragBranch)
                continue;
            var slide = n.Slides[b];
            float height = row / n.Slides.Count;
            float cy = y + (b + .5f) * height - row / 2;
            float start = Tx(n.Time + slide.Delay);
            float end = Tx(n.Time + slide.Delay + slide.Duration);
            string tint = slide.Mine ? mineTint : slide.Break ? "FF6032" : slide.Each ? gold : n.Carrier ? color : "87CEEB";
            if (ghost || selected.Contains(n) || session?.Current == n)
                Span(x + size / 2, start, cy, 1, tint);
            Tail(start, cy, Math.Min(6, height * .44f), tint, b, true);
            if (start < NoteTracks.Gutter)
                start += 6 * MathF.Ceiling((NoteTracks.Gutter - start) / 6);
            float limit = Math.Min(timelineW, end);
            for (float xx = start; xx < limit; xx += 6)
                Span(xx, Math.Min(xx + 3, limit), cy, Math.Min(thickness, height * .52f), tint);
            Tail(end, cy, Math.Min(4.5f, height * .42f), tint, b);
        }
        if (x < NoteTracks.Gutter + size / 2 || x > timelineW - size / 2)
            return;
        if (reference)
            DrawTrackHead(n, tool, x, y, size, color, opacity);
        else if (!ghost)
            timelineHits.Add((n, x, y, size));
        else if (drag is "move" or "lane" or "track" || ReferenceEquals(n, extensionPreview))
        {
            Dot(x, y, size * .68f, cyan, .24f);
            DrawTrackHead(n, tool, x, y, size, cyan, .85f);
        }
    }

    static string TrackColour(Note n, AlphaTool? tool) =>
        n.Mine ? mineTint : n.Flags.Contains('b') ? "FF6032" :
        tool is AlphaTool.Noise or AlphaTool.Borrow ? ExtensionColour(tool.Value) :
        n.Each ? gold : tool is { } kind ? ExtensionColour(kind) :
        n.Touch || n.Star ? "27C4FF" : "FFADCB";
}
