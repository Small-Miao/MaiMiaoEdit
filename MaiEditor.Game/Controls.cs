// 鼠标和键盘操作统一经过可撤销的谱面编辑。
#if !WEB
using osu.Framework.Input.Events;
#endif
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
    void Transform(Func<Note, string> edit)
    {
        if (selected.Count == 0)
            return;
#if !ANDROID && !WEB
        if (InRoom)
        {
            RoomNotes(selected.SelectMany(n => RoomChange(n, edit(n), n.Time, n.Stream)));
            return;
        }
#endif
        var updated = new List<Note>(selected.Count);
        var changes = new List<(Note, string)>(selected.Count);
        foreach (var n in selected)
        {
            string raw = edit(n);
            if (raw == n.Raw) { updated.Add(n); continue; }
            if (raw.Length != 0)
                updated.Add(Codec.ParseNote(raw, n.Position, n.Time, GridFor(n).At(n.Time).Beat) with { Stream = n.Stream });
            changes.Add((n, raw));
        }
        string src = Edits.ReplaceGroup(body, changes, chart);
        if (src == body)
            return;
        Commit(src);
        if (updated.Count != 0) SelectPlaced(updated.OrderBy(n => n.Time), 0, null);
    }
    Note? FindPlacement(Chart map, int stream, double time, string raw, int position = -1)
    {
        var slot = map.Notes.Where(n => n.Stream == stream && Math.Abs(n.Time - time) < .001).ToArray();
        var paths = VisualNotes(slot).Where(n => n.Raw == raw);
        return (position < 0 ? null : paths.FirstOrDefault(n => n.Position == position))
            ?? slot.FirstOrDefault(n => n.Raw == raw) ?? paths.LastOrDefault();
    }
    void Put(string raw, double when)
    {
        EnsureLayerWritable(EditStream);
#if !ANDROID && !WEB
        if (InRoom)
        {
            RoomNotes(MajdataCore.NoteSlotParser.SplitTopLevel(raw).SelectMany(s => RoomChange(null, s, when, EditStream)), cfg.AutoSeek ? when : null, true);
            return;
        }
#endif
        Commit(Edits.Insert(body, chart, when, raw, stream: EditStream));
        if (cfg.AutoSeek)
            Seek(when);
        var n = FindPlacement(EditMap, EditStream, when, raw)
            ?? EditMap.Notes.FirstOrDefault(n => n.Stream == EditStream && Math.Abs(n.Time - when) < .001);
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
        if (move)
        {
            foreach (var note in group) EnsureLayerWritable(note.Stream);
        }
        else EnsureLayerWritable(EditStream);
        if (move && Math.Abs(when - group[0].Time) < .00001)
            return;
#if !ANDROID && !WEB
        if (InRoom)
        {
            RoomNotes(VisualNotes(group).Select(n => new NoteEdit(move ? NoteIndex(n) : -1, n.Raw, when + n.Time - group[0].Time, Stream: move ? n.Stream : EditStream)), when);
            return;
        }
#endif
        string src = body;
        double start = (double)doc.FirstMilliseconds(doc.Level);
        if (move && group.Any(n => n.Stream != EditStream))
            src = AlphaEditing.MoveGroup(src, chart, start, when, group);
        else
        {
            if (move)
                src = Edits.ReplaceGroup(src, group.Select(n => (n, "")));
            src = Edits.InsertGroup(src, move ? new Codec().Parse(src, start) : chart, when, group, EditStream);
        }
        Commit(src);
        SelectPlaced(group, when - group[0].Time, move ? null : EditStream);
        Seek(when);
    }
    void SelectPlaced(IEnumerable<Note> group, double delta, int? stream)
    {
        var pending = VisualNotes(group).GroupBy(n => (Stream: stream ?? n.Stream, n.Raw))
            .ToDictionary(g => g.Key, g => new Queue<double>(g.Select(n => n.Time + delta)));
        foreach (var note in EditMap.Notes)
        {
            if (note.Slides.Count < 2) Match(note);
            else
            {
                var branches = Edits.VisualNotes(note);
                for (int i = branches.Count - 1; i >= 0; i--) Match(branches[i]);
            }
        }
        void Match(Note placed)
        {
            if (!pending.TryGetValue((placed.Stream, placed.Raw), out var queue) || !queue.TryPeek(out var time)) return;
            if (Math.Abs(placed.Time - time) > .001) return;
            selected.Add(placed);
            queue.Dequeue();
        }
    }
    void Duplicate()
    {
        if (selected.Count == 0)
            return;
        // 直接在原词元旁插入副本，保留反引号错位、变速和原有网格。
#if !ANDROID && !WEB
        if (InRoom)
        {
            RoomNotes(VisualNotes(selected).Select(n => new NoteEdit(NoteIndex(n), n.Raw, n.Time, true)));
            return;
        }
#endif
        var changes = new List<(Note, string)>();
        var copies = new HashSet<int>();
        int offset = 0;
        foreach (var note in chart.Notes)
        {
            offset += Math.Max(1, note.Slides.Count);
            if (note.Slides.Count < 2 && !selected.Contains(note)) continue;
            var paths = Edits.VisualNotes(note).Where(TrackSelected).Select(n => n.Raw).ToArray();
            if (paths.Length == 0) continue;
            changes.Add((note, SlideMerge.Join(paths.Prepend(note.Raw))));
            foreach (var _ in paths) copies.Add(offset++);
        }
        Commit(Edits.ReplaceGroup(body, changes));
        foreach (var (index, note) in VisualNotes(chart.Notes).Index())
            if (copies.Contains(index)) selected.Add(note);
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
                    Msg(Ui.Tr("请点击外圈设置起点"));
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
        if (!LayerEditable(n.Stream)) return;
        if (!extend)
            selected.Clear();
        else if (n.Slides.Count > 1)
            selected.ExceptWith(Edits.VisualNotes(n));
        else if (Edits.BranchIndex(n) >= 0)
            selected.Remove(Edits.Source(n));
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
    D.RectangleF discSelectArea;
    bool SelectingNotes => drag is "box" or "track-box";

    // 绘制和松手共用屏幕矩形。拖出圆周仍有效，跨面板时只保留起拖区内的部分。
    D.RectangleF NoteBox(bool timeline)
    {
        D.RectangleF area = timeline ? new(trackGutter, NoteTracks.MenuHeight, trackWidth, NoteTracks.Height) : discSelectArea;
        return D.RectangleF.Intersect(area, new(Math.Min(down.X, mouse.X), Math.Min(down.Y, mouse.Y),
            Math.Abs(mouse.X - down.X), Math.Abs(mouse.Y - down.Y)));
    }

    void SelectInBox(bool timeline)
    {
        var box = NoteBox(timeline);
        // 缩放后的屏幕坐标往返会有浮点误差。中心落在任一条边上也算框内。
        box.Inflate(.001f, .001f);
        selected.Clear();
        if (timeline)
        {
            // 同拍同轨也可能分行，按已绘制的物件头中心判断，长条和尾点不参与。
            foreach (var hit in timelineHits)
                if (box.Contains(hit.X, hit.Y)) selected.Add(hit.Note);
        }
        else
        {
            foreach (var (point, note) in targets)
                if (box.Contains(point.X, point.Y)) selected.Add(note);
        }
    }

    void UpdateMouse(MouseEvent e) => mouse = stage.ToLocalSpace(e.ScreenSpaceMousePosition);
    protected override bool OnMouseMove(MouseMoveEvent e)
    {
        if (ObjectDrag && args.Contains("--slide-audit"))
            return true;
        if (modal || (welcome != null && drag != "list-scroll"))
            return true;
        UpdateMouse(e);
        if (full)
        {
            WakePreview();
            if (SeekingPreview) DragPreview();
            return true;
        }
        if (drag == "list-scroll")
        {
            trackChange?.Invoke(activeTrack.First(mouse.Y, trackGrab));
            return true;
        }
        if (designDrag != null) { Safe(() => MoveDesign(mouse)); return true; }
        if (ExtensionDrag)
        {
            if (extensionHandle != null) Safe(ResizeExtension);
            return true;
        }
        if (drag == "brush")
        {
            SampleStroke();
            return true;
        }
        if (ObjectDrag)
            Safe(UpdateObjectDrag);
        if (drag == "summary")
            Seek((mouse.X - 150) * Duration / summaryW);
        if (drag == "seek")
            Seek(baseTime + (down.X - mouse.X) * zoom / trackWidth);

        return true;
    }
    protected override bool OnMouseDown(MouseDownEvent e)
    {
        UpdateMouse(e);
        if (modal || welcome != null || drag == "list-scroll")
            return true;
        if (full)
        {
            Safe(() => PreviewDown(e.Button == MouseButton.Left));
            return true;
        }
#if !ANDROID && !WEB
        if (OverChat && !ObjectDrag) return true;
        if (ChatVisible && !ChatDocked && mouse.Y < H - 50) { CloseChat(); return true; }
        if (InRoom && mouse.Y >= H - 50 && mouse.X >= W - 340 - chatWidth && mouse.X < W - 340) return false;
        if (following != default && mouse.Y >= 40) following = default;
#endif
        if (designDrag != null)
        {
            if (e.Button == MouseButton.Right) EndDesignDrag(true);
            return true;
        }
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
        if (drag == "brush" || SelectingNotes)
        {
            if (e.Button == MouseButton.Right)
                drag = "";
            return true;
        }
        if (OverLayers)
        {
            Safe(() => LayerMouse(e.Button, e.AltPressed));
            return true;
        }
        if (e.Button == MouseButton.Right)
        {
            if (connection != null || splitting || drag is "hold" or "seek" or "summary")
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
            if (DrawingExtension)
            {
                if (drag == "alpha-hold") ClearExtensionStroke();
                else Safe(() => FinishExtension());
                return true;
            }
            if (pending.Active)
            {
                Safe(FinishSlide);
                return true;
            }
#if !ANDROID
            if (Reviewing)
            {
                Safe(ReviewRightClick);
                return true;
            }
#endif
            if (page == 3 && mouse.Y >= NoteTracks.Top && mouse.Y < NoteTracks.Bottom)
            {
                Safe(DesignMenu);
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
        if (mouse.Y < 40)
        {
            if (session != null || mouse.X < menuEnd) return false;
            var header = clicks.LastOrDefault(c => c.bounds.Contains(mouse.X, mouse.Y)).action;
            if (header != null) Safe(header);
            return true;
        }
        if (mouse.Y >= H - 50 && mouse.X >= W - 340 || mouse.Y < NoteTracks.Bottom && mouse.X >= timelineW && mouse.X < W - 120)
            return false;
        if (session != null && (mouse.Y <= NoteTracks.Bottom || mouse.Y >= H - 50))
            return true;
#if !WEB
        if (panelSwitches.Any(b => b.Alpha > 0 && b.IsHovered) || panelSliders.Values.Any(b => b.Alpha > 0 && b.IsHovered))
            return false;
        if (buttons.Any(b => b.Alpha > 0 && b.IsHovered) || toolsUI.Any(b => b.Alpha > 0 && b.IsHovered))
            return false;
#endif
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
        if (Over(trackGutter, 40, trackWidth, NoteTracks.Height))
        {
            if (track.IsRunning)
                Toggle();
#if !ANDROID
            if (Reviewing && !ReviewEditing)
            {
                drag = "seek";
                return true;
            }
#endif
            if (page == 3)
            {
                if (!StartDesignDrag(mouse))
                {
                    if (!e.ShiftPressed) ClearEffects();
                    drag = e.ShiftPressed ? "event-range" : "seek";
                }
                return true;
            }
            if (DrawingExtension)
            {
                BeginExtensionTrack();
                return true;
            }
            if (e.ShiftPressed)
            {
                ResetPicks();
                drag = "track-box";
            }
            else if (!BeginTimelineDrag(e.ControlPressed, e.AltPressed))
                drag = "seek";
            return true;
        }
#if !ANDROID
        if (Reviewing)
        {
            if (mouse.X >= ReviewLeft || mouse.Y < NoteTracks.Bottom + reviewToolbar || mouse.Y > H - 50 - reviewFooter) return false;
            if (OverOriginal)
            {
                Safe(OriginalClick);
                return true;
            }
            if (ReviewEditing && mouse.X < reviewRail) return false;
            if (ReviewEditing) review!.Old = false;
        }
#endif
        if (page == 3 && StartCoordinateDrag(mouse)) return true;
        if (extensionShelf != null)
        {
            if (mouse.X >= 240 && mouse.X < W - 360 && mouse.Y >= NoteTracks.Bottom && mouse.Y < H - 50)
                Safe(BeginExtension);
            return true;
        }
        if (!ComposeSurface)
            return true;
        if (tool == 0 && session == null && activeNode == null)
        {
            if (!discSelectArea.Contains(mouse.X, mouse.Y)) return true;
        }
        else if (Vector2.Distance(centre, DiscPointer) > R * 1.18f)
            return true;
        if (onAlphaSurface && !Over(backgroundArea.X, backgroundArea.Y, backgroundArea.Width, backgroundArea.Height))
            return true;
#if !ANDROID && !WEB
        if (tool == 3 && !pending.Active && sentEdit != default)
        {
            Msg(Ui.Tr("上一条编辑正在同步，请稍候"));
            return true;
        }
#endif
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
                drag = "box";
        }
        else if (tool is 2 or 5)
            BeginHold();
        else
            Safe(() => Place(DiscPointer));
        return true;
    }
    protected override void OnMouseUp(MouseUpEvent e)
    {
        if (drag == "list-scroll")
        {
            if (e.Button == MouseButton.Left) StopListScroll();
            return;
        }
        if (modal || welcome != null || SelectingNotes && e.Button != MouseButton.Left)
            return;
        UpdateMouse(e);
        if (full)
        {
            if (e.Button == MouseButton.Left && SeekingPreview)
            {
                DragPreview();
                WakePreview();
                drag = "";
            }
            return;
        }
        if (designDrag != null)
        {
            if (e.Button == MouseButton.Left) Safe(() => { MoveDesign(mouse); EndDesignDrag(); });
            return;
        }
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
        if (ExtensionDrag)
        {
            if (e.Button == MouseButton.Left) Safe(EndExtension);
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
                else if (op == "box")
                    selected.Clear();
                // Shift 仅在拖动时改为框选，单击物件仍沿用普通点选和轮选规则。
                else if (op == "track-box" && BeginTimelineDrag(e.ControlPressed, e.AltPressed) && ObjectDrag)
                    FinishObjectDrag();
                return;
            }
            switch (op)
            {
                case "event-range":
                    SetDesignSelection(designSelection.Concat(designHits.Where(h => h.Left <= Math.Max(down.X, mouse.X) && h.Right >= Math.Min(down.X, mouse.X) &&
                        h.Y >= Math.Min(down.Y, mouse.Y) - 11 && h.Y <= Math.Max(down.Y, mouse.Y) + 11).Select(h => h.Clip.Token)));
                    break;
                case "track-box" or "box":
                    SelectInBox(op == "track-box");
                    break;
            }
        });
    }
    protected override bool OnScroll(ScrollEvent e)
    {
        UpdateMouse(e);
#if !ANDROID
        if (Reviewing && !full && !modal && mouse.X >= ReviewLeft && mouse.Y >= NoteTracks.Bottom && mouse.Y < H - 50) return true;
#if !WEB
        if (OverChat && !modal) return true;
#endif
#endif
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
        if (modal || welcome != null || ObjectDrag || designDrag != null || drag == "list-scroll")
            return true;
        if (full)
        {
            WakePreview();
            Step(e.ScrollDelta.Y > 0 ^ cfg.InvertWheel ? -1 : 1);
            return true;
        }
        if (session == null && Over(SnapLeft, snapTop, snapWidth, snapHeight) && e.ScrollDelta.Y != 0)
        {
            StepSnap(Math.Sign(e.ScrollDelta.Y), mouse.Y >= snapTop + 60);
            return true;
        }
        if (OverLayers)
        {
            ScrollLayers(-Math.Sign(e.ScrollDelta.Y));
            return true;
        }
        if (page == 3 && mouse.Y < NoteTracks.Bottom && (mouse.X < trackGutter || e.ShiftPressed))
        {
            ScrollDesign(-Math.Sign(e.ScrollDelta.Y));
            return true;
        }
        if (session != null && !pending.Active)
        {
            if (mouse.X > W - 360)
                partScroll = Math.Clamp(partScroll - Math.Sign(e.ScrollDelta.Y), 0, Math.Max(0, session.Path.Parts.Count - partRows));
            return true;
        }
        if (e.ControlPressed)
            SetZoom(targetZoom * (e.ScrollDelta.Y > 0 ? .8 : 1.25));
        else if (brushMode && tool == 3 && ComposeSurface && pending.Complete && choices.Length > 1 && (DiscPointer - centre).Length < R * 1.18f)
            CycleStroke(e.ScrollDelta.Y > 0 ? -1 : 1);
        else if (page == 4 && Over(W - 454, NoteTracks.Bottom, 454, workHeight))
            ScrollFindings(-Math.Sign(e.ScrollDelta.Y) * 3);
        else if (page == 2 && alphaDesk == null && Over(0, 178 + extraY / 2, W - 512, 592))
            ScrollTiming(-Math.Sign(e.ScrollDelta.Y));
        else
            Step(e.ScrollDelta.Y > 0 ^ cfg.InvertWheel ? -1 : 1);
        return true;
    }
    protected override void OnKeyUp(KeyUpEvent e)
    {
        fastMetronome = e.ControlPressed;
#if !ANDROID
        if (e.Key == compareKey) { heldOriginal = false; compareKey = Key.Unknown; }
#endif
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
        if (drag == "list-scroll")
        {
            if (e.Key == Key.Escape) StopListScroll();
            return true;
        }
#if !WEB
        if (designShelf is { Scrubbing: true } inspector)
        {
            if (e.Key == Key.Escape) inspector.FinishScrub(true);
            return true;
        }
#endif
#if !ANDROID
#if !WEB
        if (HandleChatKey(e) || !modal && (ChatTyping || ReviewTyping)) return true;
#endif
#endif
        if (welcome != null)
            return true;
#if !WEB
        if (settings != null && !modal) return true;
#endif
        if (designDrag != null)
        {
            if (e.Key == Key.Escape) EndDesignDrag(true);
            return true;
        }
        if (ObjectDrag)
        {
            if (e.Key == Key.Escape)
                ClearObjectDrag();
            return true;
        }
        if (drag == "brush" || SelectingNotes)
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
            if (full && e.Key == Key.Escape)
            {
                Preview();
                return;
            }
            var cmd = MatchKey(Chord(e));
            if (!full && session == null && cmd == null && e.ShiftPressed && !e.ControlPressed && !e.AltPressed &&
                e.Key >= Key.Number1 && e.Key <= Key.Number9)
            {
                beatDivisor.SetArbitraryDivisor(e.Key - Key.Number0);
                return;
            }
#if WEB
            if (!full && session == null && Over(SnapLeft, snapTop, snapWidth, 40) && e.Key is Key.Left or Key.Right)
            {
                StepSnap(e.Key == Key.Left ? -1 : 1, false);
                return;
            }
#endif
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
            if (DrawingExtension)
            {
                if (e.Key is Key.Enter or Key.KeypadEnter) FinishExtension();
                else if (e.Key == Key.BackSpace || cmd == Cmd.Undo) UndoExtensionPoint();
                else if (e.Key == Key.Escape) ClearExtensionStroke();
                else if (cmd is { } change && (change is Cmd.Mute or Cmd.PathBreak or Cmd.PathMine || flagCommands.ContainsKey(change)))
                    RunCommand(change, e);
                return;
            }
            if (extensionShelf != null && e.Key == Key.Escape) { CloseExtensions(); return; }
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
                if (page == 3 && designSelection.Count != 0 && !full) { ClearEffects(); return; }
#if !ANDROID
                if (!full && Reviewing && review!.Conversation != null) { FinishDiscussion(); return; }
#endif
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
