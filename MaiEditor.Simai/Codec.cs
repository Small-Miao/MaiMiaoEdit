// Simai 逐格读取。注释不参与计时，保留其字符位置。
using System.Globalization;
using System.Text.RegularExpressions;
namespace MaiEditor;

// 外部曲包可单独限制解析中间结果，避免先分配完整对象图再判定超限。
public sealed record ParseLimits(int Notes, int MainCells, int OverlayCells, int Events);

public sealed partial class Codec : ISimaiCodec
{
    public ParseLimits? Limits { get; init; }
    public const string MissingEnd = "末尾缺少 E";

    static void CheckCount(int count, int maximum, string name)
    {
        if (count >= maximum) throw new InvalidDataException(Ui.F($"{name}超过 {maximum} 个"));
    }

    static readonly Regex comment = new(@"\|\|[^\r\n]*");
    static readonly Regex head = new(@"\G(?:\((?<b>[^)]*)\)|\{(?<d>[^}]*)\}|<H(?:S\*)?(?<v>[^>]*)>|\s+)");
    static readonly Regex note = new(@"^(?<zone>[ABDE](?=[1-8])|C(?=[12])|C(?!\d))?(?<lane>[1-8]?)(?<flags>[bxhfm$@!?]*)(?<tail>.*)$");
    static readonly Regex segment = new(@"\G(?<shape>pp|qq|V[1-8]|[-<>^vpqszw])(?<to>[1-8])(?<mods>[bm]*)(?:\[(?<dur>[^\]]+)\])?");
    static double Num(ReadOnlySpan<char> s, bool zero = false)
    {
        if (!double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || v > 1e9 || v < (zero ? 0 : 1e-9))
            throw new FormatException(Ui.Tr("数值无效 ") + s.ToString());
        return v;
    }
    static double Duration(ReadOnlySpan<char> s, double beat, out double delay, bool zeroHold = false)
    {
        int wait = s.IndexOf("##");
        var value = wait < 0 ? s : s[(wait + 2)..];
        if (wait >= 0 && value.Contains("##", StringComparison.Ordinal))
            throw new FormatException(Ui.Tr("等待时间格式错误"));
        int hash = value.IndexOf('#');
        var span = value[(hash + 1)..];
        if (span.Contains('#'))
            throw new FormatException(Ui.Tr("时长格式错误"));
        if (hash > 0)
            beat = 60000 / Num(value[..hash]);
        delay = wait < 0 ? beat : 1000 * Num(s[..wait], true);
        int colon = span.IndexOf(':');
        if (colon >= 0 && !span[(colon + 1)..].Contains(':'))
            return 4 * beat * Num(span[(colon + 1)..], zeroHold) / Num(span[..colon]);
        if (colon < 0 && (hash >= 0 || wait >= 0))
            return 1000 * Num(span, zeroHold);
        throw new FormatException(Ui.Tr("时长缺少分母"));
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
                throw new FormatException(Ui.Tr("轨迹格式错误 ") + path);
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
                throw new FormatException(Ui.Tr("轨迹起终点不合法 ") + path);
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
            throw new FormatException(Ui.Tr("轨迹缺少时长"));
        bool shared = parts[0].Duration == 0;
        for (int i = 0; i < parts.Count - 1; i++)
            if ((parts[i].Duration == 0) != shared)
                throw new FormatException(Ui.Tr("分段时长不完整"));
        return new(delay, parts, br, shared)
        {
            Mine = mine
        };
    }
    static Note ParseClassic(string raw, int pos, double time, double beat)
    {
        // 热路径只读头部，避免每个 Tap 创建正则分组和多个临时字符串。
        string zone = "";
        if (raw.Length >= 2 && raw[0] is 'A' or 'B' or 'D' or 'E' && raw[1] is >= '1' and <= '8')
            zone = raw[..1];
        else if (raw.StartsWith('C') && (raw.Length == 1 || raw[1] is '1' or '2' || !char.IsDigit(raw[1])))
            zone = "C";
        int cursor = zone.Length;
        int lane = cursor < raw.Length && raw[cursor] is >= '1' and <= '8' ? raw[cursor++] - '0' : 0;
        if (zone == "C") lane = 0;
        else if (lane == 0)
            throw new FormatException(Ui.Tr("无效物件 ") + raw);
        int start = cursor;
        while (cursor < raw.Length && "bxhfm$@!?".Contains(raw[cursor]))
            cursor++;
        string flags = raw[start..cursor];
        var tail = raw.AsSpan(cursor);
        double hold = 0;
        List<Slide> slides = [];
        if (flags.Contains('h'))
        {
            // 裸 h 由标记保留 Hold 类型。与 Alpha 和 [1:0] 一样，不为它补一个会重复发声的尾点。
            if (!tail.IsEmpty)
            {
                if (tail[0] != '[' || tail[^1] != ']')
                    throw new FormatException(Ui.Tr("长按时长错误 ") + raw);
                hold = Duration(tail[1..^1], beat, out _, true);
            }
        }
        else if (tail.Length > 0)
        {
            if (zone != "")
                throw new FormatException(Ui.Tr("Touch 不支持滑动轨迹"));
            foreach (var part in tail.Split('*'))
                slides.Add(Path(tail[part].ToString(), lane, beat));
        }
        if (slides.Count == 0 && flags.AsSpan().IndexOfAny('!', '?', '@') >= 0 || zone == "" && flags.Contains('f') || flags.Contains('!') && flags.Contains('?'))
            throw new FormatException(Ui.Tr("修饰符无效 ") + raw);
        if (slides.Count > 1 && slides.Count(s => !s.Mine && !s.VisualOnly) > 1)
            foreach (var slide in slides)
                slide.Each = !slide.Mine;
        return new(time, raw, pos, zone, lane, flags, hold, slides);
    }
    public Chart Parse(string text, double first = 0)
    {
        var chart = new Chart();
        var src = comment.Replace(text, m => new string(' ', m.Length));
        if (UsesAlpha(src)) return ParseAlpha(text, first);
        int slots = src.AsSpan().Count(',');
        chart.Cells.EnsureCapacity(Math.Min(slots, Limits?.MainCells ?? int.MaxValue));
        chart.Notes.EnsureCapacity(Math.Min(Math.Min(slots, text.Length - slots), Limits?.Notes ?? int.MaxValue));
        bool updateStep = false;
        double bpm = 120, speed = 1, step = 500;
        string div = "4";
        decimal t = (decimal)Math.Clamp(first, -1e10, 1e10);
        bool ended = false;
        for (int i = 0; i < src.Length;)
        {
            int atComma = src.AsSpan(i).IndexOfAny(',', '，');
            int end = atComma < 0 ? src.Length : i + atComma;
            try
            {
                while (i < end)
                {
                    if (char.IsWhiteSpace(src[i])) { i++; continue; }
                    if (src[i] is not ('(' or '{' or '<')) break;
                    var m = head.Match(src, i);
                    if (!m.Success || i + m.Length > end)
                        break;
                    if (m.Groups["b"].Success)
                    {
                        bpm = Num(m.Groups["b"].Value);
                        updateStep = true;
                        if (bpm < 1 || bpm > 10000)
                            throw new FormatException(Ui.Tr("BPM 超出范围"));
                        if (Limits != null) CheckCount(chart.Tempos.Count, Limits.Events, Ui.Tr("变速点"));
                        chart.Tempos.Add(new((double)t, bpm, i, m.Length));
                    }
                    if (m.Groups["d"].Success)
                    {
                        div = m.Groups["d"].Value;
                        updateStep = true;
                    }
                    if (m.Groups["v"].Success)
                        speed = Num(m.Groups["v"].Value, true);
                    i += m.Length;
                }
                if (updateStep)
                {
                    step = div.StartsWith('#') ? Num(div.AsSpan(1)) * 1000 : 240000 / bpm / Num(div);
                    updateStep = false;
                }
                var raw = src.AsSpan(i, end - i).TrimEnd();
                if (end == src.Length && raw.SequenceEqual("E"))
                {
                    ended = true;
                    chart.EndPosition = i;
                    chart.EndDivision = div;
                    break;
                }
                double at = (double)t;
                string value = SlotText(text.AsSpan(i, raw.Length));
                if (Limits != null) CheckCount(chart.Cells.Count, Limits.MainCells, Ui.Tr("主谱格数"));
                chart.Cells.Add(new(at, step, div, i, raw.Length, value) { Comma = end });
                ReadClassicSlot(chart.Notes, raw, value, i, at, 60000 / bpm, speed);
            }
            catch (FormatException ex) { chart.Errors.Add(new(i, ex.Message)); }
            t += (decimal)step;
            i = end + 1;
        }
        if (!ended && text.Trim() != "")
            chart.Errors.Add(new(text.Length, MissingEnd));
        if (chart.Tempos.Count == 0)
            chart.Tempos.Add(new(first, 120, 0, 0));
        MarkEach(chart);
        return chart;
    }

    static readonly string[] keys = ["", "1", "2", "3", "4", "5", "6", "7", "8"];
    static string SlotText(ReadOnlySpan<char> value) =>
        value.Length == 1 && value[0] is >= '1' and <= '8' ? keys[value[0] - '0'] : value.ToString();

    void ReadClassicSlot(List<Note> notes, ReadOnlySpan<char> raw, string original, int position,
        double time, double beat, double speed)
    {
        for (int i = 0; i < raw.Length;)
        {
            if (raw[i] is '/' or '\u0060')
            {
                if (raw[i++] == '\u0060') time++;
                continue;
            }
            if (char.IsWhiteSpace(raw[i])) { i++; continue; }
            int start = i;
            bool digits = true, whitespace = false;
            while (i < raw.Length && raw[i] is not ('/' or '\u0060'))
            {
                char c = raw[i++];
                if (c is >= '1' and <= '8') continue;
                if (char.IsWhiteSpace(c)) whitespace = true;
                else digits = false;
            }
            if (digits)
            {
                for (int j = start; j < i; j++)
                    if (raw[j] is >= '1' and <= '8')
                    {
                        int lane = raw[j] - '0';
                        if (Limits != null) CheckCount(notes.Count, Limits.Notes, Ui.Tr("音符"));
                        notes.Add(new(time, keys[lane], position + j, "", lane, "", 0, []) { Speed = speed });
                    }
                continue;
            }
            // 整谱已检查过扩展语法。去掉空白时仍需检查拼接后才形成的扩展写法。
            var token = raw[start..i];
            var note = whitespace
                ? ParseNote(Regex.Replace(token.ToString(), @"\s+", ""), position + start, time, beat)
                : ParseClassic(token.Length == original.Length ? original : SlotText(token), position + start, time, beat);
            note.Speed = speed;
            if (Limits != null) CheckCount(notes.Count, Limits.Notes, Ui.Tr("音符"));
            notes.Add(note);
        }
    }

    static void MarkEach(Chart chart)
    {
        // 通常已经按时间排序。极短拍格内的错位音可能越过下一格，按原顺序稳定分组。
        var notes = chart.Notes;
        for (int i = 1; i < notes.Count; i++)
            if (notes[i].Time < notes[i - 1].Time)
            {
                notes = notes.OrderBy(n => Math.Round(n.Time, 4)).ToList();
                break;
            }
        for (int i = 0; i < notes.Count;)
        {
            int first = i++;
            double time = Math.Round(notes[first].Time, 4);
            while (i < notes.Count && Math.Round(notes[i].Time, 4) == time) i++;
            if (i == first + 1 && notes[first].Slides.Count < 2) continue;
            int heads = 0, tracks = 0;
            bool star = false;
            for (int k = first; k < i; k++)
            {
                var n = notes[k];
                if (n.PlayableHead) heads++;
                if (n.Star) star = true;
                foreach (var slide in n.Slides)
                    if (!slide.Mine && !slide.VisualOnly) tracks++;
            }
            for (int k = first; k < i; k++)
            {
                var n = notes[k];
                n.Each = heads > 1 && n.PlayableHead;
                foreach (var slide in n.Slides)
                    slide.Each = tracks > 1 && !slide.Mine && !slide.VisualOnly;
            }
            if (!star || i == first + 1) continue;
            var group = notes.GetRange(first, i - first);
            foreach (var lane in group.Where(n => !n.Touch && !n.Carrier).GroupBy(n => (n.Lane, n.DKey)).Where(g => g.Count() > 1))
            {
                var paths = lane.SelectMany(n => n.Slides).ToArray();
                foreach (var n in lane.Where(n => n.Star))
                    n.StarPaths = paths;
            }
        }
    }
}
