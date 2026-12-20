using MajdataCore;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    // Design 保留波形、拍格、时间标尺。只画效果自身的轨道，空谱显示常用轨道入口。
    const int designRows = 6, designHeight = (NoteTracks.Bottom - NoteTracks.Top) / designRows;
    int trackGutter => page == 3 ? 112 : NoteTracks.Gutter;
    sealed record DesignRow(string Name, string Colour, string Type, AlphaClip[] Clips);
    readonly record struct ClipHit(AlphaClip Clip, float Left, float Right, float Y, bool EndsHere);
    readonly List<ClipHit> designHits = [];
    DesignRow[] designRowsCache = [];
    AlphaTimeline? designMap;
    int designOffset;
    bool designReady;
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
        captionClips.Clear();
        if (designMap != null)
            foreach (var (caption, clip) in designMap.Captions.Zip(clips.Where(c => c.Token.Name == "TEXT")))
                captionClips[caption] = clip;
        moveClips = clips.Where(c => c.Token.Name == "MOVE").ToArray();
        foreach (var group in clips.OrderBy(RowOrder).GroupBy(c => c.Key))
        {
            // 同一轨上覆盖的片段分行，始终可以独立命中。媒体终点保留成可点击的关闭事件。
            var parallel = new List<List<AlphaClip>>();
            foreach (var clip in group)
            {
                var free = parallel.FirstOrDefault(row => row[^1].Start + .001 < clip.Start && row[^1].End <= clip.Start + .001);
                if (free == null) parallel.Add(free = []);
                free.Add(clip);
            }
            foreach (var row in parallel)
            {
                var c = row[0];
                string name = AlphaWorkbench.NameOf(c.Token.Name);
                if (c.Target.Length > 0 && c.Target != "0") name += " " + c.Target;
                if (c.Token.Stream > 0) name += " ·" + c.Token.Stream;
                rows.Add(new(name, EventColour(c.Token), c.Token.Name, row.ToArray()));
            }
        }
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
        bool more = designRowsCache.Length > designRows;
        if (!more) Label("事件", 12, 48, 12, muted, true);
        else
        {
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
        for (int r = 0; r < designRows && r + designOffset < designRowsCache.Length; r++)
        {
            var row = designRowsCache[r + designOffset];
            float y = NoteTracks.Top + r * designHeight + designHeight / 2f;
            for (int i = 0; i < row.Clips.Length; i++)
            {
                var clip = row.Clips[i];
                float start = Tx(clip.Start);
                if (start >= timelineW) break;
                float end = Tx(clip.End);
                float cut = i == row.Clips.Length - 1 ? timelineW : Math.Min(timelineW, Tx(row.Clips[i + 1].Start) - 2);
                float left = Math.Max(trackGutter, start);
                float right = Math.Min(cut, clip.Length > .001 ? Math.Max(end, start + 9) : start + 78);
                if (right <= left + 1) continue;
                float width = right - left;
                bool hot = Over(left, y - 11, width, 22);
                bool active = designSelection.Contains(clip.Token) || designDrag?.Current == clip.Token ||
                    designDrag?.Moved.Contains(clip.Token) == true;
                string color = row.Colour;
                Box(left, y - 10, width, 20, ink, 1, 4);
                Box(left, y - 10, width, 20, color, active ? .84f : hot ? .47f : clip.Length > .001 ? .31f : .16f, 4);
                if (start >= trackGutter) Box(left, y - 9, Math.Min(3, width), 18, color, 1, 1);
                string caption = AlphaWorkbench.NameOf(clip.Token.Name);
                if (clip.Caption.Length > 0) caption += "  ·  " + clip.Caption;
                float nameWidth = Math.Min(cut - left - 8, width - 16);
                float nameX = left + 8;
                bool outside = nameWidth < Math.Min(caption.Length, 6) * 14 && cut - right > 46;
                if (outside)
                {
                    nameX = right + 5;
                    nameWidth = cut - nameX - 4;
                }
                if (nameWidth > 18)
                {
                    int max = Math.Max(1, (int)(nameWidth / 13));
                    if (caption.Length > max) caption = caption[..Math.Max(1, max - 1)] + "…";
                    Label(caption, nameX, y, 14, outside ? color : active ? ink : bright, true, false, nameWidth);
                }
                bool handle = clip.Resizable && end <= timelineW + .5f && width > 4;
                if (handle)
                {
                    Box(right - 5, y - 7, 3, 14, active ? ink : color, 1, 1);
                    if (hot && mouse.X >= right - 10) Box(right - 9, y - 7, 2, 14, bright);
                }
                designHits.Add(new(clip, left, right, y, handle));
            }
        }
        if (drag == "event-range")
            Box(Math.Min(down.X, mouse.X), Math.Min(down.Y, mouse.Y), Math.Abs(down.X - mouse.X), Math.Abs(down.Y - mouse.Y), cyan, .22f);
        if (designDrag is { Changed: true, Coordinate: null } d)
        {
            float x = Math.Clamp(mouse.X, trackGutter + 114, timelineW - 114);
            Box(x - 111, 41, 222, 15, ink, .98f, 3);
            Label((d.Resize ? "时长   " + DragDuration(d.Length, d.Grid.At(d.Time).Beat) : "起点   " + DragAt(d.Time, d.Grid)), x, 48, 13, cyan, true, true);
        }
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
        public string? Preview;
        public AlphaCoordinate? Coordinate;
        public string? LastPlacement;
        public bool Changed;
        public AlphaToken[] Selected = [], Members = [];
        public HashSet<AlphaToken> Moved = [];
        public string? Error;
    }

    DesignDrag? designDrag;

    ClipHit DesignHitAt(Vector2 p) => designHits.LastOrDefault(h => p.X >= h.Left && p.X <= h.Right + 1 &&
            Math.Abs(p.Y - h.Y) < designHeight / 2f && (alphaDesk == null || alphaDesk.Matches(h.Clip)));

    bool StartDesignDrag(Vector2 p)
    {
        if (page != 3 || full || p.Y < NoteTracks.Top || p.Y >= NoteTracks.Bottom) return false;
        var hit = DesignHitAt(p);
        if (hit.Clip == null) return false;
        if (Playing) Toggle();
        if (ShiftDown)
        {
            InspectDesign(hit.Clip.Token, true);
            return true;
        }
        bool resize = hit.EndsHere && p.X >= hit.Right - Math.Min(11, (hit.Right - hit.Left) * .45f);
        designDrag = new(hit.Clip, resize, p, alphaDesk?.PreviewBody ?? body, chart, AlphaEditing.Stream(chart, hit.Clip.Token.Stream));
        if (!resize && designSelection.Count > 1 && designSelection.Contains(hit.Clip.Token))
        {
            designDrag.Selected = designSelection.ToArray();
            designDrag.Members = WithMediaEnds(designSelection);
        }
        return true;
    }

    void MoveDesign(Vector2 p)
    {
        if (designDrag is not { } d) return;
        if (!d.Changed && (d.Coordinate != null ? (p - d.Origin).Length : Math.Abs(p.X - d.Origin.X)) < 4) return;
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
            string expected = placement ?? (d.Resize && !d.Clip.MediaOn ? d.Clip.Resize(length, divisor) : token.Raw);
            d.Current = next.Alpha?.Tokens.FirstOrDefault(t => t.Raw == expected && t.Stream == token.Stream && Math.Abs(t.Time - time) < .01)
                ?? throw new FormatException("目标位置无法放置事件");
            d.Moved = next.Alpha!.Tokens.Where(t => d.Selected.Any(e => e.Raw == t.Raw && t.Stream == e.Stream &&
                Math.Abs(t.Time - e.Time - delta) < .001)).ToHashSet();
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
        if (!ReferenceEquals(d.Map, chart)) UseChart(d.Map);
        if (cancel) return;
        if (d.Error != null) { Msg(d.Error); return; }
        if (!d.Changed)
        {
            if (alphaDesk == null) InspectDesign(d.Clip.Token);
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
        public string? PreviewBody => preview;
        public bool Matches(AlphaClip clip) => !isNote && preview != null && clip.Token.Stream == stream &&
            clip.Token.Raw == raw && Math.Abs(clip.Start - time) < .001;

    }
}
