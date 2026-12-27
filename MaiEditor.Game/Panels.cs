// 谱面、校准及属性面板。
namespace MaiEditor;

public partial class Studio
{
    const int timingRows = 12;
    int pointScroll;
    bool browsingPoints;

    void FollowPoint()
    {
        timingIndex = -1;
        browsingPoints = false;
        pointScroll = Math.Clamp(chart.Tempos.IndexOf(Point) - 5, 0, Math.Max(0, chart.Tempos.Count - timingRows));
    }

    void ScrollTiming(int by)
    {
        if (eventsTab)
            eventScroll = Math.Clamp(eventScroll + by, 0, Math.Max(0, filteredEvents.Length - timingRows));
        else
        {
            int next = Math.Clamp(pointScroll + by, 0, Math.Max(0, chart.Tempos.Count - timingRows));
            if (next == pointScroll) return;
            pointScroll = next;
            browsingPoints = true;
        }
    }
    void Panels()
    {
        switch (page)
        {
            case 0:
                Setup();
                break;
            case 1:
                if (!compact && alphaDesk == null && extensionShelf == null)
                    Compose();
                break;
            case 2:
                if (alphaDesk == null) TimingPanel();
                break;
            case 4:
                Verify();
                break;
        }
        shiftX = shiftY = 0;
        if (drag == "hold")
            Box(mouse.X, 40, 2, NoteTracks.Height, gold);
    }
    void DrawNoteBox()
    {
        if (Vector2.Distance(mouse, down) < 4) return;
        var rect = NoteBox(drag == "track-box");
        // 缩小窗口时也保留至少一个屏幕像素的边线。
        float edge = Math.Max(1, 1 / stage.Scale.X);
        float x = rect.X, y = rect.Y, w = Math.Max(edge, rect.Width), h = Math.Max(edge, rect.Height);
        Box(x, y, w, h, cyan, .18f);
        Box(x, y, w, edge, cyan, .9f);
        Box(x, y + h - edge, w, edge, cyan, .9f);
        Box(x, y, edge, h, cyan, .9f);
        Box(x + w - edge, y, edge, h, cyan, .9f);
    }
    void Compose()
    {
        if (session != null)
        {
            SlideWorkspace(session);
            return;
        }
        Panel(0, 240, T("物件工具", "Objects", "オブジェクト"));
        Btn(Ui.Tr("扩展物件"), 116, 127, 108, OpenExtensions, false, 36, cyan, 16);
        Label(title, 16, 195, 22, bright, true, false, 208);
        StreamControls();
        Box(16, 247, 208, 1, line);
        string[] tools = [T("选择", "Select", "選択"), "Tap", "Hold", "Slide", "Touch", "Touch Hold"];
        for (int i = 0; i < tools.Length; i++)
        {
            toolsUI[i].Text = tools[i];
            toolsUI[i].Selected.Value = tool == i;
            Label(Shortcut(Cmd.Select + i), 196, 284 + 48 * i, 13, muted, true, true, 53);
        }
        Box(16, 563, 208, 1, line);
        Label(T("修饰符", "Modifiers", "属性"), 16, 590, 15, muted, true);
        Btn(Ui.Tr("黄星 / 双星"), 111, 574, 113, StarDialog, false, 30, gold, 14);
        Cmd[] markers = [Cmd.Break, Cmd.Ex, Cmd.Star, Cmd.Firework];
        string[] names = ["Break", "EX", "Star", "Firework"];
        var shownFlags = focus?.Flags ?? HeadFlagsFor(tool);
        for (int i = 0; i < 4; i++)
        {
            Cmd cmd = markers[i];
            Btn(Caption(names[i], cmd), 16 + 108 * (i % 2), 611 + 46 * (i / 2), 100,
                () => RunCommand(cmd), shownFlags.Contains(flagCommands[cmd]), 38, i == 0 ? gold : cyan);
        }
        Box(16, 718, 208, 1, line);
        Label(Ui.Tr("流速"), 16, 750, 14, muted);
        Btn(Number(Math.Round(cfg.Speed, 2)), 95, 733, 129, () => NumberDialog(Ui.Tr("Tap / Hold / Slide 流速"), cfg.Speed, x => { cfg.Speed = (float)Math.Clamp(x, 1, 20); Store(); }));
        Btn(Caption(T("收起面板", "Collapse", "折りたたむ"), Cmd.Panels), 16, 784, 208, () => SwitchDrawers(page, SwitchKind.Collapse), false, 36);

        Panel(W - 360, 360, T("物件属性", "Properties", "プロパティ"));
#if !ANDROID && !WEB
        if (InRoom && CanDockChat)
        {
            if (ChatDocked) return;
            Btn(lastUnread > 0 ? Ui.F($"聊天  ({lastUnread})") : Ui.Tr("聊天"), 224, NoteTracks.Bottom + 5 - shiftY, 118,
                () => DockChat(true), lastUnread > 0, 34, roomPink);
        }
#endif
        float top = 181 + shiftY;
        bool hovered = Over(W - 342, top, 324, 34);
        Box(18, 181, 324, 34, hovered ? EditorTheme.Button : panel, 1, 6);
        Dot(W - 327, top + 17, 5, colours[doc.Level]);
        Label(levels[doc.Level] + "   " + level, 48, 198, 15, bright, true, max: 155);
        Label(Ui.Tr("下一难度  ›"), 281, 198, 14, muted, true, true);
        Hit(18, 181, 324, 34, () => { if (CanNavigate()) NextLevel(); });
        var n = focus;
        if (n != null)
        {
            Label(Ui.Tr(n.Kind) + "   × " + selected.Count, 18, 251, 20, cyan, true, false, 212);
            if (composeStream == allStreams && selected.Count == 1)
                Btn(StreamCaption(n.Stream), 236, 235, 106, () => Isolate(n), false, 31, cyan, 15);
        }
        else if (tool == 3)
            Label("Slide", 18, 251, 20, cyan, true);
        if (n != null)
        {
            Btn(n.Raw.Length > 31 ? n.Raw[..30] + "…" : n.Raw, 18, 278, 324, () => Input("Simai", n.Raw, s => Transform(_ => s)), false, 38);
            if (n.Slides.Count > 0)
            {
                SlideProperties(n);
            }
            else if (n.IsHold)
            {
                Label(Ui.Tr("持续时间"), 18, 353, 15, muted);
                Btn($"{n.Hold:0.##} ms", 148, 334, 194, () => DurationDialog(n, false));
            }
            Btn("↶   45°", 18, 411, 102, () => Transform(x => Edits.Transform(x.Raw, -1, false)));
            Btn("↷   45°", 129, 411, 102, () => Transform(x => Edits.Transform(x.Raw, 1, false)));
            Btn(T("镜像", "Mirror", "反転"), 240, 411, 102, () => Transform(x => Edits.Transform(x.Raw, 0, true)));
            bool split = selected.Count == 1 && (n.Slides.Count > 0 || Codec.Extended(n.Raw));
            if (split)
                Btn(Codec.Extended(n.Raw) ? Ui.Tr("编辑节点") : Caption(Ui.Tr("编辑 Slide"), Cmd.EditSlide), 18, 454, 158,
                    () => { if (Codec.Extended(n.Raw)) ShowAlpha(note: n); else RunCommand(Cmd.EditSlide); }, true);
            Btn(Caption(T("删除", "Delete", "削除"), Cmd.Delete), split ? 184 : 18, 454, split ? 158 : 324, () => Transform(_ => ""));
        }
        else if (tool == 3)
        {
            SlideTools();
            Btn(Ui.Tr("时长   [") + slideLength + "]", 18, 423, 155, () => DurationDialog(null, true));
            if (slideMode == SlideMode.Sensors && touchRoute?.Preview != null)
                Btn(Ui.Tr("采用预览   Enter"), 184, 423, 158, FinishSlide, true);
            else if (pending.Complete)
                Btn(Ui.Tr("完成   ") + pending.Segments.Count + Ui.Tr(" 段"), 184, 423, 158, FinishSlide, true);
            else
                Label(!pending.Active ? Ui.Tr("选择起点") : routes[route] == "V" && pending.Via == 0 ? Ui.Tr("选择折返点") : Ui.Tr("选择终点"), 190, 440, 15, cyan);
#if WEB
            if (usingTouch && pending.Active)
#else
            if (OperatingSystem.IsAndroid() && pending.Active)
#endif
            {
                Btn(Ui.Tr("撤点"), 18, 465, 89, UndoDraftPoint);
                Btn(Ui.Tr("取消"), 114, 465, 89, () => { pending.Clear(); ResetDrawing(); });
                Btn(Ui.Tr("星星后置"), 210, 465, 132, StarPreviewDialog);
            }
            else
            {
                Btn(Ui.Tr("星星后置"), 18, 465, 98, StarPreviewDialog);
                Btn(Caption(Ui.Tr("轨 Break"), Cmd.PathBreak), 124, 465, 105, () => RunCommand(Cmd.PathBreak),
                    ModifiersForPlacement.Path.Contains('b'), accent: gold);
                Btn(Caption(Ui.Tr("轨 Mine"), Cmd.PathMine), 237, 465, 105, () => RunCommand(Cmd.PathMine),
                    ModifiersForPlacement.Path.Contains('m'), accent: cyan);
            }
        }
        else
            ComposeSummary();
        Box(18, 509, 324, 1, line);
        Label("Simai", 18, 544, 18, bright, true);
        Btn(Caption(T("独立文本", "Text editor", "テキスト"), Cmd.Text), 174, 527, 168, ShowEditor, false, 32, cyan, 14);
        int cell = EditMap.CellAt(Time);
        int pos = focus?.Position ?? (cell >= 0 ? EditMap.Cells[cell].Position :
            EditStream > 0 ? chart.Alpha!.Streams[EditStream - 1].Position : 0);
        int row = Array.BinarySearch(offsets, pos);
        if (row < 0) row = Math.Max(0, ~row - 1);
        int start = Math.Max(0, row - 2);
        for (int i = start; i < Math.Min(lines.Length, start + 6); i++)
        {
            int k = i;
            float y = 591 + 30 * (i - start);
            if (k == row)
                Box(14, y - 14, 332, 28, EditorTheme.Button, 1, 5);
            Label((i + 1).ToString("00"), 19, y, 13, muted);
            string text = lines[k].TrimEnd();
            if (text.Length > 33)
                text = text[..32] + "…";
            Label(text, 57, y, 14, k == row ? cyan : bright, false, false, 282);
            Hit(14, y - 14, 332, 28, () => { var hit = EditMap.Notes.Where(x => x.Position >= offsets[k] && (k + 1 == offsets.Length || x.Position < offsets[k + 1])).MinBy(x => x.Position); if (hit != null) Select(hit); });
        }
        Box(18, 776, 324, 1, line);
        Label(EditMap.Notes.Count + Ui.Tr(" 个物件"), 18, 804, 15, muted, true, max: 140);
        Label(chart.Errors.Count == 0 ? Ui.Tr("语法正常") : chart.Errors.Count + Ui.Tr(" 处语法错误"), 270, 804, 15,
            chart.Errors.Count == 0 ? cyan : EditorTheme.Danger, true, true, 144);
    }
    void SlideProperties(Note note)
    {
        var s = note.Slides[0];
        var label = note.Slides.Count > 1 ? Ui.F($"{note.Slides.Count} 条分支  ·  点击编辑各段时长") : Ui.F($"等待 {s.Delay:0.##} ms      滑动 {s.Duration:0.##} ms");
        Label(label, 18, 337, 15, muted, false, false, 324);
        Btn(Ui.Tr("节拍与时长"), 18, 355, 158, () => DurationDialog(note, true));
        Btn(Ui.Tr("星星后置"), 184, 355, 158, StarPreviewDialog);
    }
    void ReplaceOne(Note n, string raw)
    {
#if !ANDROID && !WEB
        if (InRoom)
        {
            if (raw != n.Raw) RoomNotes(RoomChange(n, raw, n.Time, n.Stream));
            return;
        }
#endif
        Commit(Edits.ReplaceGroup(body, [(n, raw)], chart));
        if (FindPlacement(chart, n.Stream, n.Time, raw, n.Position) is { } changed)
            selected.Add(changed);
        else if (chart.Notes.FirstOrDefault(x => x.Position == Edits.Source(n).Position) is { } source)
            selected.Add(source);
    }
    void EditLength() => DurationDialog(null, false);
    void Setup()
    {
        projectSlots.Clear();
        float left = SetupLeft;
        Panel(0, left, T("项目信息", "Song details", "楽曲情報"));
        float width = left - 64;
        Label(Ui.Tr("歌曲信息"), 32, 202, 23, bright, true);
        Label(Ui.Tr("Tab 切换    ·    Enter 确认    ·    Esc 取消"), 176, 203, 14, muted);
        Box(32, 235, width, 1, line);
        void Field(string label, string key, float y, string hint)
        {
            Label(label, 32, y + 11, 16, bright, true);
            Label("&" + key, 32, y + 32, 13, muted);
            ProjectField(key, hint, 177, y, width - 145);
        }
        Field(Ui.Tr("曲名"), "title", 255, Ui.Tr("输入歌曲名称"));
        Field(Ui.Tr("曲师"), "artist", 316, Ui.Tr("输入作曲者"));
        Field(Ui.Tr("通用谱师"), "des", 377, Ui.Tr("未单独指定谱师时使用"));
        Field(Ui.Tr("首拍偏移（秒）"), "first", 438, "0");
        Field(Ui.Tr("本难度偏移（秒）"), "first_" + doc.Level, 499, Ui.Tr("沿用首拍偏移"));
        Label(Ui.Tr("音乐与背景"), 32, 569, 20, bright, true);
        string hint = (imagePath != null && !PreviewPicture, moviePath != null && !PreviewMovie) switch
        {
            (true, true) => Ui.Tr("两项预览均已关闭，文件仍保留"),
            (true, false) => Ui.Tr("BG 预览已关闭，开启后可作底图"),
            (false, true) => Ui.Tr("PV 预览已关闭，视频文件仍保留"),
            _ => imagePath != null && moviePath != null ? Ui.Tr("PV 优先显示，未就绪时使用 BG") : Ui.Tr("BG 和 PV 可以同时添加")
        };
        Label(hint, 176, 570, 14, muted);
        Box(32, 591, width, 1, line);
        Btn(Ui.Tr("音乐  /  ") + AudioCaption, 32, 604, width, () => OpenDialog(1), false, 42);
        void MediaRow(bool movie, string? path, float y)
        {
            string tag = movie ? "PV" : "BG";
            string prompt = movie ? Ui.Tr("选择背景视频") : Ui.Tr("选择背景图片");
            Label(tag, 32, y + 21, 16, cyan, true);
            bool loaded = !string.IsNullOrEmpty(path);
            Btn(loaded ? Path.GetFileName(path!) : prompt, 79, y, width - 47 - (loaded ? 174 : 0),
                () => OpenDialog(movie ? MovieFile : PictureFile), false, 42);
            if (!loaded) return;
            bool show = PreviewEnabled(movie);
            Btn(show ? Ui.Tr("预览开") : Ui.Tr("预览关"), left - 198, y, 86, () => SetPreview(movie, !show), show, 42, cyan, 15);
            Btn(Ui.Tr("移除"), left - 104, y, 72, () => RemoveBackdrop(movie), false, 42, cyan, 15);
        }
        MediaRow(false, imagePath, 655);
        MediaRow(true, moviePath, 706);
        Box(32, 756, width, 1, line);
        Label(Ui.Tr("谱面校正"), 32, 790, 17, bright, true);
        Btn(Ui.Tr("谱面整体偏移  ·  毫秒"), 150, 769, width - 118, () => OffsetDialog(false), false, 42);

        float right = W - left - 12;
        Panel(left + 12, right, T("难度管理", "Difficulties", "難易度"));
        Label(levels[doc.Level] + "   " + level, 30, 202, 23, colours[doc.Level], true, false, right - 340);
        Label(Ui.Tr("在任意页面点击顶栏难度即可切换"), right - 299, 203, 15, muted);
        Box(30, 235, right - 60, 1, line);
        Label(Ui.Tr("难度"), 46, 266, 15, muted, true);
        Label(Ui.Tr("定数"), 214, 266, 15, muted, true);
        Label(Ui.Tr("独立谱师"), 324, 266, 15, muted, true);
        Label(Ui.Tr("操作"), right - 234, 266, 15, muted, true);
        for (int id = 1; id <= 7; id++)
        {
            int k = id;
            float y = 298 + 63 * (id - 1);
            bool has = doc.Get("inote_" + id) != "", active = id == doc.Level;
            if (active) Box(24, y - 7, right - 48, 54, colours[id], .1f, 8);
            Box(30, y + 3, 4, 34, colours[id], 1, 2);
            Label(levels[id], 47, y + 20, 16, colours[id], true);
            Hit(30, y, 168, 40, () => Switch(k));
            ProjectField("lv_" + id, Ui.Tr("未设"), 206, y, 97);
            ProjectField("des_" + id, Ui.Tr("沿用通用谱师"), 314, y, right - 572);
            float start = right - 246;
            if (active) Label(Ui.Tr("当前难度"), start + 100, y + 20, 15, colours[id], true, true);
            else
            {
                Btn(has ? Ui.Tr("切换") : Ui.Tr("新建"), start, y, 64, () => Switch(k), false, 40, cyan, 14);
                Btn(Ui.Tr("复制"), start + 72, y, 64, () => CopyLevel(k), false, 40, cyan, 14);
                if (has) Btn(Ui.Tr("对拍同步"), start + 144, y, 77, () => SyncTempo(k), false, 40, cyan, 14);
            }
        }
        Box(30, 750, right - 60, 1, line);
        Label(Ui.Tr("复制和对拍同步以当前难度为来源。"), 30, 786, 15, muted);
        OutlineButton(Caption(Ui.Tr("恢复副本"), Cmd.Recover), right - 225, 765, 195, 42, Recover, EditorTheme.Caution);
    }

    void SyncTempo(int id)
    {
        var key = "inote_" + id;
        var other = doc.Get(key);
        var parser = new Codec();
        var dest = parser.Parse(other);
        if (dest.Errors.Count > 0 || chart.Errors.Count > 0)
            throw new FormatException(Ui.Tr("请先修复语法错误"));
        foreach (var p in dest.Tempos.OrderByDescending(p => p.Position))
            other = other.Remove(p.Position, p.Length);
        foreach (var p in chart.Tempos)
        {
            string directive = "(" + Number(p.Bpm) + ")";
            if (p == chart.Tempos[0])
                other = directive + other;
            else
                other = Edits.Insert(other, parser.Parse(other), p.Time - chart.Tempos[0].Time, directive, true);
        }
        if (parser.Parse(other).Errors.Count > 0)
            throw new FormatException(Ui.Tr("同步失败"));
        ApplySource(Document.Set(Document.Set(doc.Text, key, other), "first_" + id, doc.Get("first_" + doc.Level, doc.Get("first", "0"))));
        Msg(Ui.Tr("已同步时间控制点"));
    }
    void TimingPanel()
    {
        float width = W - 512;
        Panel(0, width, eventsTab ? Ui.Tr("事件列表") : Ui.Tr("控制点列表"));
        Btn(Ui.Tr("控制点"), 138, 126, 128, () => eventsTab = false, !eventsTab, 36, cyan, 17);
        Btn(Ui.Tr("谱面事件"), 274, 126, 152, () => { eventsTab = true; eventPosition = -1; FilterEvents(); }, eventsTab, 36, cyan, 17);
        if (eventsTab) EventTable(width);
        else TimingPoints(width);
        ListScrollbar(width - railWidth, 221, 42 * timingRows - 3,
            eventsTab ? filteredEvents.Length : chart.Tempos.Count, timingRows, eventsTab ? eventScroll : pointScroll,
            first => ScrollTiming(first - (eventsTab ? eventScroll : pointScroll)));
        TimingFields();
    }

    void TimingPoints(float width)
    {
        var p = Point;
        int count = chart.Tempos.Count;
        if (!browsingPoints && timingIndex < 0 && Playing)
            pointScroll = chart.Tempos.IndexOf(p) - 5;
        pointScroll = Math.Clamp(pointScroll, 0, Math.Max(0, count - timingRows));
        Label(Ui.Tr("时间"), 28, 199, 14, muted, true);
        Label("BPM", width * .34f, 199, 14, muted, true);
        Label(Ui.Tr("单拍时长"), width * .56f, 199, 14, muted, true);
        Label(Ui.Tr("拍号"), width * .86f, 199, 14, muted, true);
        for (int i = pointScroll; i < Math.Min(count, pointScroll + timingRows); i++)
        {
            int k = i;
            var q = chart.Tempos[k];
            float y = 221 + 42 * (i - pointScroll);
            Box(16, y, width - 32, 39, q == p ? EditorTheme.Selected : EditorTheme.Elevated, q == p ? 1 : .74f);
            Box(16, y, 3, 39, q == p ? cyan : muted);
            Label(PointStamp(q.Time), 30, y + 19, 16);
            Label(Number(q.Bpm), width * .34f, y + 19, 16, gold, true);
            Label(Number(Math.Round(q.Beat, 2)) + " ms", width * .56f, y + 19, 16);
            var signature = BeatGrid.MeterAt(chart, q, q.Time, meter);
            Label($"{signature.Numerator} / {signature.Denominator}", width * .86f, y + 19, 15, muted);
            Hit(16, y, width - 32, 39, () => { timingIndex = k; Seek(q.Time); });
        }
        Label($"{pointScroll + 1} – {Math.Min(count, pointScroll + timingRows)}    /    {count}", 24, 750, 14, muted);
        Btn(Ui.Tr("+  添加控制点"), 18, 779, 164, () => { Commit(Edits.Insert(body, chart, Time, "(" + Number(p.Bpm) + ")", true)); timingIndex = -1; });
        Btn(Ui.Tr("整体 Offset"), 192, 779, 155, () => OffsetDialog(false));
        void DeletePoint()
        {
            if (chart.Tempos.Count < 2 || chart.Tempos.IndexOf(p) <= 0 || p.Length <= 0) return;
            Commit(body.Remove(p.Position, p.Length));
            timingIndex = -1;
        }
        Box(371, 783, 1, 26, line);
        OutlineButton(Ui.Tr("删除"), 396, 779, 108, 34, count > 1 && p != chart.Tempos[0] && p.Length > 0 ? DeletePoint : null, EditorTheme.Delete);
        bool follow = !browsingPoints && timingIndex < 0;
        OutlineButton(follow ? Ui.Tr("●   跟随播放") : Ui.Tr("跟随播放"), width - 163, 779, 145, 34, FollowPoint,
            follow ? EditorTheme.Current : EditorTheme.Subtle);

    }

    void TimingFields()
    {
        var p = Point;
        Panel(W - 500, 500, Ui.Tr("对拍与节拍器"));
        Box(13, 178, 474, 438, EditorTheme.Base, 1, 5);
        void Field(string name, double val, float y, double inc, Action<double> set)
        {
            Label(name, 23, y + 18, 15, muted, true);
            Btn("−", 192, y, 48, () => set(val - inc));
            Btn(Number(Math.Round(val, 5)), 248, y, 173, () => NumberDialog(name, val, set));
            Btn("+", 429, y, 48, () => set(val + inc));
        }
        Field(Ui.Tr("控制点 Offset  ms"), p.Time, 378, 1, v => SetTempo(p.Bpm, v - p.Time));
        Field("BPM", p.Bpm, 422, .1, v => SetTempo(v, 0));
        Btn(Ui.Tr("分析 BPM"), 23, 518, 142, AnalyzeBpm, false, 38);
        if (BeatGrid.MeterEvent(chart, timingIndex < 0 ? Time : p.Time) is { } signature)
        {
            Label(Ui.Tr("拍号"), 23, 670, 15, muted, true);
            Btn($"{signature.Directive.numerator} / {signature.Directive.denominator}", 192, 652, 285, () => ShowAlpha(signature), true);
        }
        else Field(Ui.Tr("拍号"), meter, 652, 1, v => meter = Math.Clamp((int)v, 1, 16));
        Box(23, 709, 454, 1, line);
        Label(Ui.Tr("节拍器  ·  自动"), 23, 762, 16, cyan, true);
        CheckSetting(Ui.Tr("调整已有物件"), 260, 745, 217, () => cfg.Adjust = !cfg.Adjust, cfg.Adjust);
        Label(cfg.Adjust ? Ui.Tr("修改 BPM 时，已有物件随节拍调整") : Ui.Tr("修改 BPM 时，保留已有物件的绝对时间"),
            23, 805, 14, cfg.Adjust ? gold : muted);
    }
}
