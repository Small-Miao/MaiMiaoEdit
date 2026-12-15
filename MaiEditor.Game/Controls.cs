// 鼠标和键盘操作统一经过可撤销的谱面编辑。
using osu.Framework.Input.Events;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    readonly string[] routes = ["auto", "-", "<", ">", "^", "v", "V", "p", "q", "pp", "qq", "s", "z", "w"];
    string flags = "", length = "4:1";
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
        if (selected.Count == 1)
        {
            var n = focus!;
            ReplaceOne(n, edit(n));
            return;
        }
        var src = body;
        foreach (var n in selected.OrderByDescending(n => n.Position))
            src = Edits.Replace(src, n, edit(n));
        Commit(src);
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
        string src = body;
        if (move)
            foreach (var n in group.OrderByDescending(n => n.Position))
                src = Edits.Replace(src, n, "");
        double start = chart.Cells.FirstOrDefault()?.Time ?? 0;
        foreach (var g in group.GroupBy(n => n.Time))
        {
            src = Edits.Insert(src, new Codec().Parse(src, start), when + g.Key - group[0].Time, string.Join("/", g.Select(n => n.Raw)));
        }
        Commit(src);
        Seek(when);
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
        string mods = tool >= 4 ? flags.Replace("$", "") : flags.Replace("f", "");
        string span = "[" + (duration ?? length) + "]";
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
            Put(head + mods + (tool is 2 or 5 ? "h" + span : ""), when);
    }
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
            if (activeNode != null)
            {
                activeNode = null;
                return true;
            }
            if (pending.Active)
            {
                Safe(FinishSlide);
                return true;
            }
            pending.Clear();
            ResetDrawing();
            selected.Clear();
            tool = 0;
            return true;
        }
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
        if (e.ShiftPressed && BeginStarDrag())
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
        if (drag == "brush")
            return true;
        if (modal || welcome != null || ObjectDrag)
            return true;
        if (e.ControlPressed)
            SetZoom(targetZoom * (e.ScrollDelta.Y > 0 ? .8 : 1.25));
        else if (brushMode && tool == 3 && page == 1 && pending.Complete && choices.Length > 1 && (mouse - centre).Length < R * 1.18f)
            CycleStroke(e.ScrollDelta.Y > 0 ? -1 : 1);
        else if (page == 2 && Over(16, 200 + extraY / 2, W - 528, 540))
            pointScroll = Math.Clamp(pointScroll - Math.Sign(e.ScrollDelta.Y), 0, Math.Max(0, chart.Tempos.Count - 12));
        else
            Step(e.ScrollDelta.Y > 0 ? -1 : 1);
        return true;
    }
    protected override void OnKeyUp(KeyUpEvent e)
    {
        fastMetronome = e.ControlPressed;
        if (e.Key == Key.T && page == 2)
            tapButton.Release(e);
        base.OnKeyUp(e);
    }
    void UndoDraftPoint()
    {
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
        if (!modal && e.Key == Key.F10)
        {
            if (!e.Repeat)
                ToggleMute();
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
            if (e.Repeat && e.Key is not (Key.Left or Key.Right))
                return;
            if (activeNode != null && e.Key == Key.Escape)
            {
                activeNode = null;
                return;
            }
            if (pending.Active)
            {
                if (e.Key == Key.Enter)
                {
                    FinishSlide();
                    return;
                }
                if (e.Key == Key.BackSpace || e.ControlPressed && e.Key == Key.Z)
                {
                    UndoDraftPoint();
                    return;
                }
                if (e.Key == Key.Escape)
                {
                    pending.Clear();
                    ResetDrawing();
                    return;
                }
            }
            if (e.ControlPressed)
            {
                switch (e.Key)
                {
                    case Key.O:
                        OpenDialog();
                        break;
                    case Key.N:
                        NewDoc();
                        break;
                    case Key.R:
                        Recover();
                        break;
                    case Key.S:
                        SaveDialog(e.ShiftPressed);
                        break;
                    case Key.Z:
                        doc.Undo(e.ShiftPressed);
                        Reload();
                        break;
                    case Key.Y:
                        doc.Undo(true);
                        Reload();
                        break;
                    case Key.A:
                        selected.UnionWith(chart.Notes);
                        break;
                    case Key.X:
                    case Key.C:
                        copied = selected.ToList();
                        if (e.Key == Key.X)
                            Transform(_ => "");
                        break;
                    case Key.V:
                        Paste(Snap(Time), copied);
                        break;
                    case Key.T:
                        ShowEditor();
                        break;
                    case Key.M:
                        Transform(n => Edits.Transform(n.Raw, 0, true));
                        break;
                }
                return;
            }
            switch (e.Key)
            {
                case Key.Space:
                    activeNode = null;
                    Toggle();
                    break;
                case Key.Home:
                    Seek(0);
                    break;
                case Key.End:
                    Seek(Duration);
                    break;
                case Key.Left:
                    Step(-1);
                    break;
                case Key.Right:
                    Step(1);
                    break;
                case Key.Delete:
                    Transform(_ => "");
                    break;
                case Key.Escape:
                    full = false;
                    pending.Clear();
                    ResetDrawing();
                    tool = 0;
                    selected.Clear();
                    break;
                case Key.F11:
                    WindowModeToggle();
                    break;
                case Key.F5:
                    Preview();
                    break;
                case Key.Tab:
                    compact = !compact;
                    break;
                case Key.T:
                    if (page == 2)
                        tapButton.Press(e);
                    else
                        Tap();
                    break;
                case Key.F1:
                case Key.F2:
                case Key.F3:
                case Key.F4:
                    page = e.Key switch
                    {
                        Key.F3 => 3,
                        Key.F4 => 2,
                        _ => (int)e.Key - (int)Key.F1
                    };
                    break;
                case >= Key.Number1 and <= Key.Number6:
                    tool = (int)e.Key - (int)Key.Number1;
                    selected.Clear();
                    pending.Clear();
                    ResetDrawing();
                    break;
            }
        });
        return true;
    }
}
