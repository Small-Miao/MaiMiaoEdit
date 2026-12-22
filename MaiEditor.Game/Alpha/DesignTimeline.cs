using MajdataCore;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    // Design 保留波形、拍格、时间标尺。只画效果自身的轨道，空谱显示常用轨道入口。
    const int designRows = 6, designHeight = (NoteTracks.Bottom - NoteTracks.Top) / designRows;
    int trackGutter => page == 3 ? 112 : NoteTracks.Gutter;
    sealed record DesignRow(string Name, string Colour, string Type, AlphaClip[] Clips)
    {
        // 片段可交叠。按前缀最晚结束时间查找，保留从窗口左边延伸过来的长片段。
        readonly double[] latest = EndTimes(Clips);
        static double[] EndTimes(AlphaClip[] clips)
        {
            var result = new double[clips.Length];
            double end = double.NegativeInfinity;
            for (int i = 0; i < clips.Length; i++) result[i] = end = Math.Max(end, clips[i].End);
            return result;
        }

        public int FirstVisible(double from)
        {
            int lo = 0, hi = latest.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (latest[mid] < from) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }
    }
    readonly record struct ClipHit(AlphaClip Clip, float Left, float Right, float Y, bool EndsHere);
    readonly List<ClipHit> designHits = [], designOutlines = [];
    DesignRow[] designRowsCache = [];
    AlphaTimeline? designMap;
    int designOffset, designStreamFilter = -1;
    bool designReady, showAutomationLane;
    static readonly string[] emptyLanes = ["TEXT", "PVOVERLAY", "AUDIO", "NEON", "JLINE", "COLOR"];

    static int RowOrder(AlphaClip clip) => clip.Token.Name switch
    {
        "TEXT" => 0, "PVOVERLAY" => 1, "AUDIO" => 2,
        _ => clip.Token.Command?.category switch { AlphaCommandCategory.Filter => 3, AlphaCommandCategory.Display => 4, _ => 5 }
    };

    void BuildDesignRows()
    {
        if (designReady && ReferenceEquals(designMap, chart.Alpha)) return;
        designMap = chart.Alpha;
        designReady = true;
        var rows = new List<DesignRow>();
        var clips = AlphaClip.Read(chart);
        if (designStreamFilter >= 0)
            clips = clips.Where(c => c.Token.Stream == designStreamFilter).ToArray();
        else if (designStreamFilter == -2)
            clips = clips.Where(c => !AlphaStreamMerger.IsStreamIsolatedCommand(c.Token)).ToArray();
        captionClips.Clear();
        if (designMap != null)
            foreach (var (caption, clip) in designMap.Captions.Zip(clips.Where(c => c.Token.Name == "TEXT")))
                captionClips[caption] = clip;
        moveClips = clips.Where(c => c.Token.Name == "MOVE").ToArray();
        foreach (var group in clips.OrderBy(RowOrder).GroupBy(c => c.Key))
            rows.Add(new(AlphaWorkbench.NameOf(group.Key), EventTint(group.Key), group.Key, group.ToArray()));
        foreach (var lane in emptyLanes)
        {
            if (rows.Count >= designRows) break;
            if (!rows.Any(r => r.Type == lane)) rows.Add(new(AlphaWorkbench.NameOf(lane), EventTint(lane), lane, []));
        }
        designRowsCache = rows.ToArray();
        if (designSelection.Count == 1)
        {
            int i = Array.FindIndex(designRowsCache, r => r.Clips.Any(c => c.Token == designSelection[0]));
            if (i >= 0) designOffset = Math.Clamp(designOffset, Math.Max(0, i - designRows + 1), i);
        }
        designOffset = Math.Clamp(designOffset, 0, Math.Max(0, rows.Count - designRows));
    }

    void ScrollDesign(int by)
    {
        if (chooser) ClosePopup();
        designOffset = Math.Clamp(designOffset + by, 0, Math.Max(0, designRowsCache.Length - designRows));
    }

    void DesignGrid()
    {
        BuildDesignRows();
        for (int r = 0; r < designRows; r++)
        {
            float y = NoteTracks.Top + r * designHeight;
            bool hover = mouse.Y >= y && mouse.Y < y + designHeight && mouse.X < timelineW;
            Box(0, y, timelineW, designHeight, hover ? cyan : bright, hover ? .058f : r % 2 == 0 ? .032f : .01f);
            Box(0, y, timelineW, 1, muted, .14f);
            if (r + designOffset >= designRowsCache.Length) continue;
            var row = designRowsCache[r + designOffset];
            Box(1, y + 4, 3, designHeight - 8, row.Colour, row.Clips.Length == 0 ? .42f : 1);
            Label(row.Name, 10, y + designHeight / 2f, 14, row.Clips.Length == 0 ? muted : row.Colour, true, false, trackGutter - 22);
            if (row.Clips.Length == 0 || hover && mouse.X < trackGutter)
                Label("+", trackGutter - 13, y + 12, 16, cyan, true, true);
            Hit(0, y, trackGutter, designHeight, () => ShowAlpha(category: AlphaWorkbench.GroupOf(row.Type), effect: row.Type));
        }
        OutlineButton(cfg.DesignStats ? "统计  ·  开" : "统计  ·  关", W - 112, 46, 99, 30, () =>
        {
            cfg.DesignStats = !cfg.DesignStats;
            saveAt = Clock.CurrentTime + 100;
            if (cfg.DesignStats && display.JudgeInfo <= .001f && display.ComboInfo <= .001f)
                Msg("设置或当前谱面已隐藏两侧统计");
        }, cfg.DesignStats ? EditorTheme.Current : EditorTheme.Subtle);
        OutlineButton("复位滤镜", W - 112, 82, 99, 30, () => Safe(ResetAllActiveFiltersAtPlayhead), EditorTheme.Subtle);
        OutlineButton(showAutomationLane ? "曲线  ·  开" : "曲线轨", W - 112, 118, 99, 30, () =>
        {
            showAutomationLane = !showAutomationLane;
        }, showAutomationLane ? EditorTheme.Current : EditorTheme.Subtle);
        string filterCaption = designStreamFilter switch { -1 => "全部流", -2 => "仅全局", _ => LayerDisplayName(designStreamFilter) };
        if (chart.Alpha?.Streams.Length > 0)
        {
            Label(filterCaption, 9, 48, 12, cyan, true, false, 96);
            Hit(0, 38, trackGutter, 20, () =>
            {
                var opts = new List<Option>
                {
                    new("全部流", () => { designStreamFilter = -1; designReady = false; }),
                    new("仅全局演出", () => { designStreamFilter = -2; designReady = false; }),
                    new("主谱", () => { designStreamFilter = 0; designReady = false; })
                };
                for (int s = 1; s <= Math.Min(chart.Alpha.Streams.Length, 24); s++)
                {
                    int id = s;
                    opts.Add(new(LayerDisplayName(id), () => { designStreamFilter = id; designReady = false; }));
                }
                ShowPopup("按流筛选轨道", opts, mouse);
            });
        }
        bool more = designRowsCache.Length > designRows;
        if (!more && chart.Alpha?.Streams.Length is not > 0) Label("事件", 12, 48, 12, muted, true);
        else if (more)
        {
            if (chart.Alpha?.Streams.Length is not > 0)
                Label($"{designOffset + 1} – {designOffset + designRows} / {designRowsCache.Length}", 9, 48, 12, muted, true, false, 96);
            Btn("↑", W - 114, 157, 46, () => ScrollDesign(-1), false, 30, cyan, 17);
            Btn("↓", W - 60, 157, 46, () => ScrollDesign(1), false, 30, cyan, 17);
        }
    }

    void DesignTimeline()
    {
        timelineHits.Clear();
        timelineTails.Clear();
        designHits.Clear();
        designOutlines.Clear();
        int visibleRows = showAutomationLane ? designRows - 2 : designRows;
        for (int r = 0; r < visibleRows && r + designOffset < designRowsCache.Length; r++)
            DrawDesignRow(designRowsCache[r + designOffset], NoteTracks.Top + r * designHeight + designHeight / 2f);
        DrawAutomationLane();
        foreach (var outline in designOutlines) DrawOutline(outline, cyan);
        if (previewEffect != null)
            foreach (var hit in designHits)
                if (hit.Clip.Token == previewEffect) { DrawOutline(hit, bright); break; }
        if (drag == "event-range")
            Box(Math.Min(down.X, mouse.X), Math.Min(down.Y, mouse.Y), Math.Abs(down.X - mouse.X), Math.Abs(down.Y - mouse.Y), cyan, .22f);
        if (designDrag is { Changed: true, Coordinate: null } d)
        {
            float x = Math.Clamp(mouse.X, trackGutter + 114, timelineW - 114);
            Box(x - 111, 41, 222, 15, ink, .98f, 3);
            Label((d.Resize ? "时长   " + DragDuration(d.Length, d.Grid.At(d.Time).Beat) : "起点   " + DragAt(d.Time, d.Grid)), x, 48, 13, cyan, true, true);
        }
    }

    readonly HashSet<int> visibleSelection = [];

    void UpdateDesignHighlight()
    {
        visibleSelection.Clear();
        if (designDrag is { } d)
        {
            visibleSelection.Add(d.Current.Position);
            foreach (var t in d.Moved) visibleSelection.Add(t.Position);
        }
        else foreach (var t in designSelection) visibleSelection.Add(t.Position);
    }

    void DrawDesignRow(DesignRow row, float y)
    {
        var clips = row.Clips;
        int i = row.FirstVisible(Ms(trackGutter - 78));
        while (i < clips.Length)
        {
            float x = Tx(clips[i].Start);
            if (x >= timelineW) break;
            int start = i++;
            // 像素过近的起点合画一个标记，每个源事件仍有独立的命中范围和真实尾点。
            while (i < clips.Length && Tx(clips[i].Start) < Math.Min(x + 6, timelineW)) i++;
            float cut = i == clips.Length ? timelineW : Math.Min(timelineW, Tx(clips[i].Start) - 2);
            int before = designHits.Count;
            ClipHit front = default;
            float right = trackGutter;
            for (int k = start; k < i; k++)
            {
                var clip = clips[k];
                float head = Tx(clip.Start), end = Tx(clip.End);
                float left = Math.Max(trackGutter, head);
                float last = Math.Min(timelineW, clip.Length > .001 ? Math.Max(end, head + 9)
                    : Math.Max(head + 6, Math.Min(cut, head + 78)));
                if (last <= left + 1) continue;
                var hit = new ClipHit(clip, left, last, y, clip.Resizable && end <= timelineW + .5f && last - left > 4);
                designHits.Add(hit);
                if (front.Clip == null || visibleSelection.Contains(clip.Token.Position))
                    front = hit;
                right = Math.Max(right, last);
            }
            if (front.Clip == null) continue;
            int count = designHits.Count - before;
            float origin = designHits[before].Left;
            float width = right - origin;
            string color = EventColour(front.Clip.Token);
            bool active = visibleSelection.Contains(front.Clip.Token.Position);
            if (active) designOutlines.Add(front);
            bool hot = Over(origin, y - 11, width, 22);
            Box(origin, y - 10, width, 20, color, active ? .55f : hot ? .43f : front.Clip.Length > .001 ? .27f : .17f, 3);
            if (front.Clip.PairedSpan && front.Clip.FadeInLength > .001)
            {
                float fadeEnd = Math.Min(right, Tx(front.Clip.Start + front.Clip.FadeInLength));
                if (fadeEnd > origin + 2)
                    Box(origin, y - 10, fadeEnd - origin, 20, color, .42f, 3);
            }
            if (x >= trackGutter)
                Box(origin, y - 9, Math.Min(3, width), 18, color, 1, 1);

            float labelSpace = cut - origin - 8;
            if (labelSpace > 16)
            {
                float labelX = origin + 7;
                if (count > 1)
                {
                    string number = "×" + count;
                    float badge = Math.Min(labelSpace, 10 + 8 * number.Length);
                    Box(labelX - 2, y - 8, badge, 16, ink, .92f, 4);
                    Label(number, labelX - 2 + badge / 2, y, 13, color, true, true, badge - 3);
                    labelX += badge + 2;
                    labelSpace -= badge + 2;
                }
                if (labelSpace > 20)
                {
                    string caption = AlphaWorkbench.NameOf(front.Clip.Token.Name);
                    if (count == 1 && front.Clip.Caption.Length > 0) caption += "  ·  " + front.Clip.Caption;
                    int max = Math.Max(1, (int)(labelSpace / 13));
                    if (caption.Length > max) caption = caption[..Math.Max(1, max - 1)] + "…";
                    Label(caption, labelX, y, 14, bright, true, false, labelSpace);
                }
            }
            if (front.EndsHere)
                Box(front.Right - 5, y - 7, 3, 14, color, 1, 1);
        }
    }

    // 每个像素簇只描一次选区，悬停候选的真实起止最后绘制。
    void DrawOutline(ClipHit hit, string tint)
    {
        float y = hit.Y;
        Box(hit.Left, y - 10, hit.Right - hit.Left, 2, tint);
        Box(hit.Left, y + 8, hit.Right - hit.Left, 2, tint);
        Box(hit.Left, y - 9, 2, 18, tint);
        Box(hit.Right - 2, y - 9, 2, 18, tint);
        if (hit.EndsHere) Box(hit.Right - 6, y - 6, 2, 12, tint);
    }

    sealed class DesignDrag(AlphaClip clip, bool resize, Vector2 origin, string source, Chart map, Chart grid)
    {
        public readonly AlphaClip Clip = clip;
        public readonly bool Resize = resize;
        public readonly Vector2 Origin = origin;
        public readonly string Source = source;
        public readonly Chart Map = map, Grid = grid;
        public double Time = clip.Start, Length = clip.Length;
        public AlphaToken Current = clip.Token;
        public AlphaToken? ClickTarget;
        public string? Preview;
        public AlphaCoordinate? Coordinate;
        public string? LastPlacement;
        public bool Changed;
        public AlphaToken[] Selected = [], Members = [];
        public HashSet<AlphaToken> Moved = [];
        public string? Error;
    }

    DesignDrag? designDrag;

    bool StartDesignDrag(Vector2 p)
    {
        if (page != 3 || full || p.Y < NoteTracks.Top || p.Y >= NoteTracks.Bottom) return false;
        var hit = DesignHitAt(p);
        if (hit.Clip == null) return false;
        if (Playing) Toggle();
        if (ShiftDown)
        {
            var next = designPicks.FirstOrDefault(h => !visibleSelection.Contains(h.Clip.Token.Position));
            InspectDesign((next.Clip ?? hit.Clip).Token, true);
            return true;
        }
        bool resize = hit.EndsHere && p.X >= hit.Right - Math.Min(11, (hit.Right - hit.Left) * .45f);
        designDrag = new(hit.Clip, resize, p, alphaDesk?.PreviewBody ?? body, chart, AlphaEditing.Stream(chart, hit.Clip.Token.Stream));
        if (designPicks.Count > 1 && designSelection.Count == 1 && designSelection[0] == hit.Clip.Token)
            designDrag.ClickTarget = designPicks[(designPicks.IndexOf(hit) + 1) % designPicks.Count].Clip.Token;
        if (!resize && designSelection.Count > 1 && visibleSelection.Contains(hit.Clip.Token.Position))
        {
            designDrag.Selected = designSelection.ToArray();
            designDrag.Members = WithMediaEnds(designSelection);
        }
        return true;
    }

    void MoveDesign(Vector2 p)
    {
        if (designDrag is not { } d) return;
        if (!d.Changed && (draggingGizmo != null || d.Coordinate != null ? (p - d.Origin).Length : Math.Abs(p.X - d.Origin.X)) < 4) return;
        if (draggingGizmo is { } gizmo)
        {
            d.Changed = true;
            string? raw = ApplyGizmoDrag(gizmo, p);
            if (raw == null || raw == d.LastPlacement) return;
            d.LastPlacement = raw;
            PreviewDesignMove(d, d.Time, d.Length, raw);
            return;
        }
        if (d.Coordinate is { } coord)
        {
            d.Changed = true;
            string raw = Translate(coord, p - d.Origin);
            if (raw == d.LastPlacement) return;
            d.LastPlacement = raw;
            PreviewDesignMove(d, d.Time, d.Length, raw);
            return;
        }
        d.Changed = true;
        double delta = (p.X - d.Origin.X) * zoom / trackWidth;
        double t = Math.Clamp(d.Clip.Start + delta, Math.Min(d.Grid.Cells.FirstOrDefault()?.Time ?? 0, Duration), Duration);
        double time = d.Resize ? d.Clip.Start : Math.Clamp(d.Grid.At(t).Snap(t, divisor),
            Math.Min(Duration, d.Grid.Cells.FirstOrDefault()?.Time ?? 0), Duration);
        if (d.Members.Length > 0)
        {
            double from = d.Members.Max(e => (AlphaEditing.Stream(d.Map, e.Stream).Cells.FirstOrDefault()?.Time ?? 0) - e.Time);
            double to = Math.Max(0, Duration - d.Members.Max(e => e.Time));
            time = d.Clip.Start + Math.Clamp(time - d.Clip.Start, Math.Min(from, 0), to);
        }
        double length = d.Resize ? d.Clip.SnapLength(d.Clip.Length + delta, divisor) : d.Clip.Length;
        if (Math.Abs(d.Time - time) < .001 && Math.Abs(d.Length - length) < .001) return;
        d.Time = time;
        d.Length = length;
        PreviewDesignMove(d, time, length);
    }

    void PreviewDesignMove(DesignDrag d, double time, double length, string? placement = null)
    {
        d.Preview = null;
        try
        {
            double first = (double)doc.FirstMilliseconds(doc.Level);
            double delta = time - d.Clip.Start;
            string text = d.Members.Length > 0 ? AlphaEditing.EditEvents(d.Source, d.Map, first, d.Members, delta) :
                placement == null ? d.Clip.Write(d.Source, d.Map, first, time, length, divisor, d.Resize)
                : AlphaEditing.Write(d.Source, d.Map, time, d.Clip.Token.Stream, placement, d.Clip.Token);
            var next = new Codec().Parse(text, first);
            if (next.Errors.Count > 0) throw new FormatException(next.Errors[0].Message);
            var token = d.Clip.Token;
            string expected = placement ?? (d.Resize && !d.Clip.MediaOn && !d.Clip.PairedSpan ? d.Clip.Resize(length, divisor) : token.Raw);
            d.Current = next.Alpha?.Tokens.FirstOrDefault(t => t.Raw == expected && t.Stream == token.Stream && Math.Abs(t.Time - time) < .01)
                ?? throw new FormatException("目标位置无法放置事件");
            d.Moved = next.Alpha!.Tokens.Where(t => d.Selected.Any(e => e.Raw == t.Raw && t.Stream == e.Stream &&
                Math.Abs(t.Time - e.Time - delta) < .001)).ToHashSet();
            UpdateDesignHighlight();
            d.Preview = text;
            d.Error = null;
            UseChart(next);
        }
        catch (FormatException ex)
        {
            d.Error = ex.Message;
        }
    }

    void EndDesignDrag(bool cancel = false)
    {
        if (designDrag is not { } d) return;
        designDrag = null;
        draggingGizmo = null;
        UpdateDesignHighlight();
        if (!ReferenceEquals(d.Map, chart)) UseChart(d.Map);
        if (cancel) return;
        if (d.Error != null) { Msg(d.Error); return; }
        if (!d.Changed)
        {
            if (alphaDesk == null) InspectDesign(d.ClickTarget ?? d.Clip.Token);
            else if (d.Coordinate == null) Seek(d.Clip.Start);
            return;
        }
        if (d.Preview == null || d.Source == d.Preview) return;
        if (body == d.Source)
        {
            if (d.Selected.Length > 0)
                CommitDesign(d.Preview, d.Selected.Select(t => (t.Raw, t.Time + d.Time - d.Clip.Start, t.Stream)));
            else CommitDesign(d.Preview, [(d.Current.Raw, d.Current.Time, d.Current.Stream)]);
        }
    }

    sealed partial class AlphaWorkbench
    {
        public static int GroupOf(string name) => items.FirstOrDefault(e => e.Name == name)?.Group ?? 1;
#if !WEB
        public string? PreviewBody => preview;
        public bool Matches(AlphaClip clip) => !isNote && preview != null && clip.Token.Stream == stream &&
            clip.Token.Raw == raw && Math.Abs(clip.Start - time) < .001;
#endif

    }
}
