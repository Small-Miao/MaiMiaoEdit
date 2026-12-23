using System.Globalization;
using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

public static class AutomationEditing
{
    public static CurveKey[] Wave(string preset,double begin,double end)
    {
        double half=(end-begin)/2;
        if (!(half>0) || begin<0) throw new FormatException("请选择有效拍段");
        return preset switch
        {
            "骤停启动" => [new(begin,"0","step"),new(begin+half,"0","expoout"),new(end,"1")],
            "渐隐渐现" => [new(begin,"1","sineinout"),new(begin+half,"0","sineinout"),new(end,"1")],
            _ => [new(begin,"1","sineinout"),new(begin+half,"1.5","sineinout"),new(end,"1")]
        };
    }
    public static int Components(string name) => name=="COLOR" ? 3 : name=="SIZE" ? 2 : 1;

    public static double Read(string name,string value,int axis=0)
    {
        if (name=="COLOR")
        {
            var hex=value.TrimStart('#');
            if (hex.Length>=6 && byte.TryParse(hex.AsSpan(axis*2,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var b))
                return b/255d;
            return 1;
        }
        if (name=="SIZE" && value.StartsWith('(') && Split(value[1..^1]) is [string x,string y]) value=axis==0?x:y;
        return double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double result) && double.IsFinite(result)
            ? result : name=="ANGLE" ? 0 : 1;
    }
    public static string Set(string name,string value,int axis,double number)
    {
        if (name=="COLOR") return string.Concat(Enumerable.Range(0,3).Select(i=>
            ((int)Math.Round(Math.Clamp(i==axis ? number : Read(name,value,i),0,1)*255)).ToString("X2")));
        string n=Chart.Number(Math.Round(number,5));
        if (name!="SIZE") return n;
        string other=Chart.Number(Read(name,value,1-axis));
        return axis==0 ? $"({n},{other})" : $"({other},{n})";
    }

    public static string Save(AlphaBuild build,Automation lane,CurveKey[] points,double first)
    {
        var d=build.Difficulty;
        var layer=d.Layers.First(l=>l.Id==lane.LayerId);
        if (layer.Locked) throw new FormatException("请先解锁图层");
        string channel=lane.Command+(lane.Live?"V":"");
        if (points.Any(p=>!double.IsFinite(p.Beat) || p.Beat is <0 or >10000000) ||
            points.Zip(points.Skip(1)).Any(p=>p.First.Beat+.00000001>=p.Second.Beat))
            throw new FormatException("关键帧需要按时间排列且不能重叠");
        string block=points.Length==0 ? "" : AutomationSource.Write(layer.Name,channel,lane.Target,points);
        if (lane.Length>0) return d.Source.Remove(lane.Source,lane.Length).Insert(lane.Source,block);
        string source=d.Source;
        if (lane.Source>=0)
        {
            if (build.Map.ToStandard(lane.Source) is { Source.Kind:"object" } obj)
            {
                var clock=new ProjectClock(build.Chart,first);
                Note n = build.Chart.Notes.First(m => m.Stream==obj.Stream);
                string key=channel.ToLowerInvariant()+(lane.Target=="" ? "" : "."+lane.Target);
                return ProjectEditing.Modify(build,[n],values =>
                {
                    if (points.Length==0) { values.Remove(key); return; }
                    List<string> entries=[];
                    for (int i=0;i<points.Length;i++)
                    {
                        var p=points[i];
                        double t=clock.Time(p.Beat);
                        string v=p.Value;
                        if (i+1<points.Length)
                            v=AutomationSource.Value(p,points[i+1],Chart.Number((clock.Time(points[i+1].Beat)-t)/1000));
                        entries.Add(v+"@"+Chart.Number(p.Beat)+"b");
                    }
                    values[key]="["+string.Join(',',entries)+"]";
                });
            }
            // 旧谱中的连续命令提升为显式轨道，只剔除被提升的目标。
            List<Patch> edits=[];
            foreach (var t in build.Chart.Alpha!.Tokens.Where(t=>t.Stream==layer.Streams[0] && t.Name==channel))
            {
                var field=new AlphaChannel(t.Raw);
                int index=Array.IndexOf(field.Targets,lane.Target);
                if (index<0) continue;
                if (build.Map.ToSource(t.Position) is not { } link || link.Source.Kind is not ("" or "event"))
                    throw new FormatException("该轨道由图案或宏生成，请先解组");
                var span=link.Source;
                string remaining=field.Targets.Length>1 ? field.Remove(index) : "";
                if (remaining!="" && span.Kind=="event")
                    remaining=EffectLibrary.Event(layer.Name,new ProjectClock(build.Chart,first).Beat(t.Time),remaining);
                edits.Add(new(span.Start,span.Length,remaining));
            }
            if (edits.Count==0) throw new FormatException("没有找到自动化源事件");
            source=ProjectEditing.Replace(source,edits);
        }
        return block=="" ? source : ProjectEditing.Append(source,block);
    }
}
