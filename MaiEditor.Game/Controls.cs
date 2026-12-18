// 鼠标和键盘操作统一经过可撤销的谱面编辑。
using osu.Framework.Input.Events;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    readonly string[] routes = ["auto", "-", "<", ">", "^", "v", "V", "p", "q", "pp", "qq", "s", "z", "w"];
    string length = "4:1";
    int route;
    string drag = "";
    Vector2 down;
    double baseTime;
    Note? grabbed;
    List<Note> copied = [];
    int Lane(Vector2 p) => 1 + ((int)Math.Floor((Angle(p - centre) + 450) / 45) % 8);
    void Preview()
    {
        full = !full;
        if (full && !track.IsRunning)
            Toggle();
    }
    void Transform(Func<Note, string> edit)
    {
        if (selected.Count == 0)
            return;
        var indices = chart.Notes.Select((n, i) => (n, i)).Where(p => selected.Contains(p.n)).ToArray();
        bool preserve = true;
        var src = body;
        foreach (var (n, _) in indices.Reverse())
        {
            string raw = edit(n);
            if (raw == n.Raw)
                continue;
            if (raw.Length == 0)
                preserve = false;
            else
                Codec.ParseNote(raw, n.Position, n.Time, chart.At(n.Time).Beat);
            src = Edits.Replace(src, n, raw);
        }
        if (src == body)
            return;
        Commit(src);
        if (preserve)
            foreach (var (_, index) in indices)
                selected.Add(chart.Notes[index]);
    }
    void Put(string raw, double when)
    {
        Commit(Edits.Insert(body, chart, when, raw));
        if (cfg.AutoSeek)
            Seek(when);
        // 同拍插入写在原有物件前方，选中新写入的词元。
        var n = chart.Notes.FirstOrDefault(n => Math.Abs(n.Time - when) < .001 && n.Raw == raw)
              ?? chart.Notes.FirstOrDefault(n => Math.Abs(n.Time - when) < .001);
        if (n != null)
        {
            selected.Add(n);
            Sound(n.Touch ? "touch" : n.Flags.Contains('b') ? "break" : "judge");
        }
    }
    void Paste(double when, IEnumerable<Note> notes, bool move = false)
    {
        var group = notes.OrderBy(n => n.Time).ToList();
        if (group.Count == 0)
            return;
        if (move && Math.Abs(when - group[0].Time) < .00001)
            return;
        string src = body;
        if (move)
            foreach (var n in group.OrderByDescending(n => n.Position))
                src = Edits.Replace(src, n, "");
        double start = chart.Cells.FirstOrDefault()?.Time ?? 0;
        src = Edits.InsertGroup(src, move ? new Codec().Parse(src, start) : chart, when, group);
        Commit(src);
        // 插入的词元在该时间格原有内容之前。即使与原件完全重叠，也始终选中新粘贴的副本。
        int index = 0;
        foreach (var placed in chart.Notes)
        {
            if (index >= group.Count)
                break;
            var source = group[index];
            if (Math.Abs(placed.Time - (when + source.Time - group[0].Time)) > .001 || placed.Raw != source.Raw)
                continue;
            selected.Add(placed);
            index++;
        }
        Seek(when);
    }
    void Duplicate()
    {
        if (selected.Count == 0)
            return;
        // 直接在原词元旁插入副本，保留反引号错位、变速和原有网格。
        var indices = chart.Notes.Select((note, index) => (note, index)).Where(x => selected.Contains(x.note)).ToList();
        string src = body;
        foreach (var (note, _) in indices.AsEnumerable().Reverse())
            src = Edits.Replace(src, note, note.Raw + "/" + note.Raw);
        Commit(src);
        for (int i = 0; i < indices.Count; i++)
            selected.Add(chart.Notes[indices[i].index + i + 1]);
    }
    void Place(Vector2 p, string? duration = null, double? at = null)
    {
        int lane = Lane(p);
        string head = lane.ToString();
        double when = at ?? PlacementSnap(p)?.Time ?? Snap(Time);
        if (tool >= 4)
        {
            var z = SensorAt(p);
            head = z.Zone + (z.Lane == 0 ? "" : z.Lane);
        }
        if (tool == 3)
        {
            if (!pending.Active)
            {
                if (Playing)
                    Toggle();
                selected.Clear();
            }
            if ((p - centre).Length < .74f * R)
            {
                if (!pending.Active)
                {
                    Msg("请点击外圈设置起点");
                    return;
                }
                var bend = BendAt(pending.Last, p);
                if (pending.Via != 0)
                    pending.Undo();
                route = bend == null ? 0 : Array.IndexOf(routes, bend);
                return;
            }
            pending.Add(lane, routes[route], when);
            if (pending.Complete)
                route = 0;
            return;
        }
        if (tool != 0)
            PlaceSimple(head, tool, when, duration);
    }
    void PlaceSimple(string head, int kind, double when, string? duration = null) =>
        Put(head + HeadFlagsFor(kind) + (kind is 2 or 5 ? "h[" + (duration ?? length) + "]" : ""), when);
    void Select(Note n, bool extend = false)
    {
        if (!extend)
            selected.Clear();
        if (!selected.Add(n))
            selected.Remove(n);
        if (cfg.AutoSeek)
            Seek(n.Time);
    }
    Note? PickDisc(Vector2 cursor)
    {
        Note? hit = null;
        float best = 32;
        foreach (var (point, note) in targets)
        {
            float distance = Vector2.Distance(point, cursor);
            if (distance >= best)
                continue;
            best = distance;
            hit = note;
        }
        return hit;
    }
    Note? PickTimeline(Vector2 cursor)
    {
        Note? hit = null;
        float best = float.MaxValue;
        foreach (var (note, x, y, size) in timelineHits)
        {
            float dx = Math.Abs(x - cursor.X), dy = Math.Abs(y - cursor.Y);
            if (dx > Math.Max(5, size * .6f) || NoteTracks.At(cursor.Y) != NoteTracks.Lane(note) || dy > NoteTracks.LaneHeight / 2 || dx + dy >= best)
                continue;
            best = dx + dy;
            hit = note;
        }
        return hit;
    }
    void UpdateMouse(MouseEvent e) => mouse = stage.ToLocalSpace(e.ScreenSpaceMousePosition);
    protected override bool OnMouseMove(MouseMoveEvent e)
    {
        if (ObjectDrag && args.Contains("--slide-audit"))
            return true;
        if (modal || welcome != null)
            return true;
        UpdateMouse(e);
        if (drag == "brush")
        {
            SampleStroke();
            return true;
        }
        if (ObjectDrag)
            Safe(UpdateObjectDrag);
        if (drag == "slider")
            moveSlider?.Invoke(mouse.X);
        if (drag == "summary")
            Seek((mouse.X - 150) * Duration / summaryW);
        if (drag == "seek")
            Seek(baseTime + (down.X - mouse.X) * zoom / trackWidth);

        return true;
    }
    protected override bool OnMouseDown(MouseDownEvent e)
    {
        UpdateMouse(e);
        if (modal || welcome != null)
            return true;
        if (popup != null)
        {
            if (InPopup(mouse) || !chooser)
            {
                Safe(() => PopupDown(e.Button, e.ControlPressed));
                return true;
            }
            ClosePopup();
        }
        if (ObjectDrag)
        {
            if (e.Button == MouseButton.Right)
                ClearObjectDrag();
            return true;
        }
        if (drag == "brush")
        {
            if (e.Button == MouseButton.Right)
                drag = "";
            return true;
        }
        if (e.Button == MouseButton.Right)
        {
            if (connection != null || splitting || drag is "hold" or "range" or "box" or "seek" or "summary")
            {
                CancelDrawing();
                return true;
            }
            if (activeNode != null)
            {
                activeNode = null;
                drag = "";
                return true;
            }
            if (pending.Active)
            {
                Safe(FinishSlide);
                return true;
            }
            Safe(ContextMenuAtMouse);
            return true;
        }
        if (e.Button != MouseButton.Left)
            return false;
        down = mouse;
        baseTime = Time;
        drag = "";
        grabbed = null;
        if (full)
        {
            Preview();
            return true;
        }
        if (mouse.Y < 40 || mouse.Y >= H - 50 && mouse.X >= W - 340 || mouse.Y < NoteTracks.Bottom && mouse.X >= timelineW && mouse.X < W - 120)
            return false;
        if (session != null && (mouse.Y <= NoteTracks.Bottom || mouse.Y >= H - 50))
            return true;
        if (buttons.Any(b => b.Alpha > 0 && b.IsHovered) || toolsUI.Any(b => b.Alpha > 0 && b.IsHovered) || tabs.IsHovered)
            return false;
        var action = clicks.LastOrDefault(c => c.bounds.Contains(mouse.X, mouse.Y)).action;
        if (action != null)
        {
            Safe(action);
            return true;
        }
        if (Over(150, H - 50, summaryW, 50))
        {
            drag = "summary";
            Seek((down.X - 150) * Duration / summaryW);
            return true;
        }
        if (Over(NoteTracks.Gutter, 40, trackWidth, NoteTracks.Height))
        {
            if (track.IsRunning)
                Toggle();
            if (!BeginTimelineDrag(e.ControlPressed, e.AltPressed))
                drag = e.ShiftPressed ? "range" : "seek";
            return true;
        }
        if (page != 1 || Vector2.Distance(centre, mouse) > R * 1.18f)
            return true;
        if (session != null && (!pending.Active || connection != null))
        {
            Safe(() => SlideDown());
            return true;
        }
        if (session == null && e.ShiftPressed && BeginStarDrag())
            return true;
        if (tool == 3 && brushMode && e.Button == MouseButton.Left && activeNode == null)
        {
            BeginStroke();
            return true;
        }
        if (SelectNode())
            return true;
        if (tool == 3 && slideMode == SlideMode.Sensors)
        {
            if (e.Button == MouseButton.Left)
                Safe(PickZone);
            return true;
        }
        if (tool == 0)
        {
            var pick = PickDisc(mouse);
            if (pick != null)
            {
                BeginObjectDrag(pick, "lane", extend: e.ControlPressed);
            }
            else
            {
                selected.Clear();
                drag = "box";
            }
        }
        else if (tool is 2 or 5)
            BeginHold();
        else
            Safe(() => Place(mouse));
        return true;
    }
    protected override void OnMouseUp(MouseUpEvent e)
    {
        if (modal || welcome != null)
            return;
        UpdateMouse(e);
        if (ObjectDrag)
        {
            if (e.Button == MouseButton.Left)
                Safe(FinishObjectDrag);
            return;
        }
        if (drag == "brush")
        {
            if (e.Button == MouseButton.Left)
                Safe(EndStroke);
            return;
        }
        string op = drag;
        drag = "";
        if (op == "node")
        {
            if (Vector2.Distance(mouse, down) > 5)
                Safe(ApplyNode);
            return;
        }
        if (op == "slider")
        {
            moveSlider = null;
            return;
        }
        Safe(() =>
        {
            var dx = mouse.X - down.X;
            if (op == "hold")
            {
                FinishHold(dx);
                return;
            }
            if (Vector2.Distance(mouse, down) < 4)
            {
                if (op == "seek")
                    Seek(Snap(Ms(mouse.X)));
                return;
            }
            switch (op)
            {
                case "range":
                    selected.Clear();
                    foreach (var n in chart.Notes.Where(n => Tx(n.Time) >= Math.Min(down.X, mouse.X) && Tx(n.Time) <= Math.Max(down.X, mouse.X)))
                        selected.Add(n);
                    break;
                case "box":
                    foreach (var a in targets.Where(a => (a.p.X - down.X) * (a.p.X - mouse.X) <= 0 && (a.p.Y - down.Y) * (a.p.Y - mouse.Y) <= 0))
                        selected.Add(a.n);
                    break;
            }
        });
    }
    protected override bool OnScroll(ScrollEvent e)
    {
        if (popup != null)
        {
            if (!chooser || InPopup(mouse))
            {
                ScrollPopup(-Math.Sign(e.ScrollDelta.Y));
                return true;
            }
            ResetPicks();
        }
        if (drag == "brush")
            return true;
        if (modal || welcome != null || ObjectDrag)
            return true;
        if (session != null && !pending.Active)
        {
            if (mouse.X > W - 360)
                partScroll = Math.Clamp(partScroll - Math.Sign(e.ScrollDelta.Y), 0, Math.Max(0, session.Path.Parts.Count - partRows));
            return true;
        }
        if (e.ControlPressed)
            SetZoom(targetZoom * (e.ScrollDelta.Y > 0 ? .8 : 1.25));
        else if (brushMode && tool == 3 && page == 1 && pending.Complete && choices.Length > 1 && (mouse - centre).Length < R * 1.18f)
            CycleStroke(e.ScrollDelta.Y > 0 ? -1 : 1);
        else if (page == 2 && Over(16, 200 + extraY / 2, W - 528, 540))
            pointScroll = Math.Clamp(pointScroll - Math.Sign(e.ScrollDelta.Y), 0, Math.Max(0, chart.Tempos.Count - 12));
        else
            Step(e.ScrollDelta.Y > 0 ^ cfg.InvertWheel ? -1 : 1);
        return true;
    }
    protected override void OnKeyUp(KeyUpEvent e)
    {
        fastMetronome = e.ControlPressed;
        if (e.Key == pressedTap && pressedTap != Key.Unknown)
        {
            tapButton.Release(e);
            pressedTap = Key.Unknown;
        }
        base.OnKeyUp(e);
    }
    void UndoDraftPoint()
    {
        if ((session != null || converting != null) && pending.Segments.Count == 0 && pending.Via == 0 && touchRoute?.Previous == null)
            return;
        if (slideMode == SlideMode.Sensors)
            UndoZone();
        else if (brushMode)
            UndoStroke();
        else
            pending.Undo();
    }
    protected override bool OnKeyDown(KeyDownEvent e)
    {
        if (welcome != null)
            return true;
        if (ObjectDrag)
        {
            if (e.Key == Key.Escape)
                ClearObjectDrag();
            return true;
        }
        if (drag == "brush")
        {
            if (e.Key == Key.Escape)
                drag = "";
            return true;
        }
        fastMetronome = e.ControlPressed;
        if (modal)
        {
            if (e.Key == Key.Escape)
                dialogs.Peek().Close();
            return true;
        }
        Safe(() =>
        {
            if (PopupKey(e.Key))
                return;
            var cmd = MatchKey(Chord(e));
            if (e.Repeat && cmd is not (Cmd.Previous or Cmd.Next))
                return;
            if (connection != null)
            {
                if (e.Key == Key.Escape)
                    CancelDrawing();
                return;
            }
            if (activeNode != null && e.Key == Key.Escape)
            {
                activeNode = null;
                drag = "";
                return;
            }
            if (pending.Active)
            {
                if (e.Key is Key.Enter or Key.KeypadEnter)
                    FinishSlide();
                else if (e.Key == Key.BackSpace || cmd == Cmd.Undo)
                    UndoDraftPoint();
                else if (e.Key == Key.Escape)
                    CancelDrawing();
                else if (cmd is { } action && (action is Cmd.Mute or Cmd.SpinStar or Cmd.PathBreak or Cmd.PathMine || flagCommands.ContainsKey(action)))
                    RunCommand(action, e);
                return;
            }
            if (session != null && e.Key is Key.Escape or Key.Enter or Key.KeypadEnter)
            {
                if (e.Key == Key.Escape && splitting)
                    splitting = false;
                else
                    EndSlideEdit(e.Key != Key.Escape);
                return;
            }
            if (e.Key == Key.Escape)
            {
                full = false;
                CancelDrawing();
                tool = 0;
                selected.Clear();
                ResetPicks();
            }
            else if (cmd is { } key)
                RunCommand(key, e);
        });
        return true;
    }
}
