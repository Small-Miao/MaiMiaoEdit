// Simai 逐格读取。注释不参与计时，保留其字符位置。
using System.Globalization;
using System.Text.RegularExpressions;
namespace MaiEditor;

public sealed partial class Codec : ISimaiCodec
{
    static readonly Regex comment = new(@"\|\|[^\r\n]*");
    static readonly Regex head = new(@"\G(?:\((?<b>[^)]*)\)|\{(?<d>[^}]*)\}|<H(?:S\*)?(?<v>[^>]*)>|\s+)");
    static readonly Regex note = new(@"^(?<zone>[ABDE](?=[1-8])|C(?=[12])|C(?!\d))?(?<lane>[1-8]?)(?<flags>[bxhfm$@!?]*)(?<tail>.*)$");
    static readonly Regex segment = new(@"\G(?<shape>pp|qq|V[1-8]|[-<>^vpqszw])(?<to>[1-8])(?<mods>[bm]*)(?:\[(?<dur>[^\]]+)\])?");
    static double Num(string s, bool zero = false)
    {
        if (!double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || v > 1e9 || v < (zero ? 0 : 1e-9))
            throw new FormatException("数值无效 " + s);
        return v;
    }
    static double Duration(string s, double beat, out double delay, bool zeroHold = false)
    {
        var split = s.Split("##");
        if (split.Length > 2)
            throw new FormatException("等待时间格式错误");
        var values = split[^1].Split('#');
        if (values.Length > 2)
            throw new FormatException("时长格式错误");
        if (values.Length == 2 && values[0] != "")
            beat = 60000 / Num(values[0]);
        delay = split.Length == 2 ? 1000 * Num(split[0], true) : beat;
        var ratio = values[^1].Split(':');
        if (ratio.Length == 2)
            return 4 * beat * Num(ratio[1], zeroHold) / Num(ratio[0]);
        if (ratio.Length == 1 && (values.Length > 1 || split.Length > 1))
            return 1000 * Num(ratio[0], zeroHold);
        throw new FormatException("时长缺少分母");
    }
    static Slide Path(string path, int from, double beat)
    {
        bool br = path.Contains('b'), mine = path.Contains('m');
        path = path.TrimEnd('b', 'm');
        List<Segment> parts = [];
        double delay = beat;
        for (int i = 0; i < path.Length;)
        {
            var m = segment.Match(path, i);
            if (!m.Success)
                throw new FormatException("轨迹格式错误 " + path);
            var sh = m.Groups["shape"].Value;
            int via = 0, to = m.Groups["to"].Value[0] - 48;
            if (sh.Length == 2 && sh[0] == 'V')
            {
                via = sh[1] - 48;
                sh = "V";
            }
            int dist = (to - from + 8) % 8;
            if (sh switch
            {
                "-" => dist is 0 or 1 or 7,
                "^" => dist is 0 or 4,
                "w" or "s" or "z" => dist != 4,
                "V" => Math.Abs(via - from) is not (2 or 6) || to == via,
                "v" => dist == 4,
                _ => false
            })
                throw new FormatException("轨迹起终点不合法 " + path);
            double duration = 0;
            if (m.Groups["dur"].Success)
            {
                duration = Duration(m.Groups["dur"].Value, beat, out var wait);
                if (parts.Count == 0 || parts[0].Duration == 0)
                    delay = wait;
            }
            parts.Add(new(sh, from, via, to, duration));
            from = to;
            i += m.Length;
        }
        if (parts.Count == 0 || parts[^1].Duration == 0)
            throw new FormatException("轨迹缺少时长");
        bool shared = parts[0].Duration == 0;
        if (parts.SkipLast(1).Any(p => (p.Duration == 0) != shared))
            throw new FormatException("分段时长不完整");
        return new(delay, parts, br, shared)
        {
            Mine = mine
        };
    }
    static Note ParseClassic(string raw, int pos, double time, double beat)
    {
        var m = note.Match(raw);
        string zone = m.Groups["zone"].Value, flags = m.Groups["flags"].Value, tail = m.Groups["tail"].Value;
        int lane = m.Groups["lane"].Success && m.Groups["lane"].Length > 0 ? m.Groups["lane"].Value[0] - 48 : 0;
        if (zone == "C")
            lane = 0;
        else if (lane == 0)
            throw new FormatException("无效物件 " + raw);
        double hold = 0;
        List<Slide> slides = [];
        if (flags.Contains('h'))
        {
            if (tail.Length == 0)
                hold = beat / 320;
            else if (tail.StartsWith('[') && tail.EndsWith(']'))
                hold = Duration(tail[1..^1], beat, out _, true);
            else
                throw new FormatException("长按时长错误 " + raw);
        }
        else if (tail.Length > 0)
        {
            if (zone != "")
                throw new FormatException("Touch 不支持滑动轨迹");
            foreach (var part in tail.Split('*'))
                slides.Add(Path(part, lane, beat));
        }
        if (flags.Any(c => "!?@".Contains(c)) && slides.Count == 0 || zone == "" && flags.Contains('f') || flags.Contains('!') && flags.Contains('?'))
            throw new FormatException("修饰符无效 " + raw);
        if (slides.Count(s => !s.Mine && !s.VisualOnly) > 1)
            foreach (var slide in slides)
                slide.Each = !slide.Mine;
        return new(time, raw, pos, zone, lane, flags, hold, slides);
    }
    public Chart Parse(string text, double first = 0)
    {
        var chart = new Chart();
        var src = comment.Replace(text, m => new string(' ', m.Length));
        if (UsesAlpha(src)) return ParseAlpha(text, first);
        double bpm = 120, speed = 1, step = 500;
        string div = "4";
        decimal t = (decimal)Math.Clamp(first, -1e10, 1e10);
        bool ended = false;
        for (int i = 0; i < src.Length;)
        {
            int end = src.IndexOf(',', i);
            if (end < 0)
                end = src.Length;
            try
            {
                while (i < end)
                {
                    var m = head.Match(src, i);
                    if (!m.Success || i + m.Length > end)
                        break;
                    if (m.Groups["b"].Success)
                    {
                        bpm = Num(m.Groups["b"].Value);
                        if (bpm < 1 || bpm > 10000)
                            throw new FormatException("BPM 超出范围");
                        chart.Tempos.Add(new((double)t, bpm, i, m.Length));
                    }
                    if (m.Groups["d"].Success)
                        div = m.Groups["d"].Value;
                    if (m.Groups["v"].Success)
                        speed = Num(m.Groups["v"].Value, true);
                    i += m.Length;
                }
                step = div.StartsWith('#') ? Num(div[1..]) * 1000 : 240000 / bpm / Num(div);
                string raw = src[i..end].TrimEnd();
                if (raw == "E" && end == src.Length)
                {
                    ended = true;
                    break;
                }
                chart.Cells.Add(new((double)t, step, div, i, raw.Length, text.Substring(i, raw.Length)) { Comma = end });
                double at = (double)t;
                foreach (Match token in Regex.Matches(raw, @"[^/\x60]+|\x60"))
                {
                    if (token.Value == "\u0060")
                    {
                        at += 1;
                        continue;
                    }
                    var value = Regex.Replace(token.Value, @"\s+", "");
                    int start = i + token.Index + token.Value.Length - token.Value.TrimStart().Length;
                    if (value == "")
                        continue;
                    if (value.Length > 1 && value.All(c => c is >= '1' and <= '8'))
                    {
                        foreach (char c in value)
                        {
                            start = src.IndexOf(c, start);
                            chart.Notes.Add(ParseNote(c.ToString(), start++, at, 60000 / bpm) with
                            {
                                Speed = speed
                            });
                        }
                    }
                    else
                        chart.Notes.Add(ParseNote(value, start, at, 60000 / bpm) with
                        {
                            Speed = speed
                        });
                }
            }
            catch (FormatException ex) { chart.Errors.Add(new(i, ex.Message)); }
            t += (decimal)step;
            i = end + 1;
        }
        if (!ended && text.Trim() != "")
            chart.Errors.Add(new(text.Length, "末尾缺少 E"));
        if (chart.Tempos.Count == 0)
            chart.Tempos.Add(new(first, 120, 0, 0));
        MarkEach(chart);
        return chart;
    }

    static void MarkEach(Chart chart)
    {
        // 同一拍上，可击打的头与独立滑轨分开统计。
        foreach (var group in chart.Notes.GroupBy(n => Math.Round(n.Time, 4)))
        {
            bool heads = group.Count(n => n.PlayableHead) > 1;
            bool tracks = group.Sum(n => n.Slides.Count(s => !s.Mine && !s.VisualOnly)) > 1;
            foreach (var n in group)
            {
                n.Each = heads && n.PlayableHead;
                foreach (var slide in n.Slides)
                    slide.Each = tracks && !slide.Mine && !slide.VisualOnly;
            }
            foreach (var lane in group.Where(n => !n.Touch && !n.Carrier).GroupBy(n => (n.Lane, n.DKey)).Where(g => g.Count() > 1))
            {
                var paths = lane.SelectMany(n => n.Slides).ToArray();
                foreach (var n in lane.Where(n => n.Star))
                    n.StarPaths = paths;
            }
        }
    }
}
