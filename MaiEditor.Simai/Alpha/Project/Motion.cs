using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 拍数相对锚点，可为负。定义和实例直接保存在增强正文中，撤销和另存共用同一份源。
public sealed record MotionKey(int Lane, double Beat, string Raw);
public sealed record MotionSource(string Name, MotionKey[] Keys, int Start = -1, int Length = 0)
{
    public string Definition => "@motion "+Name+" {\n"+string.Join("\n", Keys.Select(k =>
        $"  {k.Lane} {Chart.Number(k.Beat)} {k.Raw}"))+"\n}";

    public static MotionSource[] Library =>
    [
        new("横向点列",Enumerable.Range(0,8).SelectMany(i =>
        {
            string speed = new[]{"22.5","31.7","41","51"}[Math.Min(i,7-i)];
            return new MotionKey[]
            {
                new(i,-5,"<FAKE*True><COLOR*FFFFFF><SV*1000><SIZEV*(0.01,0.01)>"+(i is 3 or 4?"<SPAWN*0.91>":"")),
                new(i,-5+i*.5,"<SV*0>"),
                new(i,-1d/96,"<ALPHAV*0><SV*"+speed+">"),
                new(i,0,i<4?"7d":"3d")
            };
        }).ToArray()),
        new("双色噪域", [new(0,0,"<HS*BLOCKAREA=1000><COLOR*BLOCKAREA=450045>"+Zones("D1 A8 D8 D7 A6 D6 E1 E8 E7 E6 B8 B7 B6")),
            new(1,0,"<HS*BLOCKAREA=1000><COLOR*BLOCKAREA=136879>"+Zones("D5 A4 D4 D3 A2 D2 E5 E4 E3 E2 B4 B3 B2"))]),
        new("闪光震动",[new(0,0,"<FLASH*(TRUE,0.2)><SHAKE*(TRUE,0.1,50,0)>"),
            new(0,.25,"<FLASH*(FALSE)><SHAKE*(FALSE)>")]),
        new("环形点阵",Enumerable.Range(1,8).Select(i=>new MotionKey(i,(i-1)*.125,
            $"<FAKE*True><COLOR*73E1D1>E{i}~[0.75]")).ToArray()),
        new("镜头推近",[new(0,0,"<ZOOM*(True,1.1,8:1)>"),new(0,1,"<ZOOM*(False,4:1)>")])
    ];

    static string Zones(string names) => string.Join('/',names.Split(' ').Select(n=>"X"+n+"[4:1]"));

    internal static MotionSource Read(string name,string body,SourceRange span)
    {
        var keys = new List<MotionKey>();
        foreach (string line in body.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split(' ',3,StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 || !int.TryParse(parts[0],out int lane) || lane is <0 or >4095 ||
                parts[2].Contains('@') || parts[2].Contains("||"))
                throw new FormatException("片段每行需要 流号 相对拍 物件或指令");
            keys.Add(new(lane,Number(parts[1]),parts[2]));
        }
        if (keys.Count is 0 or > 32000) throw new FormatException("片段为空或过大");
        return new(name,[..keys],span.Start,span.Length);
    }
}

public sealed record MotionInstance(string Name,double Beat,int Row=0,double Rate=1,int Rotation=0,
    string Color="",int Start=-1,int Length=0,bool Muted=false)
{
    public double TailBeat { get; init; }
    public string Command => $"@place {Name}(at={Chart.Number(Beat)},row={Row},rate={Chart.Number(Rate)},rotate={Rotation}"+
        (Color==""?"":",color="+Color)+(Muted?",mute":"")+")";

    internal static MotionInstance Read(string name,string options,SourceRange span)
    {
        var args = Options(options);
        if (!args.TryGetValue("at",out string? at) || !int.TryParse(args.GetValueOrDefault("row","0"),out int row) ||
            !int.TryParse(args.GetValueOrDefault("rotate","0"),out int rotation) || row is <0 or >255 ||
            args.Keys.Any(k=>k is not ("at" or "row" or "rate" or "rotate" or "color" or "mute")))
            throw new FormatException("片段参数无效");
        double beat = Number(at.TrimEnd('b')), rate = Number(args.GetValueOrDefault("rate","1"));
        string color = args.GetValueOrDefault("color","");
        if (beat < 0 || rate is <.01 or >100 || color.Length is not (0 or 6) || !color.All(char.IsAsciiHexDigit))
            throw new FormatException("请检查片段位置、速度及颜色");
        return new(name,beat,row,rate,rotation%8,color,span.Start,span.Length,args.ContainsKey("mute"));
    }
}

internal sealed partial class AlphaPlus
{
    readonly Dictionary<string,MotionSource> motifs = [];
    readonly List<MotionInstance> placements = [];

    void EmitMotions()
    {
        int remaining = 8000000;
        foreach (var use in placements)
        {
            if (!motifs.TryGetValue(use.Name,out var motif)) throw new AlphaSourceException(use.Start,"找不到片段 "+use.Name);
            if (use.Muted) continue;
            int owner = logical.Count;
            var origin = new SourceRange(use.Start,use.Length,owner,"place");
            List<int> lanes = [];
            foreach (var group in motif.Keys.GroupBy(k=>k.Lane))
            {
                if (++streams>32000) throw new AlphaSourceException(use.Start,"片段流数量超限");
                lanes.Add(streams);
                headers[streams]=origin;
                foreach (var key in group.OrderBy(k=>k.Beat))
                {
                    if (--budget<0 || (remaining-=key.Raw.Length)<0) throw new AlphaSourceException(use.Start,"片段展开过大");
                    double beat = use.Beat+key.Beat/use.Rate;
                    if (beat < -1e-7 || beat > 10000000) throw new AlphaSourceException(use.Start,"片段入画超出谱面范围，请向后移动重拍");
                    double time=clock.Time(Math.Max(0,beat)), bpm=clock.Bpm(time);
                    string prefix="("+Chart.Number(bpm)+"){4}";
                    var part=ScoreNotation.Parse(prefix+key.Raw+",E",0,_=>use.Start);
                    if (part.Tempos.Count!=1 || part.Alpha!.Streams.Length!=0)
                        throw new AlphaSourceException(use.Start,"片段内不能重定义时钟或流");
                    foreach (var e in ScoreNotation.Read(part))
                    {
                        if (e.Offset<prefix.Length) continue;
                        if (e.Time!=0 || e.Directive || e.Tempo) throw new AlphaSourceException(use.Start,"每行只允许一个拍点");
                        string raw=e.Raw;
                        if (e.Note && use.Rotation!=0) raw=Edits.Transform(raw,use.Rotation,false);
                        if (e.Name=="COLOR" && use.Color.Length>0)
                            raw=raw[..(Math.Max(raw.IndexOf('*'),raw.IndexOf('='))+1)]+use.Color+">";
                        events.Add(e with { Time=time, Stream=streams, Raw=raw, Source=origin });
                    }
                }
            }
            logical.Add(new(){Id="motion_"+owner,Name=use.Name+" · "+owner,Group="合成",Streams=[..lanes],
                Source=use.Start,Length=use.Length,SyncBpm=true});
        }
    }
}
