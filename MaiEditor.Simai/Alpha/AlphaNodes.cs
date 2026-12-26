using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;

namespace MaiEditor;

public enum AlphaPart { Point, CodePoint, Orbit, Shape, CodeShape, Skin, Radius, Duration, Modifier }

public readonly record struct AlphaNode(AlphaPart Kind, int Start, string Value, int Branch, char Code = '\0')
{
    public int End => Start + Value.Length;
    public string Replace(string raw, string value)
    {
        if (raw.Substring(Start, Value.Length) != Value) throw new FormatException(Ui.Tr("物件已更新，请重新选择"));
        return raw.Remove(Start, Value.Length).Insert(Start, value);
    }
}

// 分离路径节点、轨道选择器和受保护的时值、文件名。SlideCode 的 A35、P12 等沿用前一个操作码。
public static class AlphaNodes
{
    static readonly Regex code = new(@"\G[ABCPQ0-9]+K(?=[A-E1-8])");
    static readonly Regex shape = new(@"\G(?:rp|rq|pp|qq|<+|>+|[-^vVPQpqszw])");
    static readonly Regex point = new(@"\G(?:[ABDE][1-8]|C[12]?|[1-8]d?)");

    public static List<AlphaNode> Read(string raw)
    {
        List<AlphaNode> result = [];
        int branch = 0;
        Scan(0, raw.Length);
        return result;

        void Scan(int start, int end)
        {
            int i = start;
            bool afterHead = false;
            while (i < end)
            {
                int offset = i;
                char ch = raw[i];
                if (ch == '*') { branch++; afterHead = true; i++; continue; }
                if (ch is 'X' or 'x' && i == 0) { i++; continue; }
                if (ch == '~' && i + 1 < end && raw[i + 1] == '[')
                {
                    int close = i + 2, depth = 1;
                    while (close < end)
                    {
                        if (raw[close] == '[') depth++;
                        if (raw[close] == ']' && --depth == 0) break;
                        close++;
                    }
                    if (close == end) break;
                    string value = raw[(i + 2)..close];
                    if (value.Contains('[') && start == 0) Scan(i + 2, close);
                    else result.Add(new(SlidePathParser.LooksLikeSkinPath(value) ? AlphaPart.Skin : AlphaPart.Radius, i + 2, value, branch));
                    i = close + 1;
                    continue;
                }
                if (ch == '[')
                {
                    int close = raw.IndexOf(']', i + 1);
                    if (close < 0 || close >= end) break;
                    result.Add(new(AlphaPart.Duration, i + 1, raw[(i + 1)..close], branch));
                    i = close + 1;
                    continue;
                }
                if (afterHead && code.Match(raw, i) is { Success: true } ops)
                {
                    char op = '\0';
                    for (int stop = i + ops.Length - 1; i < stop; i++)
                    {
                        if (char.IsLetter(raw[i]))
                        {
                            op = raw[i];
                            result.Add(new(AlphaPart.CodeShape, i, op.ToString(), branch, op));
                        }
                        else result.Add(new(op is 'P' or 'Q' ? AlphaPart.Orbit : AlphaPart.CodePoint, i, raw[i].ToString(), branch, op));
                    }
                    i++; // K 的终点仍是普通位置，可换成 D 键或触摸区。
                    afterHead = false;
                    continue;
                }
                if (shape.Match(raw, i) is { Success: true } turn)
                {
                    result.Add(new(AlphaPart.Shape, i, turn.Value, branch));
                    i += turn.Length;
                    if (ch is 'P' or 'Q' && i < end && char.IsAsciiDigit(raw[i]))
                    {
                        result.Add(new(AlphaPart.Orbit, i, raw[i].ToString(), branch, ch));
                        i++;
                    }
                    afterHead = false;
                    continue;
                }
                if (point.Match(raw, i) is { Success: true } pos)
                {
                    result.Add(new(AlphaPart.Point, i, pos.Value, branch));
                    i += pos.Length;
                    afterHead = true;
                    continue;
                }
                while (i < end && "hbxfm!?$@".Contains(raw[i])) i++;
                if (i != offset) result.Add(new(AlphaPart.Modifier, offset, raw[offset..i], branch));
                else i++;
            }
        }
    }

    // 只能移除一个实际控制点，保留轨迹起终点、分支边界和最终的计时括号。
    public static string? WithoutPoint(string raw, AlphaNode node)
    {
        var parts = Read(raw).Where(p => p.Branch == node.Branch).ToList();
        int index = parts.IndexOf(node);
        if (index <= 0) return null;
        if (node.Kind is AlphaPart.CodePoint or AlphaPart.Orbit)
        {
            if (parts[index - 1].Kind == AlphaPart.Shape) return null;
            int start = node.Start;
            if (parts[index - 1].Kind == AlphaPart.CodeShape &&
                (index + 1 >= parts.Count || parts[index + 1].Kind is not (AlphaPart.CodePoint or AlphaPart.Orbit)))
                start--;
            var replacement = raw.Remove(start, node.End - start);
            return Read(replacement).Any(n => n.Branch == node.Branch && n.Kind == AlphaPart.CodeShape) ? replacement : null;
        }
        if (node.Kind != AlphaPart.Point || parts[index - 1].Kind != AlphaPart.Shape ||
            parts[index - 1].Value is "V" or "P" or "Q" || index + 1 >= parts.Count ||
            parts[index + 1].Kind != AlphaPart.Shape) return null;
        return raw.Remove(parts[index - 1].Start, node.End - parts[index - 1].Start);
    }

    public static string Transform(string raw, int rotate, bool mirror)
    {
        var output = new StringBuilder(raw);
        int oldStart = 1, newStart = 1, branch = 0;
        int Map(int lane, bool half) => Codec.RotateLane(mirror ? (half ? 10 : 9) - lane : lane, rotate);
        int head = 1, nextHead = 1;
        bool first = true;
        foreach (var item in Read(raw))
        {
            if (branch != item.Branch) { branch = item.Branch; oldStart = head; newStart = nextHead; }
            string value = item.Value;
            if (item.Kind is AlphaPart.Point or AlphaPart.CodePoint or AlphaPart.Orbit)
            {
                if (value[0] is 'C' or '0' or '9') continue;
                int digit = char.IsLetter(value[0]) ? 1 : 0;
                int from = value[digit] - '0';
                int to = Map(from, item.Kind == AlphaPart.Orbit || value[0] is 'D' or 'E' || value.EndsWith('d'));
                output[item.Start + digit] = (char)('0' + to);
                if (item.Kind == AlphaPart.Point)
                {
                    oldStart = from;
                    newStart = to;
                    if (first) { first = false; head = from; nextHead = to; }
                }
            }
            else if (item.Kind is AlphaPart.Shape or AlphaPart.CodeShape)
            {
                string mapped = value switch
                {
                    "P" or "Q" when mirror => value == "P" ? "Q" : "P",
                    "rp" or "rq" when mirror => value == "rp" ? "rq" : "rp",
                    _ when value[0] is '<' or '>' => new(Codec.RemapShape(value[..1], oldStart, newStart, mirror)[0], value.Length),
                    _ => Codec.RemapShape(value, oldStart, newStart, mirror)
                };
                for (int j = 0; j < value.Length; j++) output[item.Start + j] = mapped[j];
            }
        }
        return output.ToString();
    }

    public static string HeadFlags(string raw, string flags)
    {
        var parts = Read(raw);
        var head = parts.FirstOrDefault(p => p.Kind == AlphaPart.Point);
        if (head.Value == null || raw.StartsWith('X') || raw.StartsWith('x')) return raw;
        int index = head.End;
        // 图片和半径必须留在位置之后，借用的轨迹必须留在修饰符之后。
        while (index + 1 < raw.Length && raw[index] == '~' && raw[index + 1] == '[' &&
            parts.FirstOrDefault(p => p.Start == index + 2 && p.Kind is AlphaPart.Skin or AlphaPart.Radius) is { Value: not null } attribute)
            index = attribute.End + 1;
        return parts.FirstOrDefault(p => p.Kind == AlphaPart.Modifier && p.Start == index) is { Value: not null } item
            ? item.Replace(raw, flags) : raw.Insert(index, flags);
    }

    public static string PathFlag(string raw, int branch, char flag, bool enabled)
    {
        var spans = Read(raw);
        int head = spans.FindIndex(p => p.Branch == branch && p.Kind is AlphaPart.Shape or AlphaPart.CodeShape);
        if (head == -1) return raw;
        var flags = spans.Skip(head).Where(p => p.Branch == branch && p.Kind == AlphaPart.Modifier && p.Value.Contains(flag)).ToArray();
        if ((flags.Length != 0) == enabled) return raw;
        if (enabled) return raw.Insert(spans.Last(p => p.Branch == branch && p.Kind == AlphaPart.Duration).End + 1, flag.ToString());
        foreach (var f in flags.Reverse()) raw = f.Replace(raw, f.Value.Replace(flag.ToString(), ""));
        return raw;
    }

    public static string HoldSpan(string raw, string duration) =>
        Read(raw).LastOrDefault(p => p.Kind == AlphaPart.Duration) is { Value: not null } node ?
            node.Replace(raw, duration) : raw + "[" + duration + "]";
}
