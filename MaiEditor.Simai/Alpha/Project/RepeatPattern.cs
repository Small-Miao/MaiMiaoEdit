using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 图案保持为一段可编辑的 Alpha+；编译与解组共用展开器，避免调速后两条路径出现差异。
public sealed record RepeatPattern(int Count,int Division,int Units,int Rotation,string Body,string Rings = "")
{
    public string Step => $"{Division}:{Units}";
    internal string Grid => "{" + Chart.Number((double)Division/Units) + "}";
    public string Source => $"@repeat({Count}, step={Step}, " +
        (Rings.Length == 0 ? $"rotate={Rotation}" : $"rings={Rings}") + ") { " + Body + " }";

    public static RepeatPattern Read(string raw)
    {
        int start = 0;
        var result = Read(raw,ref start);
        if (!string.IsNullOrWhiteSpace(raw[start..])) throw new FormatException("图案后包含多余内容");
        return result;
    }

    internal static RepeatPattern Read(string raw,ref int index)
    {
        if (!raw.AsSpan(index).StartsWith("@repeat")) throw new FormatException("请选择重复图案");
        index += 7;
        var args = Split(Take(raw,ref index,'('));
        var body = Take(raw,ref index,'{').Trim().TrimEnd(',', '，');
        if (args.Length == 0 || !int.TryParse(args[0],out int count) || count is < 1 or > 16384)
            throw new FormatException("重复次数应为 1 到 16384");
        var opts = Options(string.Join(',',args.Skip(1)));
        var step = opts.GetValueOrDefault("step","16:1").Split(':');
        if (step.Length != 2 || !int.TryParse(step[0],out int div) || div <= 0 ||
            !int.TryParse(step[1],out int units) || units <= 0 || !int.TryParse(opts.GetValueOrDefault("rotate","0"),out int rotation))
            throw new FormatException("图案步长或旋转值无效");
        if (opts.Keys.Any(k => k is not ("step" or "rotate" or "rings"))) throw new FormatException("未知的重复图案选项");
        string rings = opts.GetValueOrDefault("rings","").ToUpperInvariant();
        if (rings.Length > 0 && (rings.Any(c => c is < 'A' or > 'E') || rotation != 0 || !body.StartsWith("XC[") ||
            !body.EndsWith(']') || body.AsSpan(3,body.Length-4).IndexOfAny('[',']') >= 0))
            throw new FormatException("扩散图案请使用 rings=CBEAD 和单个 XC[时值]");
        if ((body.Length + 16L) * count * (rings.Length == 0 ? 1 : 8) > 12_000_000)
            throw new FormatException("重复图案过大");
        return new(count,div,units,rotation,body,rings);
    }

    public RepeatPattern Retime(int division,int units)
    {
        if (division < 1 || units < 1) throw new FormatException("拍距必须大于零");
        var next = this with { Division=division, Units=units };
        // 扫圈预设的噪域长度跟随步长，用户单独设置的时值则原样保留。
        return Body.StartsWith('X') ? next with { Body=Body.Replace("["+Step+"]","["+next.Step+"]",StringComparison.Ordinal) } : next;
    }

    internal IEnumerable<string> Steps()
    {
        Dictionary<int,string> rotations=[];
        for (int i=0;i<Count;i++)
        {
            if (Rings.Length > 0)
            {
                char ring = Rings[i % Rings.Length];
                yield return ring == 'C' ? Body : string.Join('/',Enumerable.Range(1,8).Select(j => $"X{ring}{j}"+Body[2..]));
                continue;
            }
            int shift = i*(Rotation%8)%8;
            if (!rotations.TryGetValue(shift,out var notes))
            {
                notes = Body;
                if (shift != 0)
                {
                    var map = ScoreNotation.Parse(Body+",E",0);
                    notes = Edits.ReplaceGroup(Body,map.Notes.Select(n => (n,Edits.Transform(n.Raw,shift,false))));
                }
                rotations[shift] = notes;
            }
            yield return notes;
        }
    }

    public string Apply(AlphaDifficulty level,AlphaPattern pattern,bool unpack=false)
    {
        if (pattern.Name != "@repeat" || pattern.Source < 0 || pattern.Source+pattern.Length>level.Source.Length ||
            !level.Source.AsSpan(pattern.Source,pattern.Length).SequenceEqual(pattern.Raw))
            throw new FormatException("图案已更新，请重新选择");
        var owner = level.Layers.LastOrDefault(l => l.Source <= pattern.Source && l.Source+l.Length >= pattern.Source+pattern.Length);
        if (owner?.Locked == true) throw new FormatException("请先解锁图层");
        string value = unpack ? string.Concat(Steps().Select(step => Grid+step+",")) : Source;
        return new Patch(pattern.Source,pattern.Length,value).Apply(level.Source);
    }
}
