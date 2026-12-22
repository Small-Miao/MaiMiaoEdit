using System.Text.Json.Serialization;

namespace MaiEditor;

// 伴随工程文件（maidata.mme）的语义中间表示。
// 仅按难度按需启用；保存时编译为 100% 标准 Simai Alpha 正文写入 maidata.txt。
public sealed class AlphaProject
{
    public const int CurrentSchemaVersion = 1;
    public const string Extension = ".mme";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string Generator { get; set; } = "MaiEditor";
    public string TargetSpec { get; set; } = "MajdataViewAlpha-0.6.2";
    public AlphaCompileOptions CompileOptions { get; set; } = new();
    public List<AlphaMacroPreset> Presets { get; set; } = [];
    public Dictionary<int, AlphaDifficultyProject> Difficulties { get; set; } = [];

    public AlphaDifficultyProject? ForLevel(int level) =>
        Difficulties.TryGetValue(level, out var diff) ? diff : null;

    public AlphaDifficultyProject GetOrCreate(int level)
    {
        if (!Difficulties.TryGetValue(level, out var diff))
            Difficulties[level] = diff = new();
        return diff;
    }

    public AlphaProject Clone() =>
        CompanionStore.Deserialize(CompanionStore.Serialize(this));
}

public sealed class AlphaCompileOptions
{
    public bool PackStreams { get; set; } = true;
    public bool TypeLiftNoise { get; set; } = true;
    public bool TypeLiftSingleType { get; set; }
    public bool MergeGlobalOnlyToMain { get; set; } = true;
    public bool MergeSameState { get; set; } = true;
    public bool VerifyEquivalence { get; set; } = true;
}

public sealed class AlphaDifficultyProject
{
    public string CompiledSha256 { get; set; } = "";
    public double FirstMs { get; set; }
    public List<AlphaTempoPoint> BaseTempos { get; set; } = [];
    public List<AlphaLayer> Layers { get; set; } = [];
    public List<AlphaSpanClip> Clips { get; set; } = [];
    public List<AlphaAutomationCurve> Automations { get; set; } = [];
    public List<AlphaPatternBlock> Patterns { get; set; } = [];
    public List<AlphaDirectiveItem> Directives { get; set; } = [];
}

public sealed class AlphaTempoPoint
{
    public double TimeMs { get; set; }
    public double Bpm { get; set; } = 120;
    public string? Meter { get; set; }
}

public sealed class AlphaDirectiveItem
{
    public double TimeMs { get; set; }
    public string Raw { get; set; } = "";
}

public sealed class AlphaLayer
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "主谱";
    public string Group { get; set; } = "";
    // "main" 或 "overlay"
    public string Role { get; set; } = "overlay";
    public string Color { get; set; } = "66FFCC";
    public bool Visible { get; set; } = true;
    public bool Solo { get; set; }
    public bool Locked { get; set; }
    public bool SyncBpm { get; set; } = true;
    public double StartMs { get; set; }
    public string Division { get; set; } = "8";
    public string? TypeHint { get; set; }
    public int? SourceStreamIndex { get; set; }
    public List<AlphaTempoPoint> Tempos { get; set; } = [];
    public List<AlphaLayerCommand> Commands { get; set; } = [];
    public List<AlphaLayerNote> Notes { get; set; } = [];

    [JsonIgnore]
    public bool IsMain => string.Equals(Role, "main", StringComparison.OrdinalIgnoreCase);
}

public sealed class AlphaLayerNote
{
    public string Id { get; set; } = "";
    public double TimeMs { get; set; }
    public double Bpm { get; set; } = 120;
    public string Raw { get; set; } = "";
    public AlphaNoteOverrides? Overrides { get; set; }
}

public sealed class AlphaNoteOverrides
{
    public string? Color { get; set; }
    public float? Alpha { get; set; }
    public string? Size { get; set; }
    public float? Angle { get; set; }
    public float? Hs { get; set; }
    public float? Sv { get; set; }
    public float? Spawn { get; set; }
    public float? Destroy { get; set; }
    public string? Bounce { get; set; }
    public bool? Fake { get; set; }
    public bool Live { get; set; }

    [JsonIgnore]
    public bool HasAny =>
        !string.IsNullOrWhiteSpace(Color) || Alpha.HasValue || !string.IsNullOrWhiteSpace(Size) ||
        Angle.HasValue || Hs.HasValue || Sv.HasValue || Spawn.HasValue || Destroy.HasValue ||
        !string.IsNullOrWhiteSpace(Bounce) || Fake.HasValue;
}

public sealed class AlphaLayerCommand
{
    public double TimeMs { get; set; }
    public double Bpm { get; set; } = 120;
    public string Raw { get; set; } = "";
}

// 统一的配对状态区间：True/False 滤镜与显示、值/NULL 物件样式、AUDIO/PVOVERLAY 媒体、TEXT 字幕。
public sealed class AlphaSpanClip
{
    public string Id { get; set; } = "";
    public string Command { get; set; } = "";
    // "Span"（起止配对）、"Instant"（单次脉冲）、"Step"（单点切换）
    public string Mode { get; set; } = "Step";
    public string LayerId { get; set; } = "layer_main";
    public double StartMs { get; set; }
    public double? EndMs { get; set; }
    public double StartBpm { get; set; } = 120;
    public double EndBpm { get; set; } = 120;
    public string? FadeIn { get; set; }
    public string? FadeOut { get; set; }
    public string OnRaw { get; set; } = "";
    public string? OffRaw { get; set; }
}

public sealed class AlphaAutomationCurve
{
    public string Id { get; set; } = "";
    public string LayerId { get; set; } = "layer_main";
    public string Command { get; set; } = "SV";
    public string Target { get; set; } = "";
    public bool Live { get; set; }
    public List<AlphaCurvePoint> Points { get; set; } = [];
}

public sealed class AlphaCurvePoint
{
    public double TimeMs { get; set; }
    public double Bpm { get; set; } = 120;
    // 标量用数值字符串，COLOR 用 RRGGBB，SIZE 可用 "(x,y)"，重置用 "NULL"。
    public string Value { get; set; } = "1";
    // "step" 表示阶跃，其余对应 NoteValueTransition.Functions（linear/easeout/expoout/...）。
    public string Easing { get; set; } = "step";
    public float Power { get; set; } = 2f;
}

public sealed class AlphaPatternBlock
{
    public string Id { get; set; } = "";
    public string LayerId { get; set; } = "layer_main";
    // "Repeat" 或 "NoiseRing"
    public string Kind { get; set; } = "Repeat";
    public double StartMs { get; set; }
    public double Bpm { get; set; } = 120;
    public string StepBeat { get; set; } = "16:1";
    public int Count { get; set; } = 8;
    public int RotateStep { get; set; } = 1;
    public string TemplateRaw { get; set; } = "XD1[16:1]/XE1[16:1]";
}

public sealed class AlphaMacroPreset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "演出";
    public List<AlphaMacroEvent> Events { get; set; } = [];

    public static IReadOnlyList<AlphaMacroPreset> BuiltIns { get; } =
    [
        new()
        {
            Id = "builtin_drop_hit", Name = "重拍冲击", Category = "镜头",
            Events =
            [
                new() { OffsetMs = 0, Raw = "<ZOOM*(Instant,1.12,8:1)>" },
                new() { OffsetMs = 0, Raw = "<BLOOM*(Instant,1.1,8:1)>" },
                new() { OffsetMs = 0, Raw = "<SHAKE*(Instant,0.55,18,8:1)>" },
                new() { OffsetMs = 0, Raw = "<FLASH*(Instant,0.35,16:1)>" }
            ]
        },
        new()
        {
            Id = "builtin_cam_breath", Name = "镜头呼吸", Category = "镜头",
            Events =
            [
                new() { OffsetMs = 0, Raw = "<ZOOM*(True,1.08,4:1)>" },
                new() { OffsetMs = 0, Raw = "<ROTATE*(True,8,4:1,False)>" },
                new() { OffsetMs = 500, Raw = "<ZOOM*(False,4:1)>" },
                new() { OffsetMs = 500, Raw = "<ROTATE*(False,4:1)>" }
            ]
        },
        new()
        {
            Id = "builtin_glitch_cut", Name = "故障闪切", Category = "滤镜",
            Events =
            [
                new() { OffsetMs = 0, Raw = "<GLITCH*(Instant,0.9,8:1)>" },
                new() { OffsetMs = 0, Raw = "<NEON*(Instant,0.8,8:1)>" },
                new() { OffsetMs = 0, Raw = "<SPLIT*(Instant,0.35,16:1)>" }
            ]
        },
        new()
        {
            Id = "builtin_bw_freeze", Name = "黑白定格", Category = "调色",
            Events =
            [
                new() { OffsetMs = 0, Raw = "<SATURATION*(True,0,8:1)>" },
                new() { OffsetMs = 0, Raw = "<VIGNETTE*(True,0.65,8:1,True)>" }
            ]
        },
        new()
        {
            Id = "builtin_shatter_cut", Name = "碎屏转场", Category = "滤镜",
            Events =
            [
                new() { OffsetMs = 0, Raw = "<SHATTER*(True,0.45)>" },
                new() { OffsetMs = 0, Raw = "<FLASH*(Instant,0.5,8:1)>" },
                new() { OffsetMs = 500, Raw = "<SHATTER*(False)>" }
            ]
        },
        new()
        {
            Id = "builtin_cam_reset", Name = "镜头平滑复位", Category = "镜头",
            Events =
            [
                new() { OffsetMs = 0, Raw = "<MOVE*(False,4:1)>" },
                new() { OffsetMs = 0, Raw = "<ROTATE*(False,4:1)>" },
                new() { OffsetMs = 0, Raw = "<ZOOM*(False,4:1)>" },
                new() { OffsetMs = 0, Raw = "<FLIP*(False)>" },
                new() { OffsetMs = 0, Raw = "<SHAKE*(False)>" }
            ]
        }
    ];
}

public sealed class AlphaMacroEvent
{
    public double OffsetMs { get; set; }
    public string Raw { get; set; } = "";
}
