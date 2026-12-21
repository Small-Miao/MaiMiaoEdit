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
        if (drag is "range" or "box")
            Box(Math.Min(down.X, mouse.X), drag == "range" ? 40 : Math.Min(down.Y, mouse.Y), Math.Abs(mouse.X - down.X), drag == "range" ? NoteTracks.Height : Math.Abs(mouse.Y - down.Y), cyan, .2f);
        if (drag == "hold")
            Box(mouse.X, 40, 2, NoteTracks.Height, gold);
    }
    void Compose()
    {
        if (session != null)
        {
            SlideWorkspace(session);
            return;
        }
        Panel(0, 240, T("物件工具", "Objects", "オブジェクト"));
        Btn("扩展物件", 116, 127, 108, OpenExtensions, false, 36, cyan, 16);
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
        Btn("黄星 / 双星", 111, 574, 113, StarDialog, false, 30, gold, 14);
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
        Label("流速", 16, 750, 14, muted);
        Btn(Number(Math.Round(cfg.Speed, 2)), 95, 733, 129, () => NumberDialog("Tap / Hold / Slide 流速", cfg.Speed, x => { cfg.Speed = (float)Math.Clamp(x, 1, 20); Store(); }));
        Btn(Caption(T("收起面板", "Collapse", "折りたたむ"), Cmd.Panels), 16, 784, 208, () => compact = true, false, 36);

        Panel(W - 360, 360, T("物件属性", "Properties", "プロパティ"));
        Btn(levels[doc.Level] + "   " + level, 18, 180, 324, NextLevel, true, 38, colours[doc.Level]);
        var n = focus;
        if (n != null)
        {
            Label(n.Kind + "   × " + selected.Count, 18, 251, 20, cyan, true, false, 212);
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
                Label("持续时间", 18, 353, 15, muted);
                Btn($"{n.Hold:0.##} ms", 148, 334, 194, () => DurationDialog(n, false));
            }
            Btn("↶   45°", 18, 411, 102, () => Transform(x => Edits.Transform(x.Raw, -1, false)));
            Btn("↷   45°", 129, 411, 102, () => Transform(x => Edits.Transform(x.Raw, 1, false)));
            Btn(T("镜像", "Mirror", "反転"), 240, 411, 102, () => Transform(x => Edits.Transform(x.Raw, 0, true)));
            bool split = selected.Count == 1 && (n.Slides.Count > 0 || Codec.Extended(n.Raw));
            if (split)
                Btn(Codec.Extended(n.Raw) ? "编辑节点" : Caption("编辑 Slide", Cmd.EditSlide), 18, 454, 158,
                    () => { if (Codec.Extended(n.Raw)) ShowAlpha(note: n); else RunCommand(Cmd.EditSlide); }, true);
            Btn(Caption(T("删除", "Delete", "削除"), Cmd.Delete), split ? 184 : 18, 454, split ? 158 : 324, () => Transform(_ => ""));
        }
        else if (tool == 3)
        {
            SlideTools();
            Btn("时长   [" + slideLength + "]", 18, 423, 155, () => DurationDialog(null, true));
            if (slideMode == SlideMode.Sensors && touchRoute?.Preview != null)
                Btn("采用预览   Enter", 184, 423, 158, FinishSlide, true);
            else if (pending.Complete)
                Btn("完成   " + pending.Segments.Count + " 段", 184, 423, 158, FinishSlide, true);
            else
                Label(!pending.Active ? "选择起点" : routes[route] == "V" && pending.Via == 0 ? "选择折返点" : "选择终点", 190, 440, 15, cyan);
#if WEB
            if (usingTouch && pending.Active)
#else
            if (OperatingSystem.IsAndroid() && pending.Active)
#endif
            {
                Btn("撤点", 18, 465, 89, UndoDraftPoint);
                Btn("取消", 114, 465, 89, () => { pending.Clear(); ResetDrawing(); });
                Btn("星星后置", 210, 465, 132, StarPreviewDialog);
            }
            else
            {
                Btn("星星后置", 18, 465, 98, StarPreviewDialog);
                Btn(Caption("轨 Break", Cmd.PathBreak), 124, 465, 105, () => RunCommand(Cmd.PathBreak),
                    ModifiersForPlacement.Path.Contains('b'), accent: gold);
                Btn(Caption("轨 Mine", Cmd.PathMine), 237, 465, 105, () => RunCommand(Cmd.PathMine),
                    ModifiersForPlacement.Path.Contains('m'), accent: cyan);
            }
        }
        else if (tool is 2 or 5)
            Btn("持续时间   [" + length + "]", 18, 262, 324, EditLength);
        else
            Label(T("未选择元素", "Nothing selected", "未選択"), 180, 338, 18, muted, false, true);
        Box(18, 509, 324, 1, line);
        Label("Simai", 18, 544, 18, bright, true);
        Btn(Caption(T("编辑", "Edit", "編集"), Cmd.Text), 210, 527, 132, ShowEditor, false, 32, cyan, 14);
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
                Box(14, y - 14, 332, 28, "344941", 1, 5);
            Label((i + 1).ToString("00"), 19, y, 13, muted);
            string text = lines[k].TrimEnd();
            if (text.Length > 33)
                text = text[..32] + "…";
            Label(text, 57, y, 14, k == row ? cyan : bright, false, false, 282);
            Hit(14, y - 14, 332, 28, () => { var hit = EditMap.Notes.Where(x => x.Position >= offsets[k] && (k + 1 == offsets.Length || x.Position < offsets[k + 1])).MinBy(x => x.Position); if (hit != null) Select(hit); });
        }
        Box(18, 776, 324, 1, line);
        Label(EditMap.Notes.Count + "  NOTES", 18, 804, 14, muted, true);
        Label(chart.Errors.Count == 0 ? "●  OK" : "●  " + chart.Errors.Count + " ERRORS", 236, 804, 14, chart.Errors.Count == 0 ? cyan : "FF847F", true);
    }
    void SlideProperties(Note note)
    {
        var s = note.Slides[0];
        var label = note.Slides.Count > 1 ? $"{note.Slides.Count} 条分支  ·  点击编辑各段时长" : $"等待 {s.Delay:0.##} ms      滑动 {s.Duration:0.##} ms";
        Label(label, 18, 337, 15, muted, false, false, 324);
        Btn("节拍与时长", 18, 355, 158, () => DurationDialog(note, true));
        Btn("星星后置", 184, 355, 158, StarPreviewDialog);
    }
    void ReplaceOne(Note n, string raw)
    {
#if !ANDROID && !WEB
        if (InRoom)
        {
            if (raw != n.Raw) RoomNotes([new(NoteIndex(n), raw, n.Time)]);
            return;
        }
#endif
        Commit(Edits.Replace(body, n, raw));
        if (chart.Notes.FirstOrDefault(x => x.Position == n.Position) is { } changed)
            selected.Add(changed);
    }
    void EditLength() => DurationDialog(null, false);
    void Setup()
    {
        float left = (W - 12) * .465f;
        Panel(0, left, T("歌曲信息", "Song details", "楽曲情報"));
        shiftX = (left - 675) / 2;
        int i = 0;
        Label(title, 45, 206, 22, bright, true, false, 603);
        Label(doc.Get("artist", "—"), 45, 241, 16, muted, false, false, 603);
        Box(45, 268, 607, 1, line);
        foreach (string key in new[] { "title", "artist", "des", "first", "lv_" + doc.Level, "des_" + doc.Level, "first_" + doc.Level })
        {
            float y = 303 + i++ * 51;
            Label("&" + key, 47, y + 18, 17, muted);
            var value = doc.Get(key);
            Btn(value == "" ? "—" : value, 212, y, 440, () => Input(key, value, s => ApplySource(Document.Set(doc.Text, key, s))));
        }
        Btn("谱面整体 Offset   ·   毫秒", 45, 758, 606, () => OffsetDialog(false));
        Btn("音频  /  " + AudioCaption, 45, 668, 606, () => OpenDialog(1));
        var alternate = video != null ? imagePath : moviePath;
        string background = bgPath == "" ? "选择背景图片或视频" : "背景  /  " + Path.GetFileName(bgPath);
        Btn(background, 45, 713, bgPath == "" ? 606 : alternate == null ? 505 : 354, () => OpenDialog(2));
        if (alternate != null && bgPath != "")
            Btn(video != null ? "切换为图片" : "切换为视频", 408, 713, 142, () => { Background(alternate); ShowBackground(true); });
        if (bgPath != "") Btn("清除", 559, 713, 92, () => Background(null));
        Panel(left + 12, W - left - 12, T("谱面难度", "Difficulties", "難易度"));
        shiftX = left + 12 + (W - left - 733) / 2 - 695;
        Label(levels[doc.Level] + "    " + level, 717, 206, 23, colours[doc.Level], true);
        Label("切换难度、复制谱面或同步时间控制点", 717, 241, 15, muted);
        Box(717, 268, 674, 1, line);
        for (int k = 1; k <= 7; k++)
        {
            int id = k;
            float y = 303 + 51 * (k - 1);
            bool has = doc.Get("inote_" + id) != "";
            Btn(levels[k] + "    " + doc.Get("lv_" + id), 717, y, 230, () => Switch(id), k == doc.Level, 38, colours[k]);
            Btn(has ? "切换" : "新建", 963, y, 112, () => Switch(id));
            if (id != doc.Level)
            {
                Btn("复制当前谱面", 1087, y, 145, () => CopyLevel(id));
                if (has)
                    Btn("同步 Timing", 1246, y, 145, () => SyncTempo(id));
            }
        }
        Btn(Caption("新建", Cmd.New), 717, 710, 201, NewDoc);
#if WEB
        Btn(toy ? "导出 .maiz 谱面包" : "另存为", 930, 710, 218, () => SaveDialog(true));
#else
        Btn(OperatingSystem.IsAndroid() ? "导出 maidata.txt" : "另存为", 930, 710, 218, () => SaveDialog(true));
#endif
        Btn(Caption("恢复副本", Cmd.Recover), 1160, 710, 230, Recover);
    }
    void SyncTempo(int id)
    {
        var key = "inote_" + id;
        var other = doc.Get(key);
        var parser = new Codec();
        var dest = parser.Parse(other);
        if (dest.Errors.Count > 0 || chart.Errors.Count > 0)
            throw new FormatException("请先修复语法错误");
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
            throw new FormatException("同步失败");
        ApplySource(Document.Set(Document.Set(doc.Text, key, other), "first_" + id, doc.Get("first_" + doc.Level, doc.Get("first", "0"))));
        Msg("已同步时间控制点");
    }
    void TimingPanel()
    {
        float width = W - 512;
        Panel(0, width, "Timing");
        Btn("控制点", 138, 126, 128, () => eventsTab = false, !eventsTab, 36, cyan, 17);
        Btn("谱面事件", 274, 126, 152, () => { eventsTab = true; eventPosition = -1; FilterEvents(); }, eventsTab, 36, cyan, 17);
        if (eventsTab) EventTable(width);
        else TimingPoints(width);
        TimingFields();
    }

    void TimingPoints(float width)
    {
        var p = Point;
        int count = chart.Tempos.Count;
        if (!browsingPoints && timingIndex < 0 && Playing)
            pointScroll = chart.Tempos.IndexOf(p) - 5;
        pointScroll = Math.Clamp(pointScroll, 0, Math.Max(0, count - timingRows));
        Label("TIME", 28, 199, 14, muted, true);
        Label("BPM", width * .34f, 199, 14, muted, true);
        Label("BEAT LENGTH", width * .56f, 199, 14, muted, true);
        Label("拍号", width * .86f, 199, 14, muted, true);
        for (int i = pointScroll; i < Math.Min(count, pointScroll + timingRows); i++)
        {
            int k = i;
            var q = chart.Tempos[k];
            float y = 221 + 42 * (i - pointScroll);
            Box(16, y, width - 32, 39, q == p ? "38584D" : "2B3632", q == p ? 1 : .74f);
            Box(16, y, 3, 39, q == p ? cyan : muted);
            Label(Stamp(q.Time), 30, y + 19, 16);
            Label(Number(q.Bpm), width * .34f, y + 19, 16, gold, true);
            Label(Number(Math.Round(q.Beat, 4)) + " ms", width * .56f, y + 19, 16);
            var signature = BeatGrid.MeterAt(chart, q, q.Time, meter);
            Label($"{signature.Numerator} / {signature.Denominator}", width * .86f, y + 19, 15, muted);
            Hit(16, y, width - 32, 39, () => { timingIndex = k; Seek(q.Time); });
        }
        Label($"{pointScroll + 1} – {Math.Min(count, pointScroll + timingRows)}    /    {count}", 24, 750, 14, muted);
        Btn("+  添加控制点", 18, 779, 164, () => { Commit(Edits.Insert(body, chart, Time, "(" + Number(p.Bpm) + ")", true)); timingIndex = -1; });
        Btn("删除", 192, 779, 116, () => { if (count > 1) { Commit(body.Remove(p.Position, p.Length)); timingIndex = -1; } });
        Btn("整体 Offset", 318, 779, 155, () => OffsetDialog(false));
        Btn("跟随播放", width - 163, 779, 145, FollowPoint, !browsingPoints && timingIndex < 0);

    }

    void TimingFields()
    {
        var p = Point;
        Panel(W - 500, 500, "Timing");
        Box(13, 178, 474, 438, "2E3834", 1, 5);
        void Field(string name, double val, float y, double inc, Action<double> set)
        {
            Label(name, 23, y + 18, 15, muted, true);
            Btn("−", 192, y, 48, () => set(val - inc));
            Btn(Number(Math.Round(val, 5)), 248, y, 173, () => NumberDialog(name, val, set));
            Btn("+", 429, y, 48, () => set(val + inc));
        }
        Field("控制点 Offset  ms", p.Time, 378, 1, v => SetTempo(p.Bpm, v - p.Time));
        Field("BPM", p.Bpm, 422, .1, v => SetTempo(v, 0));
        Btn("分析 BPM", 23, 518, 142, AnalyzeBpm, false, 38);
        if (BeatGrid.MeterEvent(chart, timingIndex < 0 ? Time : p.Time) is { } signature)
        {
            Label("拍号", 23, 670, 15, muted, true);
            Btn($"{signature.Directive.numerator} / {signature.Directive.denominator}", 192, 652, 285, () => ShowAlpha(signature), true);
        }
        else Field("拍号", meter, 652, 1, v => meter = Math.Clamp((int)v, 1, 16));
        Box(23, 709, 454, 1, line);
        Label("节拍器  ·  自动", 23, 762, 16, cyan, true);
        CheckSetting("调整已有物件", 260, 745, 217, () => cfg.Adjust = !cfg.Adjust, cfg.Adjust);
    }
    Chart? verified;
    readonly List<Issue> issues = [];
    readonly Dictionary<string, int> distribution = [];
    double verifiedEnd;

    void VerifyChart()
    {
        if (ReferenceEquals(verified, chart)) return;
        verified = chart;
        verifiedEnd = chart.End;
        issues.Clear();
        issues.AddRange(chart.Errors);
        distribution.Clear();
        foreach (var group in chart.Notes.GroupBy(n => (n.Zone, n.Lane)))
        {
            Note? last = null;
            foreach (var n in group)
            {
                if (last != null && (last.Time == n.Time || last.Time + last.Hold > n.Time))
                    issues.Add(new(n.Position, "同位置物件重叠  " + n.Raw));
                last = n;
            }
        }
        if (issues.Count > 0) return;
        foreach (var n in chart.Notes)
        {
            distribution[n.Kind] = distribution.GetValueOrDefault(n.Kind) + 1;
            if (n.Flags.Contains('b') || n.Slides.Any(s => s.Break))
                distribution["Break"] = distribution.GetValueOrDefault("Break") + 1;
            if (n.Flags.Contains('x'))
                distribution["EX"] = distribution.GetValueOrDefault("EX") + 1;
        }
    }

    void Verify()
    {
        Panel(0, W - 466, T("谱面校验", "Verify", "検証"));
        VerifyChart();
        Label(issues.Count == 0 ? "✓   未发现语法错误或同位置重叠" : $"{issues.Count} 个问题", 25, 216, 20, issues.Count == 0 ? cyan : "FF847F", true);
        Label(title + "    /    " + levels[doc.Level] + "   " + level, 25, 259, 17, muted, true, false, W - 530);
        Box(25, 294, W - 516, 1, line);
        if (issues.Count > 0)
        {
            int i = 0;
            foreach (var issue in issues.Take(11))
                Btn($"字符 {issue.Position + 1}      {issue.Message}", 25, 319 + 42 * i++, W - 516, () => ShowEditorAt(issue.Position));
        }
        else
        {
            Label("物件分布", 25, 337, 16, muted, true);
            int i = 0;
            foreach (string kind in new[] { "Tap", "Hold", "Slide", "Star", "Touch", "Touch Hold", "Break", "EX" })
            {
                int count = distribution.GetValueOrDefault(kind);
                int y = 391 + i++ * 52;
                Label(kind, 25, y, 16, bright, true);
                Box(160, y - 4, W - 756, 8, line);
                Box(160, y - 4, (W - 756) * count / Math.Max(1f, chart.Notes.Count), 8, colours[doc.Level]);
                Label(count.ToString(), W - 559, y, 16, bright, true);
            }
        }
        Panel(W - 454, 454, "Simai");
        int row = 0;
        void Summary(string key, string value)
        {
            int y = 211 + row++ * 54;
            Label(key, 22, y, 15, muted);
            Label(value, 224, y, 17, bright, true, false, 200);
            Box(22, y + 25, 410, 1, line);
        }
        Summary("物件", chart.Notes.Count.ToString());
        Summary("控制点", chart.Tempos.Count.ToString());
        Summary("音轨", AudioCaption);
        Summary("音轨时长", Stamp(Duration));
        Summary("谱面结束", Stamp(verifiedEnd));
        Summary("Simai 行数", lines.Length.ToString());
        Btn(Caption("编辑 Simai", Cmd.Text), 22, 726, 410, ShowEditor);
        Btn("返回编排", 22, 773, 410, () => page = 1, true, 39);
    }
}
