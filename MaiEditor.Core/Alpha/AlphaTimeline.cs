using MajdataCore;
using MajdataEdit;

namespace MaiEditor;

// 编辑器对外使用毫秒。移植的数值轨道与几何计算沿用上一层协议的秒和 4.8 半径。
public sealed record AlphaToken(int Position, string Raw, double Time, int Stream, string Name,
    AlphaCommandDescriptor? Command = null, EditorDirective Directive = default)
{
    public int End => Position + Raw.Length;
}

public sealed partial class AlphaTimeline
{
    public List<AlphaToken> Tokens { get; } = [];
    public AlphaToken[][] Markers { get; private set; } = [];
    public AlphaToken[] Sections { get; private set; } = [];
    public AlphaToken[] Meters { get; private set; } = [];
    public AlphaToken[] Streams { get; private set; } = [];
    // 各流最后一格之后的插入点，位于行尾注释和结束标记之前。空流也有自己的写入边界。
    public Dictionary<int, Cell> Continuations { get; } = [];
    public List<Cell> OverlayCells { get; } = [];
    public List<Tempo> OverlayTempos { get; } = [];
    public double? ClipStart { get; set; }
    public double? ClipEnd { get; set; }
    public double End { get; private set; }
    public List<SvPoint> Scroll { get; } = [];
    public List<SpeedChange> Speeds { get; } = [];
    public List<SpawnChange> Spawns { get; } = [];
    public List<SpawnModeChange> SpawnModes { get; } = [];
    public List<BounceChange> Bounces { get; } = [];
    public List<DestroyChange> Destinations { get; } = [];
    public List<FakeChange> Fakes { get; } = [];
    public List<ColorChange> Colors { get; } = [];
    public List<SizeChange> Sizes { get; } = [];
    public List<AlphaChange> Opacities { get; } = [];
    public List<AngleChange> Angles { get; } = [];
    public List<DisplayChange> Displays { get; } = [];
    public List<SubtitleChange> Captions { get; } = [];
    public List<EffectChange> Effects { get; } = [];
    public AlphaMedia? Clips { get; private set; }
    public List<MediaChange> Media { get; } = [];

    public AlphaToken? TokenAt(int position) =>
        Tokens.LastOrDefault(t => t.Position <= position && position < t.End);

    // 不打乱同一时间点上的原文顺序，独立流也可以在主流之前写入将来的指令。
    public void Finish(double first)
    {
        Markers = Tokens.GroupBy(t => t.Time).OrderBy(g => g.Key).Select(g => g.ToArray()).ToArray();
        Streams = Tokens.Where(t => t.Name == "叠加流").ToArray();
        Sections = Tokens.Where(t => t.Stream == 0 && t.Directive.kind is EditorDirectiveKind.SectionColor or EditorDirectiveKind.SectionReset).ToArray();
        Meters = Tokens.Where(t => t.Stream == 0 && t.Directive.kind == EditorDirectiveKind.Meter).ToArray();
        SortByTime(Scroll, x => x.time);
        SortByTime(Speeds, x => x.time);
        SortByTime(Spawns, x => x.time);
        SortByTime(SpawnModes, x => x.time);
        SortByTime(Bounces, x => x.time);
        SortByTime(Destinations, x => x.time);
        SortByTime(Fakes, x => x.time);
        SortByTime(Colors, x => x.time);
        SortByTime(Sizes, x => x.time);
        SortByTime(Opacities, x => x.time);
        SortByTime(Angles, x => x.time);
        SortByTime(Displays, x => x.time);
        SortByTime(Captions, x => x.time);
        SortByTime(Effects, x => x.time);
        SortByTime(Media, x => x.time);
        Clips = Media.Count == 0 ? null : new AlphaMedia(Media);
        End = new[]
        {
            ClipEnd ?? first, Tokens.Select(t => t.Time).DefaultIfEmpty(first).Max(),
            OverlayCells.Select(c => c.Time).DefaultIfEmpty(first).Max(),
            Displays.Select(x => (x.time + x.duration) * 1000).DefaultIfEmpty(first).Max(),
            Captions.Select(x => (x.time + Math.Max(0, x.duration)) * 1000).DefaultIfEmpty(first).Max(),
            Effects.Select(x => (x.time + Math.Max(x.duration, x.transition)) * 1000).DefaultIfEmpty(first).Max(),
            Media.Select(x => (x.time + Math.Max(x.duration, x.transition)) * 1000).DefaultIfEmpty(first).Max()
        }.Max();
    }

    static void SortByTime<T>(List<T> list, Func<T, double> key)
    {
        if (list.Count < 2) return;
        var sorted = list.OrderBy(key).ToArray();
        list.Clear();
        list.AddRange(sorted);
    }
}
