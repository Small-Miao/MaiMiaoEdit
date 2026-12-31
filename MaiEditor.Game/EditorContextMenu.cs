namespace MaiEditor;

public partial class Studio
{
    Option CommandOption(Cmd cmd, string? label = null, bool enabled = true, bool danger = false) =>
        new(label ?? commands[(int)cmd].Name, enabled ? () => RunCommand(cmd) : null, Shortcut(cmd), Danger: danger);

    void ContextMenuAtMouse()
    {
        if (full || !ComposeSurface)
            return;
        Vector2 at = mouse;
        Vector2 local = DiscPointer;
        bool onTrack = Over(trackGutter, 40, trackWidth, NoteTracks.Height);
        if (session is { } edit)
        {
            if (at.X > W - 360 && at.Y - extraY / 2 is >= 310 and < 538)
            {
                int row = (int)((at.Y - extraY / 2 - 310) / 38) + partScroll;
                if (row < edit.Path.Parts.Count)
                    SelectPart(edit.Branch, row);
            }
            else if (HitPart(local) is { } part)
                SelectPart(part.Branch, part.Part);
            PartMenu(at);
            return;
        }
        if (onTrack)
        {
            CollectPicks(at);
            if (pickGroup.Count > 0)
            {
                ObjectMenu(at, CurrentPick(), pickGroup.ToArray());
                return;
            }
        }
        else if (page == 1 && (at.X < (compact ? 0 : 240) || at.X > W - (compact ? 0 : 360) || at.Y < NoteTracks.Bottom || at.Y >= H - 50))
            return;
        else if (PickDisc(at) is { } note)
        {
            ObjectMenu(at, new(note, "move"), []);
            return;
        }
        else if (focus is { Slides.Count: > 0 } slide && nodeHits.Any(h => Vector2.Distance(h.Position, local) < 20))
        {
            var node = nodeHits.OrderBy(h => Vector2.Distance(h.Position, local)).First().Node;
            StartSlideEdit(slide, node.Branch, node.Part);
            PartMenu(at);
            return;
        }
        var time = onTrack ? Snap(Ms(at.X)) : PlacementSnap(local)?.Time ?? Snap(Time);
        int lane = onTrack ? NoteTracks.At(at.Y) : Lane(local);
        if (lane is < 1 or > 8)
            lane = 1;
        string touch = "A" + lane;
        if (!onTrack && (local - centre).Length <= R)
        {
            var sensor = SensorAt(local);
            touch = sensor.Zone + (sensor.Lane == 0 ? "" : sensor.Lane);
        }
        void PlaceMenu()
        {
            ShowPopup(Ui.Tr("在此处放置"), [
                new("Tap", () => PlaceSimple(lane.ToString(), 1, time), lane.ToString()),
                new("Hold", () => PlaceSimple(lane.ToString(), 2, time), lane.ToString()),
                new("Slide", () => StartNewSlide(lane, time), Ui.Tr("起点 ") + lane),
                new("Touch", () => PlaceSimple(touch, 4, time), touch),
                new("Touch Hold", () => PlaceSimple(touch, 5, time), touch)
            ], at);
        }
        ShowPopup(Ui.F($"轨道 {lane}    ·    {Stamp(time)}"), [
            new(Ui.Tr("粘贴到此时间"), copied.Count > 0 ? () => Paste(time, copied) : null, Shortcut(Cmd.Paste)),
            new(Ui.Tr("粘贴到此轨道"), copied.Count > 0 ? () => PasteAtLane(time, lane) : null),
            new(Ui.Tr("在此处放置"), PlaceMenu, "›"),
            new(Ui.Tr("添加 BPM 控制点"), () => NumberDialog("BPM", EditMap.At(time).Bpm, v =>
            {
                if (v is < 1 or > 10000 || !double.IsFinite(v))
                    throw new FormatException(Ui.Tr("BPM 范围 1 至 10000"));
                EnsureLayerWritable(EditStream);
                Commit(Edits.Insert(body, chart, time, "(" + Number(v) + ")", true, EditStream));
            })),
            new(Ui.Tr("设置循环起点"), () => loopA = time),
            new(Ui.Tr("设置循环终点"), () => loopB = time),
            CommandOption(Cmd.LoopClear), CommandOption(Cmd.All), new(Ui.Tr("取消选择"), () => { selected.Clear(); tool = 0; })
        ], at);
    }
    void StartNewSlide(int lane, double time)
    {
        CancelDrawing();
        selected.Clear();
        tool = 3;
        Seek(time);
        pending.Add(lane, "auto", time);
        if (slideMode == SlideMode.Sensors)
            StartZoneRoute();
    }
    void PasteAtLane(double time, int lane)
    {
        var first = copied.OrderBy(n => n.Time).FirstOrDefault(n => n.Lane != 0);
        if (first == null)
        {
            Paste(time, copied);
            return;
        }
        Paste(time, copied.Select(n => n with { Raw = Edits.Transform(n.Raw, lane - first.Lane, false) }));
    }
    Option TransformOption(string label, int steps, bool mirror = false, Cmd? cmd = null)
    {
        string Change(Note n) => Edits.Transform(n.Raw, steps, mirror);
        return new(label, () => Transform(Change), cmd == null ? "" : Shortcut(cmd.Value), () =>
        {
            foreach (var n in selected)
            {
                if (selected.Count > 12 && (n.End + 320 < Time || n.Time > Time + Lead(n, cfg)))
                    continue;
                var preview = Codec.ParseNote(Change(n), n.Position, n.Time, GridFor(n).At(n.Time).Beat);
                preview.Speed = n.Speed;
                dragGhosts.Add(preview);
            }
            ghostRows = NoteTracks.Layout(dragGhosts);
        });
    }
    void ObjectMenu(Vector2 at, Target target, Target[] choices)
    {
        var note = target.Note;
        if (!selected.Contains(note))
            Choose(target);
        picked = target;
        bool single = selected.Count == 1;
        bool slide = single && note.Slides.Count != 0;
        int branch = Math.Max(0, target.Branch);
        void Back() => ObjectMenu(at, target, choices);
        void Sub(string name, IEnumerable<Option> options) =>
            ShowPopup(name, [.. options, new(Ui.Tr("‹   返回"), Back)], at);
        void MoreRotation() => Sub(Ui.Tr("旋转"), [
            TransformOption(Ui.Tr("逆时针 45°"), -1, cmd: Cmd.Left45), TransformOption(Ui.Tr("顺时针 45°"), 1, cmd: Cmd.Right45),
            TransformOption(Ui.Tr("逆时针 90°"), -2), TransformOption(Ui.Tr("顺时针 90°"), 2), TransformOption(Ui.Tr("旋转 180°"), 4),
            new(Ui.Tr("自定义角度"), () => NumberDialog(Ui.Tr("顺时针角度（45° 的整数倍）"), 45, degrees =>
            {
                if (!double.IsFinite(degrees) || degrees % 45 != 0)
                    throw new FormatException(Ui.Tr("角度需要是 45° 的整数倍"));
                Transform(n => Edits.Transform(n.Raw, (int)(degrees % 360 / 45), false));
            }))
        ]);
        void Types() => Sub(Ui.Tr("转换物件类型"), [
            .. new[] { "Tap", "Hold", "Touch", "Touch Hold" }
                .Select((label, i) => new Option(label, () => Transform(n => Codec.ConvertNote(n, i > 1, i % 2 != 0, length)))),
            new("Slide", single && note.Slides.Count == 0 ? () =>
            {
                StartNewSlide(note.Lane == 0 ? 8 : note.Lane, note.Time);
                converting = note;
                conversionModifiers = new() { Head = new(note.Flags.Where(c => c is 'b' or 'x' or 'm' or '$').ToArray()) };
                Msg(Ui.Tr("已固定起点，绘制后确认转换。Esc 保留原物件"));
            } : null, Ui.Tr("绘制轨迹"))
        ]);
        void Modifiers() => Sub(Ui.Tr("修饰符"), [.. flagCommands.Select(kv =>
        {
            var valid = selected.Where(n => Codec.SupportsFlag(n, kv.Value)).ToArray();
            int count = valid.Count(n => kv.Value == '!' ? n.Hidden : n.Flags.Contains(kv.Value));
            string mark = count == 0 ? "" : count == valid.Length ? "✓  " : "–  ";
            return CommandOption(kv.Key, mark + commands[(int)kv.Key].Name, valid.Length > 0);
        }), CommandOption(Cmd.SpinStar, enabled: selected.Any(n => Codec.SupportsFlag(n, '$'))),
            CommandOption(Cmd.PathBreak, enabled: selected.Any(n => n.Slides.Count > 0)),
            CommandOption(Cmd.PathMine, enabled: selected.Any(n => n.Slides.Count > 0))]);
        void SlideAction(Action<SlideEditor> action)
        {
            StartSlideEdit(note, branch);
            if (session != null)
                action(session);
        }
        void SlideOptions() => Sub(Ui.Tr("Slide   /   分支 ") + (branch + 1), [
            new(Ui.Tr("编辑轨迹"), () => StartSlideEdit(note, branch), Shortcut(Cmd.EditSlide)),
            new(Ui.Tr("追加一段"), () => SlideAction(e => BeginInsert(e.Path.Parts.Count)), Shortcut(Cmd.Append)),
            new(Ui.Tr("添加分支"), () => SlideAction(_ => BeginInsert(-1)), Shortcut(Cmd.NewBranch)),
            new(Ui.Tr("拆分段落"), () => SlideAction(_ => StartSplit()), Shortcut(Cmd.Split)),
            new(Ui.Tr("反转路径"), () => SlideAction(e => e.Reverse())),
            new(Ui.Tr("等待与滑动时长"), () => DurationDialog(note, true)),
            new(note.Hidden ? Ui.Tr("显示星头") : Ui.Tr("隐藏星头"), () => Transform(n => Codec.SetFlag(n, n.Flags.Contains('?') ? '?' : '!', !n.Hidden)))
        ]);
        List<Option> rows = [];
        if (page == 1 && composeStream == allStreams && single && chart.Alpha?.Streams.Length > 0)
            rows.Add(new(Ui.Tr("只编辑此流"), () => Isolate(note), LayerName(note.Stream)));
#if !ANDROID && !WEB
        if (InRoom) rows.Add(new(Ui.Tr("分享至聊天"), () => ShareNote(note), "Note"));
        rows.Add(new(Ui.Tr("写批注"), () => MarkNote(note), Shortcut(Cmd.Annotate)));
#endif
        if (choices.Length > 1)
            rows.Add(new(Ui.Tr("切换重叠物件"), () => Sub(Ui.Tr("选择物件或控制点"), choices.Select(t =>
                new Option((t == target ? "●  " : "") + PickLabel(t), () => { Choose(t); ObjectMenu(at, t, choices); }, t.Hint, () => PreviewNote(t.Note)))),
                choices.Length + "  ›"));
        if (slide)
        {
            rows.Add(new(Ui.Tr("编辑 Slide"), () => StartSlideEdit(note, branch), Shortcut(Cmd.EditSlide)));
            rows.Add(new(Ui.Tr("Slide 操作"), SlideOptions, "›"));
        }
        rows.AddRange([
            CommandOption(Cmd.Cut), CommandOption(Cmd.Copy), CommandOption(Cmd.Paste, enabled: copied.Count > 0),
            CommandOption(Cmd.Duplicate), TransformOption(Ui.Tr("左右翻转"), 0, true, Cmd.Mirror),
            TransformOption(Ui.Tr("上下翻转"), 4, true, Cmd.Flip), new(Ui.Tr("旋转"), MoreRotation, "›"),
            new(Ui.Tr("转换类型"), Types, "›"), new(Ui.Tr("修饰符"), Modifiers, "›"), CommandOption(Cmd.MoveHere),
            new(Ui.Tr("物件属性"), () =>
            {
                compact = false;
                tool = 0;
                if (single)
                    Input(Ui.Tr("物件属性   /   Simai"), note.Raw, value => Transform(_ => value));
            }),
            CommandOption(Cmd.Delete, danger: true)
        ]);
        ShowPopup(single ? target.Label + "    ·    " + Stamp(note.Time) : Ui.F($"已选择 {selected.Count} 个物件"), rows, at);
    }

    void ConnectionMenu(Segment bridge)
    {
        List<Option> items = [];
        foreach (var shape in routes.Skip(1))
        {
            int[] vias = shape == "V" ? [Codec.RotateLane(bridge.From, 2), Codec.RotateLane(bridge.From, -2)] : [0];
            foreach (int via in vias)
            {
                var s = bridge with { Shape = shape, Via = via };
                try { Codec.ParseNote(s.From + SlideDraft.Token(s) + "[4:1]", 0, 0, 500); }
                catch (FormatException) { continue; }
                items.Add(new(s.From + SlideDraft.Token(s), () => TryChangePath(retryConnection!, s)));
            }
        }
        ShowPopup(Ui.Tr("选择连接方式"), items, mouse);
    }

    void PartMenu(Vector2 at)
    {
        if (session is not { } edit)
            return;
        void Shape()
        {
            var node = new SlideNode(edit.Branch, edit.Part, NodeKind.Curve);
            var shapes = new List<Option>();
            foreach (string shape in routes.Skip(1))
            {
                string titleText = (shape == edit.Section.Shape ? "✓  " : "") + shape;
                try
                {
                    string raw = Codec.EditNode(edit.Current, node, 0, shape);
                    var changed = Codec.ParseNote(raw, 0, edit.Current.Time, edit.Beat);
                    shapes.Add(new(titleText, () => edit.EditNode(node, 0, shape),
                        SlideDraft.Token(changed.Slides[edit.Branch].Parts[edit.Part]), () => PreviewNote(changed)));
                }
                catch (FormatException) { shapes.Add(new(titleText, null, Ui.Tr("不可连接"))); }
            }
            shapes.Add(new(Ui.Tr("‹   返回"), () => PartMenu(at)));
            ShowPopup(Ui.Tr("更换滑型"), shapes, at);
        }
        ShowPopup(Ui.F($"分支 {edit.Branch + 1}    /    第 {edit.Part + 1} 段"), [
            new(Ui.Tr("在前面插入"), () => BeginInsert(edit.Part)), new(Ui.Tr("在后面插入"), () => BeginInsert(edit.Part + 1)),
            CommandOption(Cmd.Append), CommandOption(Cmd.Split, enabled: edit.Section.Shape != "w"),
            new(Ui.Tr("更换滑型"), Shape, "›"),
            new(Ui.Tr("设置本段时长"), () => EditBeats(edit, Ui.Tr("本段时长，转为逐段计时"), edit.PartDuration(edit.Part), v => edit.SetDuration(v))),
            CommandOption(Cmd.Copy, Ui.Tr("复制当前段")), CommandOption(Cmd.Paste, Ui.Tr("粘贴到后面"), copiedPart != null),
            CommandOption(Cmd.Duplicate, Ui.Tr("重复当前段")), CommandOption(Cmd.Delete, Ui.Tr("删除当前段"), danger: true),
            new(Ui.Tr("删除后续全部段"), edit.Part + 1 < edit.Path.Parts.Count ? () => TryChangePath(b => edit.Delete(true, b)) : null, Danger: true),
            new(Ui.Tr("删除当前分支"), edit.Current.Slides.Count > 1 ? () => TryChangePath(_ => edit.DeleteBranch()) : null, Danger: true)
        ], at);
    }
}
