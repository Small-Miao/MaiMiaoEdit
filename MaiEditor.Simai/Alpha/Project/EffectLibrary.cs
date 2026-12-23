using System.Text.Json;
using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 演出宏仅保存数据。每个指令在写入事件表前都通过标准语法检查。
public static class EffectLibrary
{
    public static readonly EffectPreset[] BuiltIn =
    [
        new("impact","重拍冲击",[
            new(0,"<ZOOM*(True,1.10,32:1)>"),new(0,"<BLOOM*(True,0.75,32:1)>"),
            new(.25,"<ZOOM*(False,8:1)>"),new(.5,"<BLOOM*(False,8:1)>")]),
        new("breath","镜头呼吸",[
            new(0,"<ZOOM*(True,1.055,2:1)>"),new(2,"<ZOOM*(False,2:1)>")]),
        new("glitch","故障闪切",[
            new(0,"<GLITCH*(True,0.55)>"),new(0,"<SPLIT*(True,0.28)>"),
            new(.25,"<SPLIT*(False)>"),new(.5,"<GLITCH*(False)>")]),
        new("still","黑白定格",[
            new(0,"<SATURATION*(True,0,16:1)>"),new(0,"<POSTERIZE*(True,0.35)>"),
            new(1,"<SATURATION*(False,8:1)>"),new(1,"<POSTERIZE*(False)>")]),
        new("shatter","碎屏转场",[
            new(0,"<SHATTER*(True,0.95,4:1)>"),new(.75,"<FLASH*(True,0.45,16:1)>"),
            new(1,"<SHATTER*(False)>"),new(1,"<FLASH*(False,8:1)>")]),
        new("cameraReset","全镜头平滑复位",[
            new(0,"<MOVE*(False,4:1)>"),new(0,"<ZOOM*(False,4:1)>"),new(0,"<ROTATE*(False,4:1)>"),
            new(0,"<FLIP*(False)>"),new(0,"<SHAKE*(False,4:1)>")])
    ];

    public static string Store(EffectPreset[] presets)
    {
        CompanionStore.ValidatePresets(presets);
        return JsonSerializer.Serialize(presets,ProjectJson.Default.EffectPresetArray);
    }

    public static EffectPreset[] Load(string? json)
    {
        if (string.IsNullOrEmpty(json)) return [];
        try
        {
            var values = JsonSerializer.Deserialize(json,ProjectJson.Default.EffectPresetArray) ?? [];
            CompanionStore.ValidatePresets(values);
            return values;
        }
        catch (JsonException ex) { throw new FormatException("本机演出宏库损坏",ex); }
    }

    public static string Call(string id,double beat,double scale=1) =>
        $"@preset {id}(at={Chart.Number(beat)}b, scale={Chart.Number(scale)})";

    public static double Scale(AlphaPattern p)
    {
        int index = p.Raw.IndexOf('(');
        return Number(Options(Take(p.Raw,ref index,'(')).GetValueOrDefault("scale","1"));
    }

    public static string Event(string layer,double beat,string raw) =>
        $"@event \"{ProjectEditing.Name(layer)}\"(at={Chart.Number(beat)}b) {raw}";

    public static void CheckEditable(AlphaBuild build,AlphaPattern pattern)
    {
        var d = build.Difficulty;
        if (pattern.Source < 0 || pattern.Source+pattern.Length > d.Source.Length ||
            !d.Source.AsSpan(pattern.Source,pattern.Length).SequenceEqual(pattern.Raw))
            throw new FormatException("演出宏已更改，请重新选择");
        // 一个宏可能跨多个图层，即使只展开了其中一条轨道也要检查所有成员。
        if (build.Map.Entries.Any(e => e.Source.Kind == "preset" && e.Source.Start == pattern.Source &&
            d.Layers[e.Source.Layer].Locked)) throw new FormatException("请先解锁宏所在图层");
    }

    public static string Ungroup(AlphaBuild build,AlphaPattern pattern,double first)
    {
        CheckEditable(build,pattern);
        var d = build.Difficulty;
        var clock = new ProjectClock(build.Chart,first);
        List<string> result = [];
        foreach (var t in build.Chart.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent))
        {
            if (build.Map.ToSource(t.Position) is not { Source.Kind:"preset" } origin ||
                origin.Source.Start != pattern.Source) continue;
            result.Add(Event(d.Layers[origin.Source.Layer].Name,clock.Beat(t.Time),t.Raw));
        }
        if (result.Count==0) throw new FormatException("未找到宏对应的事件");
        return d.Source.Remove(pattern.Source,pattern.Length).Insert(pattern.Source,string.Join("\n",result));
    }

    public static string Retime(AlphaDifficulty d,AlphaPattern p,double beat,double scale) =>
        d.Source.Remove(p.Source,p.Length).Insert(p.Source,Call(p.Name,beat,scale));

    internal static string Stretch(string raw,double scale,double bpm)
    {
        if (Math.Abs(scale-1)<1e-9) return raw;
        foreach (var arg in AlphaArgument.Parse(raw).Where(a => a.Kind==AlphaValueKind.Duration).Reverse())
        {
            if (!AlphaCommandGrammar.TryParseDuration(arg.Value,(float)bpm,out float seconds)) continue;
            double length = seconds*1000d*scale;
            string duration = arg.Value.Contains(':') && length>.001
                ? AlphaClip.BeatValue(length,60000/bpm,192) : Chart.Number(length/1000);
            raw = arg.Replace(raw,duration);
        }
        return raw;
    }
}

internal sealed partial class AlphaPlus
{
    readonly List<Block> effects = [];
    int effectSize;

    void EmitEffect(Block block)
    {
        try
        {
            bool preset = block.Span.Kind == "preset";
            var args = Options(block.Options);
            if (!args.Remove("at",out var coordinate)) throw new FormatException("缺少事件位置 at");
            double start = clock.Beat(clock.Parse(coordinate));
            double scale = preset && args.Remove("scale",out var factor) ? Number(factor) : 1;
            if (scale is < .001 or > 1000 || args.Count>0) throw new FormatException("演出宏缩放或选项无效");
            PresetEvent[] members = preset
                ? (presets.FirstOrDefault(p => p.Id == block.Name) ?? EffectLibrary.BuiltIn.FirstOrDefault(p => p.Id == block.Name))
                    ?.Events ?? throw new FormatException("找不到演出宏 "+block.Name)
                : [new(0,block.Body,block.Name)];
            foreach (var member in members)
            {
                if (--budget<0 || (effectSize += member.Raw.Length)>8_000_000)
                    throw new FormatException("组合演出宏展开超限");
                int layer = member.LayerId switch
                {
                    "" or "主谱" => 0,
                    _ => logical.FindIndex(l => preset ? l.Id == member.LayerId : l.Name == member.LayerId)
                };
                if (layer<0) throw new FormatException("找不到演出图层 "+member.LayerId);
                double time = clock.Time(start+member.Beat*scale);
                double bpm = clock.Bpm(time);
                string raw = EffectLibrary.Stretch(member.Raw,scale,bpm);
                int star = raw.IndexOf('*');
                if (star<=1 || AlphaCommandBoundary.FindClose(raw,0) != raw.Length-1 ||
                    !AlphaCommandGrammar.TryFind(raw[1..star],out var cmd) || cmd == null ||
                    !AlphaCommandGrammar.TryValidate(raw[1..^1],(float)bpm,out _))
                    throw new FormatException("演出宏包含无效指令 "+raw[..Math.Min(raw.Length,64)]);
                events.Add(new(time,bpm,logical[layer].Streams[0],raw,block.Span with {Layer=layer},cmd.name,
                    cmd.category != AlphaCommandCategory.Note || cmd.kind == AlphaCommandKind.JudgeLine));
            }
        }
        catch (FormatException ex) { throw new AlphaSourceException(block.Span.Start,ex.Message); }
    }
}
