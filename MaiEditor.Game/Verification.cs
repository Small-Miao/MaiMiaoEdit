namespace MaiEditor;

public partial class Studio
{
    MeasureMap? measures;

    void ComposeSummary()
    {
        if (measures?.Map != EditMap || measures.Fallback != meter)
            measures = new(EditMap, meter);
        var bar = measures.At(Time);
        var total = previewStats.Total;

        Label(Ui.F($"第 {bar.Number} 小节   ·   第 {bar.Beat} 拍"), 18, 253, 18, bright, true, max: 245);
        Label($"{bar.Meter.Numerator}/{bar.Meter.Denominator}", 306, 253, 17, cyan, true, true, 72);
        Label($"{EditMap.At(Time).Bpm:0.##} BPM", 18, 289, 16, muted, true, max: 155);
        Label(Stamp(Time), 256, 289, 16, muted, false, true, 170);

        void Count(int index, string name, int count, string color)
        {
            float x = index * 110 + 18;
            Box(x, 316, 104, 83, panel, 1, 7);
            Label(name, x + 52, 338, 14, muted, true, true);
            Label(count.ToString(), x + 52, 372, 22, color, true, true, 93);
        }
        Count(0, Ui.Tr("总连击"), total.Total, bright);
        Count(1, "Break", total.Break, gold);
        Count(2, "Touch", total.Touch, cyan);
        if (tool is 2 or 5)
        {
            Btn(Ui.Tr("持续时间   [") + length + "]", 18, 424, 324, EditLength, false, 49);
            return;
        }
        Label(Ui.Tr("批量选择"), 18, 428, 15, muted, true);
        Btn(Ui.Tr("本小节"), 18, 449, 103, () => SelectGroup(n => n.Time >= bar.Start - .00001 && n.Time < bar.End - .00001));
        Btn("Break", 128, 449, 103, () => SelectGroup(n => n.PlayableHead && n.Flags.Contains('b') ||
            n.Slides.Any(s => s.Break && !s.VisualOnly && !s.Mine)));
        Label(Caption(Ui.Tr("全选"), Cmd.All), 271, 428, 13, muted, true, true, 142);
        Btn(Ui.Tr("全选"), 238, 449, 104, () => RunCommand(Cmd.All));
    }

    void SelectGroup(Func<Note, bool> match)
    {
        selected.Clear();
        selected.UnionWith(VisualNotes(EditMap.Notes).Where(n => LayerEditable(n.Stream) && match(n)));
        if (selected.Count == 0) Msg(Ui.Tr("当前编辑范围没有符合条件的物件"));
    }

    ChartHealth? health;
    int findingScroll;
    bool countObjects;
    static readonly string[] objectKinds = ["Tap", "Hold", "Slide", "Star", "Touch", "Touch Hold", "Touch Slide", "噪域", "轨迹继承"];
    Note? outsideTrack;
    double? outsideScript;

    // 声音仍受真实音轨时长约束。越界检查只在暂停、选中目标时将工作区移到该物件。
    double TimelinePosition()
    {
        if (outsideScript is double target && page == simaiPage && !Playing && !full &&
            target == scriptCaretTime && (target < 0 || target > Duration)) return target;
        outsideScript = null;
        if (outsideTrack is { } note && page == 1 && !Playing && !full && selected.Contains(note))
            return note.Time;
        outsideTrack = null;
        return Time;
    }

    void RefreshPreview(Chart view)
    {
        chart = view;
        wholeStats = null;
        health = null;
        outsideTrack = null;
        measures = null;
    }

    const int findingRows = 5;

    double LoadedAudioLength =>
#if WEB
        audioLength;
#else
        audioFile.Length > 0 && track.IsLoaded ? track.Length : 0;
#endif

    enum FindingKind { All, Errors, Warnings, Muri }
    FindingKind findingFilter;
    int findingIndex = -1;
    string? checkedBody;
    MuriOptions? checkedMuri;

    // 正文出错时解析器保留上次可播放的物件。此时只允许定位当前正文的语法错误。
    IReadOnlyList<ChartFinding> VisibleWarnings => findingFilter switch
    {
        FindingKind.Errors => [],
        FindingKind.Muri => health?.Muri ?? [],
        _ => health?.Findings ?? []
    };
    int FindingCount => chart.Errors.Count > 0
        ? findingFilter is FindingKind.All or FindingKind.Errors ? chart.Errors.Count : 0
        : VisibleWarnings.Count;

    void FilterFindings(FindingKind kind)
    {
        findingFilter = kind;
        findingIndex = -1;
        findingScroll = 0;
    }

    void StepFinding(int step)
    {
        if (FindingCount == 0) return;
        int target = findingIndex < 0 ? (step > 0 ? 0 : FindingCount - 1) :
            (findingIndex + step + FindingCount) % FindingCount;
        SelectFinding(target);
    }

    void SelectFinding(int index)
    {
        if (index < 0 || index >= FindingCount) return;
        findingIndex = index;
        findingScroll = Math.Clamp(findingScroll, index - findingRows + 1, index);
        if (chart.Errors.Count != 0 || health == null) return;
        if (Playing) Toggle();
        Seek(VisibleWarnings[index].Note.Time);
    }

    void FindingText(int index)
    {
        if (!CanNavigate() || index < 0 || index >= FindingCount) return;
        SelectFinding(index);
        int offset = chart.Errors.Count > 0 ? chart.Errors[index].Position : VisibleWarnings[index].Note.Position;
        if (Playing) Toggle();
        ChooseEditorMode(true);
        if (page == simaiPage) repairOffset = offset;
    }

    void ScrollFindings(int delta)
    {
        findingScroll = Math.Clamp(findingScroll + delta, 0, Math.Max(0, FindingCount - findingRows));
    }

    void LocateFinding(Note note)
    {
        if (!CanNavigate() || chart.Errors.Count != 0 || !chart.Notes.Contains(note)) return;
        ChooseStream(note.Stream);
        tool = 0;
        if (LayerEditable(note.Stream)) selected.Add(note);
        Seek(note.Time);
        if (note.Time < 0 || note.Time > Duration)
        {
            outsideTrack = note;
            Msg(Ui.Tr("已选中音轨外的物件，播放头停在音轨边界"));
        }
    }

    void Verify()
    {
        if (health == null || health.AudioLength != LoadedAudioLength || checkedMuri != cfg.Muri)
        {
            var filter = health != null && checkedMuri != cfg.Muri ? findingFilter : FindingKind.All;
            checkedMuri = cfg.Muri;
            health = new(chart, previewStats, LoadedAudioLength, MuriAnalyzer.Check(chart, checkedMuri));
            FilterFindings(filter);
        }
        if (!ReferenceEquals(checkedBody, body))
        {
            checkedBody = body;
            FilterFindings(FindingKind.All);
        }
        var stats = previewStats.Total;
        float width = W - 466;
        Panel(0, width, T("谱面校验", "Verify", "検証"));
        Label(Ui.Tr("判定密度    NPS"), 25, 205, 21, bright, true);
        Label(chart.Errors.Count == 0 ? Ui.Tr("点击曲线定位  ·  空格试听") : Ui.Tr("显示上一次可播放的谱面"), 225, 205, 15, muted);
        DensityCurve(health, width);
        Box(25, 453, width - 50, 1, line);
        Label(countObjects ? Ui.Tr("物件分布") : Ui.Tr("判定统计"), 25, 487, 20, bright, true);
        Btn(countObjects ? Ui.Tr("查看判定统计") : Ui.Tr("查看物件分布"), width - 186, 469, 161, () => countObjects = !countObjects, h: 36);
        Label(Ui.F($"{chart.Notes.Count} 个物件     /     {stats.Total} 连击"), 151, 487, 16, muted, true, max: width - 590);
        Label(levels[doc.Level] + "   " + level, width - 320, 487, 17, colours[doc.Level], true, true, 206);
        float col = (width - 94) / 2;
        int rows = countObjects ? Math.Max(3, (health.Objects.Count + 1) / 2) : 3;
        float maxCount = Math.Max(1, countObjects ? chart.Notes.Count : stats.Total);
        void CountBar(int index, string label, int count, string color)
        {
            float x = 25 + index % 2 * (col + 44), y = 513 + 135f / rows * (index / 2 + .5f);
            Label(label, x, y, 16, bright, true, max: 86);
            Box(x + 93, y - 4, col - 178, 8, line, 1, 4);
            if (count > 0)
                Box(x + 93, y - 4, Math.Max(3, (col - 178) * count / maxCount), 8, color, 1, 4);
            Label(count.ToString(), x + col - 35, y, 17, color, true, true, 68);
        }
        if (countObjects)
        {
            int index = 0;
            foreach (var kind in objectKinds)
                if (health.Objects.TryGetValue(kind, out int count))
                    CountBar(index++, Ui.Tr(kind), count, cyan);
            if (index == 0) Label(Ui.Tr("暂无物件"), 25, 544, 16, muted);
        }
        else
        {
            CountBar(0, "Tap", stats.Tap, cyan);
            CountBar(1, "Hold", stats.Hold, cyan);
            CountBar(2, "Slide", stats.Slide, cyan);
            CountBar(3, "Touch", stats.Touch, cyan);
            CountBar(4, "Break", stats.Break, gold);
            CountBar(5, "EX", health.ExCount, violet);
        }
        Box(25, 659, width - 50, 54, panel, 1, 7);
        bool exact = Over(25, shiftY + 659, width - 50, 54);
        string weight = stats.BreakBasePercent.ToString(exact ? "0.######" : "0.00");
        Label(Ui.F($"Break   × {stats.Break}     ·     DX 基础权重 {weight}%     +     附加 {stats.BreakBonusPercent:0}%"), 43, 686, 17, gold, true, max: width - 86);
        Box(25, 739, width - 50, 1, line);
        string trackInfo = health.AudioLength > 0 ? Ui.F($"音轨  {Stamp(health.AudioLength)}") : Ui.Tr("未加载音轨");
        Label(trackInfo, 25, 767, 14, muted, max: 186);
        Label(Ui.Tr("谱面结束   ") + Stamp(health.End), 220, 767, 14, muted, max: 189);
        Label(Ui.F($"Simai   {lines.Length} 行   ·   {chart.Tempos.Count} 个控制点"), 424, 767, 14, muted, max: width - 697);
        Label(Ui.Tr("长按和滑轨在尾端计入密度"), width - 244, 767, 14, muted);
        FindingList(health);
    }

    void DensityCurve(ChartHealth report, float width)
    {
        const float left = 67, top = 252, bottom = 392;
        float span = width - 104;
        var points = report.Density;
        var peak = points[report.PeakIndex];
        int ceiling = Math.Max(2, (peak.Count + 1) / 2 * 2);
        float X(double t) => left + span * (float)Math.Clamp(t / report.Span, 0, 1);
        float Y(int count) => bottom - (bottom - top) * count / ceiling;
        float At(int index) => X(index * report.BucketDuration);

        Box(25, top - 22, width - 50, bottom - top + 66, panel, 1, 8);
        for (int i = 0; i <= 2; i++)
        {
            int value = ceiling * i / 2;
            Label(value.ToString(), 46, Y(value), 13, muted, center: true, max: 36);
            Box(left, Y(value), span, 1, line);
        }
        for (int i = 0; i <= 4; i++)
        {
            double t = report.Span * i / 4;
            Box(X(t), top, 1, bottom - top, line, .54f);
            Label(Stamp(t), Math.Clamp(X(t), left + 11, width - 81), bottom + 21, 13, muted, center: true);
        }
        for (int i = 1; i < points.Count; i++)
            Line(new(shiftX + At(i - 1), shiftY + Y(points[i - 1].Count)), new(shiftX + At(i), shiftY + Y(points[i].Count)), 2.5f, cyan);
        if (At(points.Count - 1) < left + span)
            Line(new(shiftX + At(points.Count - 1), shiftY + Y(points[^1].Count)), new(shiftX + left + span, shiftY + Y(points[^1].Count)), 2.5f, cyan);
        Box(X(Time) - 1, top - 5, 2, bottom - top + 10, bright, .75f);
        if (peak.Count > 0)
        {
            Dot(shiftX + At(report.PeakIndex), shiftY + Y(peak.Count), 6, gold);
            Label(Ui.F($"峰值   {peak.Count} NPS     {Stamp(peak.Time)}"), width - 169, 205, 17, gold, true, true, 282);
        }
        else Label(Ui.Tr("暂无判定物件"), width / 2, (top + bottom) / 2, 17, muted, true, true);
        float origin = shiftX + left;
        int Index() => Math.Clamp((int)Math.Round((mouse.X - origin) / span * report.Span / report.BucketDuration), 0, points.Count - 1);
        if (Over(origin - 8, shiftY + top - 12, span + 16, bottom - top + 24))
        {
            int index = Index();
            var point = points[index];
            float x = At(index);
            Box(x, top, 1, bottom - top, bright, .65f);
            Dot(shiftX + x, shiftY + Y(point.Count), 5, bright);
            float tip = Math.Clamp(x + (x > width / 2 ? -129 : 17), left + 4, width - 152);
            Box(tip, top + 6, 112, 58, EditorTheme.Button, .98f, 7);
            Label($"{point.Count} NPS", tip + 56, top + 24, 15, bright, true, true);
            Label(Stamp(point.Time), tip + 56, top + 47, 14, muted, center: true);
        }
        Hit(left - 8, top - 12, span + 16, bottom - top + 24, () => Seek(points[Index()].Time));
    }

    void FindingList(ChartHealth report)
    {
        Panel(W - 454, 454, Ui.Tr("检查结果"));
        int count = FindingCount;
        bool syntax = chart.Errors.Count > 0;
        int errors = chart.Errors.Count, warnings = syntax ? 0 : report.Findings.Count;
        if (findingIndex >= count) findingIndex = -1;
        ScrollFindings(0);

        void Filter(FindingKind kind, int x, string caption) =>
            OutlineButton(caption, x, 228, 98, 34, () => FilterFindings(kind),
                findingFilter == kind ? EditorTheme.Current : EditorTheme.Subtle, 14);

        Label(syntax ? Ui.F($"{errors} 处语法错误") : warnings > 0 ? Ui.F($"{warnings} 条警告") : Ui.Tr("未发现问题"),
            22, 198, 21, syntax ? EditorTheme.Danger : warnings > 0 ? gold : cyan, true, max: 190);
        Label(syntax ? Ui.Tr("请先修复正文语法") : warnings > 0 ? Ui.Tr("警告不影响保存和导出") : Ui.Tr("已检查当前难度"),
            326, 198, 15, muted, center: true, max: 210);
        Filter(FindingKind.All, 22, Ui.Tr("全部"));
        Filter(FindingKind.Errors, 126, Ui.F($"错误  {errors}"));
        Filter(FindingKind.Warnings, 230, syntax ? Ui.Tr("警告  —") : Ui.F($"警告  {warnings}"));
        Filter(FindingKind.Muri, 334, syntax ? Ui.Tr("无理  —") : Ui.F($"无理  {report.Muri.Count}"));

        if (count == 0)
        {
            void Status(int index, string item, bool checkedItem = true)
            {
                int y = 290 + index * 57;
                Box(22, y, 410, 50, panel, 1, 7);
                Label(item, 39, y + 25, 16, bright);
                Label(checkedItem ? Ui.Tr("通过") : Ui.Tr("无音轨"), 374, y + 25, 15, checkedItem ? cyan : muted, true, true);
            }
            if (syntax)
                Label(Ui.Tr("修复语法后，将重新检查物件。"), 22, 324, 16, muted);
            else
            {
                if (findingFilter is FindingKind.All or FindingKind.Errors) Status(0, Ui.Tr("Simai 语法"));
                if (findingFilter != FindingKind.Errors)
                {
                    int first = findingFilter == FindingKind.All ? 1 : 0;
                    Status(first, Ui.Tr("叠键与多押"));
                    Status(first + 1, Ui.Tr("内无、外无与撞尾"));
                    if (findingFilter != FindingKind.Muri)
                    {
                        Status(first + 2, Ui.Tr("超出音轨结尾"), report.AudioLength > 0);
                        Status(first + 3, Ui.Tr("零等待滑轨"));
                    }
                }
            }
        }
        else
        {
            for (int i = 0; i < Math.Min(findingRows, count - findingScroll); i++)
                FindingCard(i + findingScroll, 277 + i * 72, syntax);
            OutlineButton(Ui.Tr("上一条"), 22, 651, 106, 35, () => StepFinding(-1), EditorTheme.Subtle);
            string position = findingIndex < 0 ? $"{findingScroll + 1} – {Math.Min(findingScroll + findingRows, count)}" : (findingIndex + 1).ToString();
            Label($"{position}  /  {count}", 227, 669, 15, muted, true, true, 180);
            OutlineButton(Ui.Tr("下一条"), 326, 651, 106, 35, () => StepFinding(1), EditorTheme.Subtle);
            Label(syntax ? Ui.Tr("点击错误定位到正文") : report.Muri.Count > 0 ?
                Ui.Tr("点时间试听，点说明进入编排，点 ↔ 查看关联物件") :
                Ui.Tr("点时间定位试听，点说明进入编排"), 22, 706, 14, muted, max: 410);
        }
        bool chosen = findingIndex >= 0;
        if (chosen)
            Btn(Ui.Tr("在 Simai 分屏定位"), 22, 727, 410, () => FindingText(findingIndex), syntax, 37);
        else
            Btn(Caption(Ui.Tr("独立文本编辑"), Cmd.Text), 22, 727, 410, ShowEditor, h: 37);
        if (chosen && !syntax)
            Btn(Ui.Tr("在编排中查看选中项"), 22, 773, 410, () => LocateFinding(VisibleWarnings[findingIndex].Note), true, 40);
        else
            Btn(Ui.Tr("返回编排"), 22, 773, 410, () => Navigate(1), !syntax, 40);
    }

    void FindingCard(int index, int y, bool syntax)
    {
        bool picked = index == findingIndex;
        bool over = Over(shiftX + 22, shiftY + y, 410, 65);
        string tint = syntax ? EditorTheme.Danger : gold;
        Box(22, y, 410, 65, picked ? cyan : line, 1, 8);
        Box(23, y + 1, 408, 63, picked ? EditorTheme.Selected : over ? EditorTheme.Button : panel, 1, 7);
        Box(24, y + 9, 3, 47, tint);
        Box(36, y + 8, 48, 21, tint, .14f, 5);
        Label(syntax ? Ui.Tr("错误") : Ui.Tr("警告"), 60, y + 19, 13, tint, true, true, 46);
        if (syntax)
        {
            var error = chart.Errors[index];
            Label(Ui.F($"正文第 {error.Position + 1} 个字符"), 97, y + 19, 15, bright, true, max: 278);
            Label(ShortTitle(error.DisplayMessage, 36), 38, y + 46, 15, bright, max: 374);
            Hit(22, y, 410, 65, () => FindingText(index));
            return;
        }
        var finding = VisibleWarnings[index];
        var note = finding.Note;
        string reason = finding.Kind switch
        {
            ChartWarning.Duplicate => Ui.Tr("叠键 · 同拍同键"),
            ChartWarning.Overlap => Ui.Tr("叠键 · 长按重叠"),
            ChartWarning.Stacked => Ui.Tr("叠键 · 触区占用"),
            ChartWarning.SlideHeadTap => Ui.Tr("外无 · 起点抢判"),
            ChartWarning.TapOnSlide => Ui.Tr("撞尾 · 轨迹抢判"),
            ChartWarning.SlideTooFast => Ui.Tr("内无 · 滑轨提前完成"),
            ChartWarning.MultiTouch when finding.Hands == 2 => Ui.Tr("多押 · 共头分叉"),
            ChartWarning.MultiTouch => Ui.F($"多押 · 需要 {finding.Hands} 只手"),
            ChartWarning.PastAudio => Ui.Tr("超出音轨结尾"),
            _ => Ui.Tr("零等待滑轨")
        };
        string lane = note.Zone == "C" ? Ui.Tr("中心 C") : note.Touch ? Ui.F($"触区 {note.Zone}{note.Lane}") :
            note.DKey ? Ui.F($"{note.Lane} 轨 D 键") : Ui.F($"{note.Lane} 轨");
        if (note.Stream > 0) lane += Ui.F($"  ·  流 {note.Stream}");
        Label(Stamp(note.Time), 97, y + 19, 15, cyan, true, max: 111);
        Label(lane, 215, y + 19, 14, muted, true, max: 127);
        Label(reason, 38, y + 46, 16, bright, true, max: 159);
        Hit(22, y, 410, 65, () => { SelectFinding(index); LocateFinding(note); });
        Hit(91, y + 1, 116, 31, () => SelectFinding(index));
        if (finding.Related is { } related)
        {
            string pair = ShortTitle(note.Raw, 7) + " ↔ " + ShortTitle(related.Raw, 7);
            OutlineButton(pair, 203, y + 32, 135, 27, () => { SelectFinding(index); LocateFinding(related); }, EditorTheme.Source, 14);
        }
        else
            Label(Ui.Tr("原文  ") + ShortTitle(note.Raw, 11), 205, y + 46, 14, muted, max: 134);
        OutlineButton(Ui.Tr("正文 ›"), 350, y + 14, 70, 37, () => FindingText(index), EditorTheme.Subtle, 14);
    }
}
