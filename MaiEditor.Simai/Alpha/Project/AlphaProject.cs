using System.Text.Json.Serialization;

namespace MaiEditor;

// 工程以当前难度为单位替换。未改动的难度、图层和源字符串由撤销记录共享。
public sealed record AlphaProject
{
    public int SchemaVersion { get; init; } = 1;
    public string Generator { get; init; } = "MaiEditor/" + typeof(AlphaProject).Assembly.GetName().Version?.ToString(3);
    public string TargetSpec { get; init; } = "MajdataViewAlpha-0.6.2";
    public CompileOptions CompileOptions { get; init; } = new();
    public EffectPreset[] Presets { get; init; } = [];
    public Dictionary<int, AlphaDifficulty> Difficulties { get; init; } = [];

    public AlphaProject WithLevel(int level, AlphaDifficulty difficulty) =>
        this with { Difficulties = new(Difficulties) { [level] = difficulty } };
}

public sealed record CompileOptions(bool PackStreams = true, bool TypeLiftNoise = true,
    bool TypeLiftSingleType = false, bool KeepGlobalLayerSeparate = false, bool VerifyEquivalence = true);

public sealed record EffectPreset(string Id, string Name, PresetEvent[] Events);
public sealed record PresetEvent(double Beat, string Raw, string LayerId = "");
public sealed record AlphaTempo(double Beat, double Bpm, string Meter);
public sealed record ProjectNote(string Id, double Beat, string Raw, int Source,
    Dictionary<string, string>? Overrides = null);
public sealed record ProjectClip(string Id, string LayerId, string Command, string Mode,
    double StartBeat, double EndBeat, string FadeIn, string FadeOut, string Raw, int Source, int StopSource = -1);
public sealed record CurveKey(double Beat, string Value, string Easing = "linear", float Power = 2);
public sealed record Automation(string Id, string LayerId, string Command, string Target,
    bool Live, CurveKey[] Points, int Source, int Length);
public sealed record AlphaPattern(string Name, int Source, int Length, string Raw, double Beat, double EndBeat);

public sealed record ProjectLayer
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Role { get; init; } = "overlay";
    public string Color { get; init; } = "66FFCC";
    public string Group { get; init; } = "";
    public string TypeHint { get; init; } = "";
    public bool SyncBpm { get; init; }
    public bool Visible { get; init; } = true;
    public bool Locked { get; init; }
    public bool Collapsed { get; init; }
    public Dictionary<string, string> Defaults { get; init; } = [];
    public ProjectNote[] Notes { get; init; } = [];
    public int[] Streams { get; init; } = [];
    public int Source { get; init; }
    public int Length { get; init; }
}

public sealed record AlphaDifficulty
{
    public string CompiledSha256 { get; init; } = "";
    public required string Source { get; init; }
    public string? PreviousSource { get; init; }
    public AlphaTempo[] BaseTempos { get; init; } = [];
    public ProjectLayer[] Layers { get; init; } = [];
    public ProjectClip[] Clips { get; init; } = [];
    public Automation[] Automations { get; init; } = [];
    [JsonIgnore] public MotionSource[] Motions { get; init; } = [];
    [JsonIgnore] public MotionInstance[] Instances { get; init; } = [];
    public AlphaPattern[] Patterns { get; init; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AlphaProject))]
[JsonSerializable(typeof(EffectPreset[]))]
internal partial class ProjectJson : JsonSerializerContext;

public sealed class AlphaSourceException(int position, string message) : FormatException(message)
{
    public int Position { get; } = Math.Max(0, position);
}

public readonly record struct SourceRange(int Start, int Length, int Layer = 0, string Kind = "")
{
    public int End => Start + Length;
    public bool Contains(int position) => position >= Start && position < End;
}

public readonly record struct SourceLink(SourceRange Source, int Start, int Length, int Stream, double Time)
{
    public int End => Start + Length;
}

public sealed class AlphaSourceMap
{
    readonly SourceLink[] standard;
    readonly SourceLink[] source;
    readonly int[] originalEnds, compiledEnds;
    public IReadOnlyList<SourceLink> Entries => standard;
    static int[] MaxEnds(SourceLink[] links, bool original)
    {
        int max = 0;
        var result = new int[links.Length];
        for (int i = 0; i < links.Length; i++)
            result[i] = max = Math.Max(max,original ? links[i].Source.End : links[i].End);
        return result;
    }
    internal AlphaSourceMap(IEnumerable<SourceLink> links)
    {
        standard = links.OrderBy(l => l.Start).ToArray();
        source = standard.OrderBy(l => l.Source.Start).ThenByDescending(l => l.Source.Length)
            .ThenBy(l => l.Source.Kind is "layer" or "reset" ? 0 : 1).ToArray();
        originalEnds = MaxEnds(source,true);
        compiledEnds = MaxEnds(standard,false);
    }

    public SourceLink? ToSource(int position) => Find(standard, position, false);
    public SourceLink? ToStandard(int position) => Find(source, position, true);
    // 宏与曲线的一段源码会展开多次。切换视图时优先保留原来点击的那一拍和指令。
    public SourceLink? Match(SourceLink origin, string spelling = "", string text = "")
    {
        int lo = 0, hi = source.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (source[mid].Source.Start < origin.Source.Start) lo = mid + 1;
            else hi = mid;
        }
        SourceLink? result = null;
        double best = double.PositiveInfinity;
        for (int i = lo; i < source.Length && source[i].Source.Start == origin.Source.Start; i++)
        {
            var next = source[i];
            if (next.Source.Layer != origin.Source.Layer) continue;
            double diff = Math.Abs(origin.Time - next.Time);
            if (diff < best) { best = diff; result = next; }
            if (diff < .001 && next.Source == origin.Source && (spelling.Length == 0 ||
                next.End <= text.Length && text.AsSpan(next.Start,next.Length).SequenceEqual(spelling))) return next;
        }
        return result ?? ToStandard(origin.Source.Start);
    }

    SourceLink? Find(SourceLink[] links, int position, bool original)
    {
        int lo = 0, hi = links.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if ((original ? links[mid].Source.Start : links[mid].Start) <= position) lo = mid + 1;
            else hi = mid;
        }
        var ends = original ? originalEnds : compiledEnds;
        while (--lo >= 0 && position < ends[lo])
        {
            var link = links[lo];
            if (original ? link.Source.Contains(position) : position < link.End) return link;
        }
        return null;
    }
}

public sealed record AlphaBuild(AlphaDifficulty Difficulty, string Text, Chart Chart, AlphaSourceMap Map,
    int[] Allocation, int OriginalStreams, bool Verified, string Notice = "")
{
    public IReadOnlyDictionary<string,SourceRange> SpritePaths { get; init; } = new Dictionary<string,SourceRange>();
    public IReadOnlyList<Note> OutputInReferenceOrder { get; init; } = [];
    public int PhysicalStreams => Chart.Alpha?.Streams.Length ?? 0;
    public int LayerOf(Note note) => Map.ToSource(note.Position)?.Source.Layer ?? note.Stream;
    public int LayerOf(AlphaToken token) => Map.ToSource(token.Position)?.Source.Layer ?? token.Stream;
    public string Summary => $"{Difficulty.Layers.Length} 个图层 · {PhysicalStreams} 条叠加流" + (Verified ? " · 已校验" : "");
}
