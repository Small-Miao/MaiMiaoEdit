namespace MaiEditor;

public sealed partial class Codec
{
    public static int RotateLane(int lane, int steps) => ((lane - 1 + steps % 8 + 8) % 8) + 1;
    public static string RemapShape(string shape, int oldStart, int newStart, bool mirror)
    {
        // Simai 的左右弧记号由起点所在半圆决定。
        static bool Top(int lane) => lane is 1 or 2 or 7 or 8;
        if (shape is "<" or ">")
            return mirror ^ Top(oldStart) ^ Top(newStart) ? shape == "<" ? ">" : "<" : shape;
        if (!mirror)
            return shape;
        return shape switch
        {
            "p" => "q", "q" => "p", "pp" => "qq", "qq" => "pp", "s" => "z", "z" => "s", _ => shape
        };
    }

    public static bool Extended(string raw) => extension.IsMatch(raw);
    internal static string MapNote(string raw, int rotate, bool mirror)
    {
        if (Extended(raw)) return AlphaNodes.Transform(raw, rotate, mirror);
        var match = note.Match(raw);
        string zone = match.Groups["zone"].Value;
        if (zone == "C")
            return raw;
        int Map(int lane) => RotateLane(mirror ? (zone is "D" or "E" ? 10 : 9) - lane : lane, rotate);
        int first = raw[zone.Length] - '0';
        string prefix = zone + Map(first) + match.Groups["flags"].Value;
        var tail = match.Groups["tail"].Value;
        if (tail.Length == 0 || tail[0] == '[')
            return prefix + tail;
        string Path(string path)
        {
            int from = first;
            return segment.Replace(path, m =>
            {
                string shape = m.Groups["shape"].Value;
                int to = m.Groups["to"].Value[0] - '0';
                string next = shape[0] == 'V' ? "V" + Map(shape[1] - '0') : RemapShape(shape, from, Map(from), mirror);
                from = to;
                return next + Map(to) + m.Value[(shape.Length + 1)..];
            });
        }
        return prefix + string.Join("*", tail.Split('*').Select(Path));
    }

    public static bool SupportsFlag(Note n, char flag) => !n.Noise &&
        !(Extended(n.Raw) && (flag == '@' || flag == '$' && n.Slides.Count > 0)) &&
        SupportsFlag(n.Touch, n.IsHold, n.Slides.Count > 0, flag);
    public static bool SupportsFlag(bool touch, bool hold, bool slide, char flag) => flag switch
    {
        'f' => touch,
        '$' => !touch && !hold,
        '@' or '!' or '?' => slide,
        'b' or 'x' or 'm' => true,
        _ => false
    };

    public static string SetFlag(Note n, char flag, bool enable)
    {
        if (!SupportsFlag(n, flag) || n.Flags.Contains(flag) == enable)
            return n.Raw;
        var group = note.Match(n.Raw).Groups["flags"];
        string value = n.Flags.Replace(flag.ToString(), "");
        if (enable)
        {
            if (flag is '!' or '?')
                value = value.Replace("!", "").Replace("?", "");
            if (flag is '$' or '@')
                value = value.Replace("$", "").Replace("@", "");
            value += flag;
        }
        if (Extended(n.Raw)) return AlphaNodes.HeadFlags(n.Raw, value);
        return n.Raw.Remove(group.Index, group.Length).Insert(group.Index, value);
    }

    public static string ConvertNote(Note n, bool touch, bool hold, string duration)
    {
        if (n.Touch == touch && n.IsHold == hold && n.Slides.Count == 0 && !n.Star)
            return n.Raw;
        var m = note.Match(n.Raw);
        string prefix = touch ? n.Touch ? n.Raw[..m.Groups["flags"].Index] : "A" + n.Lane : (n.Lane == 0 ? 8 : n.Lane).ToString();
        string flags = new(n.Flags.Where(c => c is 'b' or 'x' or 'm' || c == 'f' && touch).ToArray());
        string span = n.IsHold ? m.Groups["tail"].Value : "[" + duration + "]";
        return prefix + flags + (hold ? "h" + span : "");
    }
    public static string SetPathFlag(Note n, int branch, char flag, bool enabled)
    {
        if (flag is not ('b' or 'm') || (uint)branch >= n.Slides.Count)
            throw new FormatException(Ui.Tr("无效轨迹修饰符"));
        if (Extended(n.Raw)) return AlphaNodes.PathFlag(n.Raw, branch, flag, enabled);
        var split = note.Match(n.Raw).Groups["tail"];
        var paths = split.Value.Split('*');
        var path = paths[branch];
        if (path.Contains(flag) == enabled)
            return n.Raw;
        paths[branch] = enabled ? path + flag : path.Replace(flag.ToString(), "");
        return n.Raw[..split.Index] + string.Join("*", paths);
    }
}
