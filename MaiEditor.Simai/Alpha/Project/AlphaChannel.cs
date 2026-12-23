using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 保持其它定向参数的原文，包括嵌套的 SIZE 坐标与缓动幂次。
public sealed class AlphaChannel
{
    public string Command { get; }
    public string[] Targets { get; }
    public string[] Allowed { get; }
    public bool Live => Command is "COLORV" or "ALPHAV" or "SIZEV" or "ANGLEV";
    public bool HasLive => Live || Command is "COLOR" or "ALPHA" or "SIZE" or "ANGLE";
    public bool CanAnimate { get; }
    readonly string[] entries;

    public AlphaChannel(string raw)
    {
        int star=raw.IndexOf('*');
        if (star<=0 || !AlphaCommandGrammar.TryFind(raw[1..star],out var spec) || spec?.scalar==null)
            throw new FormatException("此指令没有单值通道");
        Command=spec.name;
        Allowed=spec.targets;
        CanAnimate=spec.scalar.allowsTransition;
        entries=Split(raw[(star+1)..^1]);
        Targets=entries.Select(e=>e.IndexOf('=')>0 ? e[..e.IndexOf('=')].Trim() : "").ToArray();
    }
    // 定向参数不一定全是过渡。按缓动字段之前最近的目标定位，不能使用缓动字段序号。
    public static int EntryOf(IEnumerable<AlphaArgument> arguments, AlphaArgument argument) =>
        Math.Max(0,arguments.Count(a => a.Label == "作用对象" && a.Start < argument.Start) - 1);

    public string Value(int i) => entries[i][(entries[i].IndexOf('=')+1)..].Trim();
    string Pack(IEnumerable<string> values,string? command=null)
    {
        string raw=(command??Command)+"*"+string.Join(',',values);
        if (!AlphaCommandGrammar.TryValidate(raw,120,out _)) throw new FormatException("该通道不支持此值或目标");
        return "<"+raw+">";
    }
    public string ToggleLive() => HasLive ? Pack(entries,Live ? Command[..^1] : Command+"V") :
        throw new FormatException("此指令没有实时通道");

    public string SetTarget(int index,string target,bool add=false)
    {
        if (target.Length==0) return Pack([Value(index)]);
        if (!Allowed.Contains(target,StringComparer.OrdinalIgnoreCase) || Targets.Contains(target,StringComparer.OrdinalIgnoreCase))
            throw new FormatException("目标已存在或不适用");
        string item=target+"="+Value(index);
        if (add && Targets[0]!="") return Pack([.. entries,item]);
        return Pack(entries.Select((e,i)=>i==index?item:e));
    }
    public string Remove(int index) => entries.Length==1 ? SetTarget(index,"") : Pack(entries.Where((_,i)=>i!=index));
    public string SetValue(int index,string value) =>
        Pack(entries.Select((e,i)=>i==index ? (Targets[i]=="" ? "" : Targets[i]+"=")+value : e));
    public string[] Curve(int index)
    {
        var value=Value(index);
        if (!value.StartsWith('(') || !value.EndsWith(')')) return [];
        var items=Split(value[1..^1]);
        return items.Length>=4 ? items : [];
    }
    public string ToggleCurve(int index)
    {
        if (!CanAnimate) throw new FormatException("此参数仅支持静态值");
        var curve=Curve(index);
        var v=Value(index);
        return SetValue(index,curve.Length>0 ? curve[0] : $"({v},{v},4:1,linear)");
    }
    public string Ease(int index,string easing,double power=2)
    {
        var curve=Curve(index);
        if (curve.Length<4) throw new FormatException("请先切换为过渡");
        string parameter=easing is "easein" or "easeout" or "easeinout" ? ","+Chart.Number(power) : "";
        return SetValue(index,$"({curve[0]},{curve[1]},{curve[2]},{easing}{parameter})");
    }
}
