using System.Globalization;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 手柄只改当前目标的数值。有过渡时编辑终点，保留起点、时长和缓动。
public sealed record AlphaSpatial(AlphaToken Token,int Target,double X,double Y,bool Direction=false)
{
    static double ReadNumber(string? raw,double fallback=0) =>
        double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double value) && double.IsFinite(value) ? value : fallback;

    public static AlphaSpatial? Read(AlphaToken token,int target=0)
    {
        if (token.Name is "ANGLE" or "ANGLEV" or "SPAWN" or "DESTROY" or "SIZE" or "SIZEV")
        {
            var channel=new AlphaChannel(token.Raw);
            if (channel.Targets.Length==0) return null;
            target=Math.Clamp(target,0,channel.Targets.Length-1);
            var raw=channel.Curve(target).ElementAtOrDefault(1) ?? channel.Value(target);
            if (token.Name is "SIZE" or "SIZEV")
                return new(token,target,AutomationEditing.Read("SIZE",raw),AutomationEditing.Read("SIZE",raw,1));
            return new(token,target,ReadNumber(raw,token.Name switch {"SPAWN"=>1.225, "DESTROY"=>4.8, _=>0}),0);
        }
        if (token.Name is not ("TEXT" or "ROTATE" or "FLIP" or "ZOOM" or "SHAKE") || AlphaClip.State(token)==false)
            return null;
        var args=AlphaArgument.Parse(token.Raw);
        AlphaArgument? Field(string name) => args.FirstOrDefault(a=>a.Label==name);
        if (token.Name=="TEXT") return new(token,0,ReadNumber(Field("字号")?.Value,32),0);
        if (token.Name=="SHAKE")
        {
            if (Field("强度")==null || Field("频率")==null) return null;
            var angle=Field("方向")?.Value;
            return new(token,0,ReadNumber(Field("强度")?.Value),ReadNumber(angle),!string.IsNullOrEmpty(angle));
        }
        var part=Field(token.Name=="ZOOM" ? "倍率" : "角度");
        return part==null ? null : new(token,0,ReadNumber(part.Value),0);
    }

    static string N(double value)=>Chart.Number(Math.Round(value,4));
    public string Write(double x,double y=0,bool random=false)
    {
        string raw=Token.Raw;
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new FormatException("空间参数无效");
        if (Token.Name is "ANGLE" or "ANGLEV" or "SPAWN" or "DESTROY" or "SIZE" or "SIZEV")
        {
            var channel=new AlphaChannel(raw);
            var curve=channel.Curve(Target);
            string changed=Token.Name is "SIZE" or "SIZEV" ? $"({N(x)},{N(y)})" : N(x);
            if (curve.Length>0)
            {
                curve[1]=changed;
                changed="("+string.Join(',',curve)+")";
            }
            return channel.SetValue(Target,changed);
        }
        var args=AlphaArgument.Parse(raw);
        if (Token.Name=="TEXT")
        {
            string size=N(Math.Clamp(Math.Round(x),1,320));
            var field=args.FirstOrDefault(a=>a.Label=="字号");
            if (field!=null) return field.Replace(raw,size);
            int end=raw.LastIndexOf(')');
            if (end<0) throw new FormatException("字幕缺少参数");
            if (AlphaCoordinate.Read(Token) is { Named:false,FieldX:not null } coord)
                return raw.Insert(end,(coord.FieldY==null ? ",0" : "")+","+size);
            return raw.Insert(end,",size="+size);
        }
        if (Token.Name=="SHAKE")
        {
            var fields=Split(raw[(raw.IndexOf('(')+1)..raw.LastIndexOf(')')]).ToList();
            bool instant=fields[0].Equals("Instant",StringComparison.OrdinalIgnoreCase);
            if (fields.Count==(instant ? 4 : 3)) fields.Insert(3,"");
            fields[1]=N(x);
            fields[3]=random ? "" : N(y);
            if (random && (instant || fields.Count==4)) fields.RemoveAt(3);
            return raw[..(raw.IndexOf('(')+1)] + string.Join(',',fields) + ")>";
        }
        var parameter=args.First(a=>a.Label==(Token.Name=="ZOOM" ? "倍率" : "角度"));
        return parameter.Replace(raw,N(x));
    }
}
