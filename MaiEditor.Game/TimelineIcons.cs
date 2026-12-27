namespace MaiEditor;

public partial class Studio
{
    readonly List<(Note Note, float X, float Y, float Size)> timelineHits = [];
    Texture? tapGlyph, holdGlyph, starGlyph;
    Texture Glyph(Note n) => n.Star ? starGlyph ??= MakeGlyph("star")
        : n.IsHold ? holdGlyph ??= MakeGlyph("hold") : tapGlyph ??= MakeGlyph("tap");

    Texture MakeGlyph(string kind)
    {
        return Paint("timeline/" + kind, 96, 96, g =>
        {
#if ANDROID || LINUX || WEB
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
    NoteTracks.Entry[]? preparedLayout;
    readonly record struct Head(float Size, AlphaTool? Tool, string Colour, Texture? Glyph, Color4 Tint);
    Head[] heads = [];
    double[] latestEnds = [];

    Head PrepareHead(Note n, float row)
    {
        var tool = AlphaStroke.ToolFor(n);
        float size = Math.Min(tool != null ? 16 : n.Star ? 17 : 14, row * .94f);
        string colour = TrackColour(n, tool);
        Texture? glyph = tool == null && !n.Touch && !n.DoubleStar && !n.Flags.Contains('x') ? Glyph(n) : null;
        var tint = Col(colour);
        if (n.Hidden && !n.Carrier) tint.A = .35f;
        return new(size, tool, colour, glyph, tint);
    }

    int FirstTrackNote()
    {
        if (preparedLayout != trackLayout)
        {
            heads = new Head[trackLayout.Length];
            latestEnds = new double[trackLayout.Length];
            double end = double.NegativeInfinity;
            for (int i = 0; i < trackLayout.Length; i++)
            {
                ref readonly var e = ref trackLayout[i];
                latestEnds[i] = end = Math.Max(end, e.End);
                heads[i] = PrepareHead(e.Note, e.RowHeight);
            }
            preparedLayout = trackLayout;
        }
        // 正在拖长的草稿可能从左侧重新进入视野。
        if (session != null) return 0;
        int lo = 0, hi = latestEnds.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (Tx(latestEnds[mid]) < NoteTracks.Gutter) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    void TimelineNotes()
    {
        ui.Batch = trackLayout.Length > 256 || referenceTracks.Length > 256;
        timelineHits.Clear();
        timelineTails.Clear();
        if (ShowReferences)
            foreach (var item in referenceTracks)
            {
                if (Tx(item.Note.Time) > timelineW) break;
                if (Tx(item.End) >= NoteTracks.Gutter) DrawTrackNote(item, false, true);
            }
        int first = FirstTrackNote(), last = first;
        // 先画所有长条和虚线，同拍头部保持原来的覆盖关系。
        for (; last < trackLayout.Length; last++)
        {
            ref readonly var e = ref trackLayout[last];
            if (Tx(e.Note.Time) > timelineW) break;
            if (session != null && session.Original == e.Note)
                DrawTrackNote(e with { Note = session.Current, End = session.Current.End }, false);
            else if ((e.Note.Hold > 0 || e.Note.Slides.Count > 0) && Tx(e.End) >= NoteTracks.Gutter)
                DrawTrackNote(e, false);
        }
        bool plain = ui.Batch && dragGhosts.Count == 0 && selected.Count == 0 && session == null;
        var dark = Col(ink);
        for (int i = first; i < last; i++)
        {
            ref readonly var e = ref trackLayout[i];
            var n = e.Note;
            var head = heads[i];
            if (session != null && session.Original == n)
            {
                n = session.Current;
                head = PrepareHead(n, e.RowHeight);
            }
            float x = Tx(n.Time), y = e.Y, size = head.Size;
            if (x < NoteTracks.Gutter + size / 2 || x > timelineW - size / 2) continue;
            timelineHits.Add((n, x, y, size));
#if !WEB
            if (plain && head.Glyph != null)
            {
                var images = CurrentBatch().Images;
                images.Add(new(Circle, new(x, y), new(size * 1.02f), 0, dark, false));
                images.Add(new(head.Glyph, new(x, y), new(size), 0, head.Tint, false));
                continue;
            }
#endif
            bool moving = HasDragPreview(n);
            if (TrackSelected(n) || session?.Current == n)
                Dot(x, y, size * .61f, cyan, moving ? .35f : 1);
            Dot(x, y, size * .51f, ink);
            DrawTrackHead(n, head.Tool, x, y, size, head.Colour, moving ? .45f : head.Tint.A);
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
            bool hot = hover == TailTarget(t) || t.Copies > 1 && hover is { } h &&
                h.Branch >= t.Branch && h.Branch < t.Branch + t.Copies && h == TailTarget(t with { Branch = h.Branch });
            if (!hot && (!selected.Contains(t.Note) || hover is { Head: true }) && Covered(t))
                continue;
            DrawTail(t, hot, false);
        }
        ui.Batch = false;
    }

    bool Covered(TailHit tail)
    {
        // 最大头部宽度为 17，遮挡检测半径不超过 10。草稿移动时列表可能临时失序。
        int lo = 0, hi = timelineHits.Count;
        if (session == null)
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (timelineHits[mid].X < tail.X - 10) lo = mid + 1;
                else hi = mid;
            }
        for (int i = lo; i < timelineHits.Count; i++)
        {
            var h = timelineHits[i];
            if (session == null && h.X > tail.X + 10) break;
            if (Math.Abs(h.X - tail.X) < h.Size * .55f && Math.Abs(h.Y - tail.Y) < h.Size * .55f) return true;
        }
        return false;
    }

    string DragDuration(double ms, double beat) => cfg.DragTimecode ? Stamp(ms) : Ui.F($"{ms / beat:0.###} 拍");
    string DragAt(double time, Chart? map = null)
    {
        if (cfg.DragTimecode) return Stamp(time);
        var timing = (map ?? Ruler).At(time);
        return Ui.F($"第 {1 + (time - timing.Time) / timing.Beat:0.###} 拍");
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
            string title = slide == null ? "Hold" : note.Slides.Count > 1 ? Ui.F($"分支 {dragBranch + 1}") : "Slide";
            if (drag == "slide-start")
                title += Ui.Tr(" 等待");
            info = $"{title}   {DragDuration(duration, GridFor(note).At(note.Time).Beat)}";
        }
        else
            info = drag == "move" ? Ui.F($"{dragGhosts.Count} 个物件    →    {DragAt(moveTarget, dragRuler)}") : $"{Ui.Tr(note.Kind)}    →    {note.Zone}{(note.Lane == 0 ? "" : note.Lane)}";
        float left = Math.Clamp(mouse.X, NoteTracks.Gutter + 118, timelineW - 118);
        float top = mouse.Y < 108 ? mouse.Y + 35 : mouse.Y - 35;
        top = Math.Clamp(top, 58, NoteTracks.Bottom - 16);
        Box(left - 116, top - 14, 232, 28, ink, .97f, 6);
        Label(info, left, top, 14, cyan, true, true, 218);
    }

    bool TrackSelected(Note note) => selected.Count != 0 && (selected.Contains(note) || selected.Contains(Edits.Source(note)));
    bool HasDragPreview(Note note) => dragGhosts.Count > 0 && TrackSelected(note) && (drag != "track" || note.Zone != "C") &&
        (!SlideDrag || Edits.BranchIndex(note) < 0 || Edits.BranchIndex(note) == dragBranch);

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
            Flat(glyph, x, y, size, size, colour, opacity);
            if (kind == AlphaTool.DSlide && note.DoubleStar)
                Flat(glyph, x, y, size, size, colour, opacity, 45);
            if (kind == AlphaTool.DTap && note.Star)
                Flat(ExtensionGlyph(AlphaTool.DSlide), x, y, size * .52f, size * .52f, colour, opacity);
        }
        else if (note.Touch)
        {
            if (note.Mine || note.Flags.Contains('b'))
                Ring(x, y, size * .48f, colour, 16, opacity);
            DrawTouchIcon(note, new(x, y), size, opacity);
        }
        else
        {
            Flat(Glyph(note), x, y, size, size, colour, opacity);
            if (note.DoubleStar)
                Flat(Glyph(note), x, y, size, size, colour, opacity, 36);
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
                Box(left, centreY - height / 2, length, height, reference ? referenceGrey : ghost ? cyan : tint, opacity);
        }
        void Tail(float end, float centreY, float radius, string tint, int branch, bool startGrip = false, int copies = 1)
        {
            if (reference || end < NoteTracks.Gutter + radius || end >= timelineW - radius)
                return;
            // Timing grips operate on the full token, using its original branch index.
            int sourceBranch = Edits.BranchIndex(n);
            var tail = new TailHit(Edits.Source(n), sourceBranch >= 0 ? sourceBranch : branch, end, centreY, radius, tint, startGrip, copies,
                copies > 1 ? row / n.Slides.Count : 0);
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
        // 同一条轨上小于一像素的相同分支合并绘制，点选时仍按原分支间距定位。
        var groups = ghost && SlideDrag || n.Slides.Count <= row ? null : Runs(n.Slides);
        for (int b = 0; b < n.Slides.Count; b++)
        {
            if (ghost && SlideDrag && b != dragBranch)
                continue;
            var slide = n.Slides[b];
            int copies = groups?.At(b) ?? 1;
            float spacing = row / n.Slides.Count;
            float height = spacing * copies;
            float cy = y + (b + .5f * copies) * spacing - row / 2;
            float start = Tx(n.Time + slide.Delay);
            float end = Tx(n.Time + slide.Delay + slide.Duration);
            string tint = slide.Mine ? mineTint : slide.Break ? "FF6032" : slide.Each ? gold : n.Carrier ? color : "87CEEB";
            if (ghost || TrackSelected(n) || session?.Current == n)
                Span(x + size / 2, start, cy, 1, tint);
            Tail(start, cy, Math.Min(6, height * .44f), tint, b, true, copies);
            if (start < NoteTracks.Gutter)
                start += 6 * MathF.Ceiling((NoteTracks.Gutter - start) / 6);
            float limit = Math.Min(timelineW, end);
            for (float xx = start; xx < limit; xx += 6)
                Span(xx, Math.Min(xx + 3, limit), cy, Math.Min(thickness, height * .52f), tint);
            Tail(end, cy, Math.Min(4.5f, height * .42f), tint, b, false, copies);
            b += copies - 1;
        }
        if (!ghost && !reference || x < NoteTracks.Gutter + size / 2 || x > timelineW - size / 2)
            return;
        if (reference)
            DrawTrackHead(n, tool, x, y, size, referenceGrey, opacity);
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
