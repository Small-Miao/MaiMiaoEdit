// 谱面、校准及属性面板。
namespace MaiEditor;

public partial class Studio
{
    int pointScroll;
    void Panels()
    {
        switch (page)
        {
            case 0:
                Setup();
                break;
            case 1:
                if (!compact)
                    Compose();
                break;
            case 2:
                TimingPanel();
                break;
            case 3:
                Design();
                break;
            case 4:
                Verify();
                break;
            case 5:
                Preferences();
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
        Label(title, 16, 195, 22, bright, true, false, 208);
        Label(Path.GetFileName(audioFile) == "" ? "未载入音轨" : Path.GetFileName(audioFile), 16, 222, 14, muted, false, false, 208);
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
        string placementLabel = shownFlags.Length == 0 ? tools[tool] : $"{tools[tool]}   ·   {shownFlags}";
        Label(n == null ? placementLabel : n.Kind + "   × " + selected.Count, 18, 251, 20, cyan, true, false, 207);
        Label(Stamp(pending.Active ? pending.Time : n?.Time ?? Snap(Time)), 233, 251, 15, muted, true, false, 108);
        if (n != null)
        {
            Btn(n.Raw.Length > 31 ? n.Raw[..30] + "…" : n.Raw, 18, 278, 324, () => Input("Simai", n.Raw, s => Transform(_ => s)), false, 38);
            if (n.Slides.Count > 0)
            {
                SlideProperties(n);
                Label("虚线左端调等待，右端调时长 · Shift 横拖引导星", 18, 498, 12, muted);
            }
            else if (n.IsHold)
            {
                Label("持续时间", 18, 353, 15, muted);
                Btn($"{n.Hold:0.##} ms", 148, 334, 194, () => DurationDialog(n, false));
            }
            else
                Label("拖动圆盘物件更改位置", 18, 355, 15, muted);
            Btn("↶   45°", 18, 411, 102, () => Transform(x => Edits.Transform(x.Raw, -1, false)));
            Btn("↷   45°", 129, 411, 102, () => Transform(x => Edits.Transform(x.Raw, 1, false)));
            Btn(T("镜像", "Mirror", "反転"), 240, 411, 102, () => Transform(x => Edits.Transform(x.Raw, 0, true)));
            if (n.Slides.Count > 0 && selected.Count == 1)
                Btn(Caption("编辑 Slide", Cmd.EditSlide), 18, 454, 158, () => RunCommand(Cmd.EditSlide), true);
            bool split = n.Slides.Count > 0 && selected.Count == 1;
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
            if (OperatingSystem.IsAndroid() && pending.Active)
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
        else
        {
            Label(tool == 0 ? T("点击物件选择，拖动可框选", "Click or drag to select", "クリックまたはドラッグで選択") : tool >= 4 ? "点击触摸区域放置" : "点击按键方向放置", 18, 302, 16, bright);
            Label("滚轮移动时间轴", 18, 349, 15, muted);
            Label("Ctrl + 滚轮缩放", 18, 380, 15, muted);
            if (cfg.RhythmLines && cfg.RingBrightness > 0 && tool is 1 or 2)
                Label(tool == 1 ? "点击圆环吸附到该拍" : "在两条圆环之间拖动设置起止拍", 18, 410, 14, cyan);
            Btn(tool is 2 or 5 ? "持续时间   [" + length + "]" : T("插入 Simai", "Insert Simai", "Simai 挿入"), 18, 438, 324, () => { if (tool is 2 or 5) EditLength(); else Input("Simai", "1", s => Put(s, Snap(Time))); });
        }
        Box(18, 509, 324, 1, line);
        Label("Simai", 18, 544, 18, bright, true);
        Btn(Caption(T("编辑", "Edit", "編集"), Cmd.Text), 210, 527, 132, ShowEditor, false, 32, cyan, 14);
        int pos = focus?.Position ?? chart.Cells.LastOrDefault(c => c.Time <= Time)?.Position ?? 0;
        int row = Math.Max(0, Array.FindLastIndex(offsets, k => k <= pos));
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
            Hit(14, y - 14, 332, 28, () => { var hit = chart.Notes.FirstOrDefault(x => x.Position >= offsets[k]); if (hit != null) Select(hit); });
        }
        Box(18, 776, 324, 1, line);
        Label(chart.Notes.Count + "  NOTES", 18, 804, 14, muted, true);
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
            Btn(value == "" ? "—" : value, 212, y, 440, () => Input(key, value, s => { doc.Set(key, s); Reload(); }));
        }
        Btn("谱面整体 Offset   ·   毫秒", 45, 758, 606, () => OffsetDialog(false));
        Btn("音频  /  " + Path.GetFileName(audioFile), 45, 668, 606, () => OpenDialog(1));
        Btn("背景  /  " + Path.GetFileName(bgPath), 45, 713, 606, () => OpenDialog(2));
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
        Btn(OperatingSystem.IsAndroid() ? "导出 maidata.txt" : "另存为", 930, 710, 218, () => SaveDialog(true));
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
        doc.Change(Document.Set(Document.Set(doc.Text, key, other), "first_" + id, doc.Get("first_" + doc.Level, doc.Get("first", "0"))));
        Reload();
        Msg("已同步时间控制点");
    }
    void TimingPanel()
    {
        float width = W - 512;
        Panel(0, width, T("时间控制点", "Control Points", "タイミング"));
        var p = Point;
        int count = chart.Tempos.Count;
        if (timingIndex < 0 && Playing)
            pointScroll = Math.Clamp(chart.Tempos.IndexOf(p) - 5, 0, Math.Max(0, count - 12));
        pointScroll = Math.Clamp(pointScroll, 0, Math.Max(0, count - 12));
        Label("TIME", 28, 199, 14, muted, true);
        Label("BPM", width * .34f, 199, 14, muted, true);
        Label("BEAT LENGTH", width * .56f, 199, 14, muted, true);
        Label("拍号", width * .86f, 199, 14, muted, true);
        for (int i = pointScroll; i < Math.Min(count, pointScroll + 12); i++)
        {
            int k = i;
            var q = chart.Tempos[k];
            float y = 221 + 42 * (i - pointScroll);
            Box(16, y, width - 32, 39, q == p ? "38584D" : "2B3632", q == p ? 1 : .74f);
            Box(16, y, 3, 39, q == p ? cyan : muted);
            Label(Stamp(q.Time), 30, y + 19, 16);
            Label(Number(q.Bpm), width * .34f, y + 19, 16, gold, true);
            Label(Number(Math.Round(q.Beat, 4)) + " ms", width * .56f, y + 19, 16);
            Label(meter + " / 4", width * .86f, y + 19, 15, muted);
            Hit(16, y, width - 32, 39, () => { timingIndex = k; Seek(q.Time); });
        }
        Label($"{pointScroll + 1} – {Math.Min(count, pointScroll + 12)}    /    {count}", 24, 750, 14, muted);
        Btn("+  添加控制点", 18, 779, 164, () => { Commit(Edits.Insert(body, chart, Time, "(" + Number(p.Bpm) + ")", true)); timingIndex = -1; });
        Btn("删除", 192, 779, 116, () => { if (count > 1) { Commit(body.Remove(p.Position, p.Length)); timingIndex = -1; } });
        Btn("整体 Offset", 318, 779, 155, () => OffsetDialog(false));
        Btn("跟随播放", width - 163, 779, 145, () => timingIndex = -1, timingIndex < 0);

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
        Field("拍号", meter, 652, 1, v => meter = Math.Clamp((int)v, 1, 16));
        Box(23, 709, 454, 1, line);
        Btn("节拍器    " + (metro ? "ON" : "OFF"), 23, 745, 225, () => metro = !metro, metro);
        Btn("调整已有物件    " + (cfg.Adjust ? "ON" : "OFF"), 260, 745, 217, () => cfg.Adjust = !cfg.Adjust, cfg.Adjust, 34, cyan);
    }
    void Verify()
    {
        Panel(0, W - 466, T("谱面校验", "Verify", "検証"));
        var issues = chart.Errors.ToList();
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
                int count = chart.Notes.Count(n => kind switch { "Break" => n.Flags.Contains('b') || n.Slides.Any(s => s.Break), "EX" => n.Flags.Contains('x'), _ => n.Kind == kind });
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
        Summary("音轨", Path.GetFileName(audioFile));
        Summary("音轨时长", Stamp(Duration));
        Summary("谱面结束", Stamp(chart.End));
        Summary("Simai 行数", lines.Length.ToString());
        Btn(Caption("编辑 Simai", Cmd.Text), 22, 726, 410, ShowEditor);
        Btn("返回编排", 22, 773, 410, () => page = 1, true, 39);
    }
    void Design()
    {
        Panel(0, 240, T("背景", "Background", "背景"));
        Label(bgPath == "" ? "未设置背景" : Path.GetFileName(bgPath), 16, 205, 17, bright, true, false, 208);
        Btn("选择图片或视频", 16, 252, 208, () => OpenDialog(2));
        Btn("清除背景", 16, 297, 208, () => Background(null));
        Box(16, 359, 208, 1, line);
        Btn("显示背景", 16, 391, 208, () => ShowBackground(!BackgroundEnabled), BackgroundEnabled);
        Btn("背景暗度   " + (int)(cfg.Dim * 100) + "%", 16, 438, 208, () => NumberDialog("背景暗度 %", cfg.Dim * 100, x => cfg.Dim = (float)Math.Clamp(x / 100, 0, 1)));
        if (bgPath != "")
        {
            Label(video != null ? "视频背景  ·  跟随音轨" : "图片背景", 16, 516, 15, muted);
            if (video != null)
                Btn(cfg.FillVideo ? "PV 缩放   ·   铺满" : "PV 缩放   ·   Majdata", 16, 590, 208,
                    () => { cfg.FillVideo = !cfg.FillVideo; Store(); }, !cfg.FillVideo);
            if (video != null && imagePath != null)
                Btn("切换为背景图片", 16, 542, 208, () => { Background(imagePath); ShowBackground(true); });
            else if (video == null && moviePath != null)
                Btn("切换为背景视频", 16, 542, 208, () => { Background(moviePath); ShowBackground(true); });
        }
        Panel(W - 360, 360, T("预览", "Preview", "プレビュー"));
        Label(title, 20, 207, 21, bright, true, false, 320);
        Label(levels[doc.Level] + "    " + level, 20, 243, 16, colours[doc.Level], true);
        Box(20, 277, 320, 1, line);
        Slider("流速", 319, 320, cfg.Speed, 1, 20, .25f, v => cfg.Speed = v);
        Slider("Touch", 370, 320, cfg.TouchSpeed, 1, 20, .25f, v => cfg.TouchSpeed = v);
        Slider("圆盘大小", 421, 320, cfg.Scale, .6f, 1.05f, .01f, v => cfg.Scale = v);
        Btn("触摸区域", 20, 473, 154, () => cfg.Sensors = !cfg.Sensors, cfg.Sensors);
        Btn("按键编号", 186, 473, 154, () => cfg.Numbers = !cfg.Numbers, cfg.Numbers);
        Slider("节拍线亮度", 562, 320, cfg.RingBrightness * 100, 0, 100, 1, v => cfg.RingBrightness = v / 100, "%");
        Slider("节拍线粗细", 613, 320, cfg.RingThickness, .5f, 6, .25f, v => cfg.RingThickness = v, " px");
        Btn("圆盘节奏线    " + BeatModeName, 20, 655, 320, CycleBeatMode, cfg.RhythmLines);
        Btn("更多设置", 20, 724, 320, () => page = 5);
        Btn(Caption("全屏预览", Cmd.Preview), 20, 771, 320, Preview, true, 40, gold);
    }
    Action<float>? moveSlider;
    void Slider(string label, float y, float width, float value, float min, float max, float step, Action<float> apply, string suffix = "", float start = 20)
    {
        float x = start + width * .41f, w = width * .39f;
        if (label != "")
            Label(label, start, y, 15, bright, false, false, x - start - 10);
        float u = Math.Clamp((value - min) / (max - min), 0, 1);
        Box(x, y - 2, w, 4, "52645E");
        Box(x, y - 2, w * u, 4, cyan);
        Dot(x + shiftX + w * u, y + shiftY, 6, cyan);
        float absolute = x + shiftX;
        Hit(x - 7, y - 15, w + 14, 30, () =>
        {
            drag = "slider";
            moveSlider = px =>
            {
                float t = min + Math.Clamp((px - absolute) / w, 0, 1) * (max - min);
                apply(Math.Clamp(MathF.Round(t / step) * step, min, max));
                saveAt = Clock.CurrentTime + 550;
            };
            moveSlider(mouse.X);
        });
        Btn(Number(Math.Round(value, 2)) + suffix, start + .83f * width, y - 14, .17f * width, () => NumberDialog(label, value, v =>
        {
            apply(Math.Clamp((float)v, min, max));
            Store();
        }), false, 28, cyan, 13);
    }
    void Preferences()
    {
        float col = (W - 24) / 3f, w = col - 40;
        Panel(0, col, T("编辑器", "Editor", "エディター"));
        int i = 0;
        void ToggleSetting(string label, bool active, Action change)
        {
            int y = 203 + 47 * i++;
            if (shiftX > 0)
                y = 552 + (i - 8) * 37;
            Label(label, 20, y, 15, bright);
            Btn(active ? "ON" : "OFF", col - 96, y - 15, 76, change, active, 30, cyan, 13);
        }
        ToggleSetting("时间轴刻度", cfg.Ticks, () => cfg.Ticks = !cfg.Ticks);
        ToggleSetting("控制点", cfg.Timing, () => cfg.Timing = !cfg.Timing);
        ToggleSetting("休息区间", cfg.Breaks, () => cfg.Breaks = !cfg.Breaks);
        ToggleSetting("放置时自动定位", cfg.AutoSeek, () => cfg.AutoSeek = !cfg.AutoSeek);
        ToggleSetting("打击标记", cfg.Markers, () => cfg.Markers = !cfg.Markers);
        ToggleSetting("触摸区域", cfg.Sensors, () => cfg.Sensors = !cfg.Sensors);
        ToggleSetting("按键编号", cfg.Numbers, () => cfg.Numbers = !cfg.Numbers);
        Box(20, 517, w, 1, line);
        Slider("波形透明度", 554, w, cfg.Wave * 100, 0, 100, 1, v => cfg.Wave = v / 100, "%");
        Slider("背景暗度", 603, w, cfg.Dim * 100, 0, 100, 1, v => cfg.Dim = v / 100, "%");
        Btn("简体中文   /   English   /   日本語", 20, 651, w, () => cfg.Language = (cfg.Language + 1) % 3);
        Btn("圆盘节奏线    " + BeatModeName, 20, 706, w, CycleBeatMode, cfg.RhythmLines);
        Btn($"全局播放 Offset    {cfg.GlobalOffset:+0;-0;0} ms", 20, 751, w, () => OffsetDialog(true), cfg.GlobalOffset != 0, 32);
        Btn(Caption("快捷键", Cmd.Keys), 20, 792, w * .49f, ShortcutDialog, false, 38);
        Btn("完成", 20 + w * .51f, 792, w * .49f, () => { Store(); page = 1; }, true, 38);

        Panel(col + 12, col, "maimai");
        Slider("Tap / Slide 流速", 203, w, cfg.Speed, 1, 20, .25f, v => cfg.Speed = v);
        Slider("Touch 流速", 250, w, cfg.TouchSpeed, 1, 20, .25f, v => cfg.TouchSpeed = v);
        Label("Hold 流速", 20, 297, 15);
        Btn(cfg.HoldSpeed > 0 ? "独立" : "跟随 Tap", col - 143, 282, 123, () => cfg.HoldSpeed = cfg.HoldSpeed == 0 ? cfg.Speed : 0, cfg.HoldSpeed == 0, 30);
        if (cfg.HoldSpeed > 0)
            Slider("Hold", 344, w, cfg.HoldSpeed, 1, 20, .25f, v => cfg.HoldSpeed = v);
        Slider("星星大小", 393, w, cfg.StarScale, .5f, 2, .05f, v => cfg.StarScale = v);
        Slider("圆盘大小", 440, w, cfg.Scale, .6f, 1.05f, .01f, v => cfg.Scale = v);
        Slider("仅画面提前  ms", 487, w, cfg.Offset, -1000, 1000, 1, v => cfg.Offset = (int)v);
        Box(20, 517, w, 1, line);
        i = 7;
        ToggleSetting("星星旋转", cfg.Spin, () => cfg.Spin = !cfg.Spin);
        ToggleSetting("Slide 轨迹", cfg.Paths, () => cfg.Paths = !cfg.Paths);
        ToggleSetting("EACH 连线", cfg.Each, () => cfg.Each = !cfg.Each);
        ToggleSetting("烟花", cfg.Effects, () => cfg.Effects = !cfg.Effects);
        Slider("节拍线亮度", 705, w, cfg.RingBrightness * 100, 0, 100, 1, v => cfg.RingBrightness = v / 100, "%");
        Slider("节拍线粗细", 746, w, cfg.RingThickness, .5f, 6, .25f, v => cfg.RingThickness = v, " px");
        Btn("星星后置", 20, 778, w * .48f, StarPreviewDialog, false, 38);
        Btn("恢复默认流速", 20 + w * .52f, 778, w * .48f, () => { cfg.Speed = cfg.TouchSpeed = 7.5f; cfg.HoldSpeed = 0; }, false, 38);

        Panel(W - col, col, T("音频", "Audio", "オーディオ"));
        Slider("总音量", 198, w, cfg.Master * 100, 0, 100, 1, v => SetMaster(v / 100), "%");
        Btn(Caption(cfg.Muted ? "取消静音" : "静音", Cmd.Mute), 20, 220, w, ToggleMute, cfg.Muted, 30);
        Slider("音乐", 275, w, (float)music.Value * 100, 0, 100, 1, v => music.Value = v / 100, "%");
        Slider("音效总音量", 313, w, cfg.Sfx * 100, 0, 100, 1, v => cfg.Sfx = v / 100, "%");
        Box(20, 336, w, 1, line);
        i = 0;
        foreach (string name in sounds.Keys)
        {
            float y = 357 + i++ * 29;
            Btn("▶   " + name, 20, y - 14, w * .37f, () => Audition(name), false, 28, cyan, 12);
            Slider("", y, w, cfg.Volumes.GetValueOrDefault(name, 1) * 100, 0, 100, 1, v => cfg.Volumes[name] = v / 100, "%");
        }
        Btn("停止试听", 20, 791, w * .48f, StopSounds, false, 30);
        Btn("重置分轨", 20 + w * .52f, 791, w * .48f, () => cfg.Volumes.Clear(), false, 30);
    }
}
