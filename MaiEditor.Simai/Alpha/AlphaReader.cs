using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;
using MajdataEdit;

namespace MaiEditor;

public sealed partial class Codec
{
    // 不用逗号直接拆行。TEXT 的引号、路径的方括号和注释各有自己的边界。
    static readonly Regex extension = new(
        @"~\[|[1-8]d|[xX][ABCDE]|rp|rq|[PQK]|>>|<<|[ABCDE][1-8]?[bxfm!?$]*[-<>^vVpqszw]|[-<>^vVpqszw][ABCDE]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static bool UsesAlpha(string text)
    {
        if (text.Contains("|*") || text.Contains("@*") || text.Contains("@{")) return true;
        foreach (Match match in Regex.Matches(text, @"(?m)^[ \t]*[@&]"))
            if (EditorDirectiveScanner.TryRead(text, match.Index + match.Length - 1, out _)) return true;
        for (int i = text.IndexOf('<'); i >= 0; i = text.IndexOf('<', i + 1))
        {
            if (i + 1 >= text.Length || !char.IsLetter(text[i + 1])) continue;
            if (text[i + 1] == 'H' && !text.AsSpan(i).StartsWith("<HS*") && head.Match(text, i) is { Success: true } legacy &&
                double.TryParse(legacy.Groups["v"].Value, NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double value) && value >= 0) continue;
            if (AlphaCommandBoundary.IsPotentialStart(text, i) || text.IndexOf('*', i + 1) >= 0) return true;
        }
        // 旧式 <H2>C 的右括号不属于 Touch Slide。
        if (text.Contains("<H")) text = Regex.Replace(text, @"<H(?:S\*)?[\d.]+>", "");
        return extension.IsMatch(text);
    }

    sealed class AlphaReader(string text, double first, ParseLimits? limits)
    {
        readonly AlphaTimeline timeline = new();
        readonly List<SimaiTimingPoint> points = [];
        readonly List<Note> legacy = [];
        readonly Dictionary<string, SimaiNote> taps = new(StringComparer.Ordinal);
        readonly Chart chart = new();
        // 帧动画会反复使用少量开关、角度和透明度。只复用已验证的常量，记录仍按拍点分别创建。
        readonly Dictionary<string,(AlphaToken Token, object Value)> constants = new(StringComparer.Ordinal);
        AlphaToken ReadCommand(string raw, int position, int stream, double ms, float bpm)
        {
            if (constants.TryGetValue(raw,out var cached))
            {
                double time = ms / 1000;
                switch (cached.Value)
                {
                    case AlphaChange a:
                        timeline.Opacities.Add(new() { time = time, streamIndex = stream, sourcePosition = position,
                            alpha = a.alpha, noteType = a.noteType, live = a.live, reset = a.reset });
                        break;
                    case AngleChange a:
                        timeline.Angles.Add(new() { time = time, streamIndex = stream, sourcePosition = position,
                            angle = a.angle, noteType = a.noteType, live = a.live, reset = a.reset });
                        break;
                    case FakeChange a:
                        timeline.Fakes.Add(new() { time = time, streamIndex = stream, sourcePosition = position,
                            enabled = a.enabled, noteType = a.noteType, reset = a.reset });
                        break;
                }
                return cached.Token with { Position = position, Stream = stream, Time = ms };
            }
            var token = SimaiProcess.ReadCommand(timeline,raw,position,stream,ms,bpm);
            if (constants.Count < 2048 && raw.Length <= 96 && raw.AsSpan().IndexOfAny('(',',') < 0)
            {
                object? value = token.Name switch
                {
                    "ALPHA" or "ALPHAV" when timeline.Opacities.LastOrDefault() is { transition:null } a && a.sourcePosition == position => a,
                    "ANGLE" or "ANGLEV" when timeline.Angles.LastOrDefault() is { transition:null } a && a.sourcePosition == position => a,
                    "FAKE" when timeline.Fakes.LastOrDefault() is { } a && a.sourcePosition == position => a,
                    _ => null
                };
                if (value != null) constants.Add(raw,(token,value));
            }
            return token;
        }
        int streams;
        bool ended;

        public Chart Read()
        {
            // 叠加流可有数十万空格，主流和音符列表无需按所有逗号预分配。
            int slots = Math.Min(text.AsSpan().Count(','), 60000);
            chart.Cells.EnsureCapacity(slots);
            points.EnsureCapacity(Math.Min(slots, limits?.Notes ?? int.MaxValue));
            ReadStream(0, text.Length, 0, first, 120);
            if (!ended && !string.IsNullOrWhiteSpace(text))
                chart.Errors.Add(new(text.Length, MissingEnd));
            if (chart.Tempos.Count == 0) chart.Tempos.Add(new(first, 120, 0, 0));
            SimaiProcess.MarkSimultaneousNotes(points);
            SimaiProcess.ApplyFakeState(points, timeline.Fakes);
            timeline.Finish(first);
            chart.Alpha = timeline;
            chart.Notes.EnsureCapacity(points.Count + legacy.Count);
            foreach (var point in points)
            {
                try { chart.Notes.Add(ToNote(point)); }
                catch (FormatException ex) { Error(point.sourcePosition, ex.Message); }
            }
            chart.Notes.AddRange(legacy);
            static int Compare(Note x, Note y) => x.Time == y.Time ? x.Position.CompareTo(y.Position) : x.Time.CompareTo(y.Time);
            for (int i = 1; i < chart.Notes.Count; i++)
                if (Compare(chart.Notes[i - 1], chart.Notes[i]) > 0)
                {
                    chart.Notes.Sort(Compare);
                    break;
                }
            // 保留旧版物件属性中的全局 HS 值；实时绘制另按类型和过渡曲线采样。
            var globalSpeed = new Dictionary<int, double>();
            int index = 0;
            foreach (var note in chart.Notes)
            {
                while (index < timeline.Speeds.Count && timeline.Speeds[index].time * 1000 <= note.Time + .00001)
                {
                    var speed = timeline.Speeds[index++];
                    if (string.IsNullOrEmpty(speed.noteType))
                        globalSpeed[speed.streamIndex] = speed.reset ? 1 : speed.multiplier;
                }
                note.Speed = globalSpeed.GetValueOrDefault(note.Stream, 1);
            }
            MarkEach(chart);
            return chart;
        }

        void Error(int pos, string error) => chart.Errors.Add(new(pos, error.Split('\n')[0]));

        void SkipTrivia(ref int i, int end)
        {
            while (i < end)
            {
                if (char.IsWhiteSpace(text[i])) { i++; continue; }
                if (i + 1 >= end || text[i] != '|') break;
                if (text[i + 1] == '|')
                {
                    int close = text.IndexOfAny(['\r', '\n'], i + 2, end - i - 2);
                    i = close < 0 ? end : close;
                }
                else if (text[i + 1] == '*')
                {
                    int close = text.IndexOf("*|", i + 2, end - i - 2, StringComparison.Ordinal);
                    if (close < 0) Error(i, "块注释缺少 *|");
                    i = close < 0 ? end : close + 2;
                }
                else break;
            }
        }

        void Overlay(ref int i, int end, int current, double ms, double bpm)
        {
            bool block = text[i + 1] == '*';
            int start = i + (block ? 2 : 1);
            int close = block ? EditorDirectiveScanner.FindOverlayClose(text, start)
                : text.IndexOfAny(['\r', '\n'], start, end - start);
            if (close < 0 || close > end)
            {
                if (block) Error(i, "独立音符流缺少 *@");
                close = end;
            }
            int marker = i;
            i = Math.Min(end, close + (block ? 2 : 0));
            SkipTrivia(ref start, close);
            if (current != 0) { Error(marker, "独立音符流不可嵌套"); return; }
            if (start >= close || text[start] != '{') { Error(marker, "独立音符流应从 {分拍} 开始"); return; }
            timeline.Tokens.Add(new(marker, text[marker..i], ms, ++streams, "叠加流"));
            ReadStream(start, close, streams, ms, bpm);
        }

        int Boundary(int start, int end)
        {
            int i = text.IndexOfAny([',', '，', '\r', '\n'], start, end - start);
            return i < 0 ? end : i;
        }

        void ReadStream(int i, int end, int stream, double start, double bpm)
        {
            string division = "4";
            decimal clock = (decimal)start;
            double step = 60000 / bpm;
            decimal increment = (decimal)step;
            var cells = stream == 0 ? chart.Cells : timeline.OverlayCells;
            var tempos = stream == 0 ? chart.Tempos : timeline.OverlayTempos;
            int append;
            while (true)
            {
                append = i;
                SkipTrivia(ref i, end);
                // 长叠加流常连续留空。格长只随分拍或 BPM 改变，保留每个原文位置和十进制累加。
                while (i < end && text[i] is ',' or '，')
                {
                    if (limits != null) CheckCount(cells.Count, stream == 0 ? limits.MainCells : limits.OverlayCells,
                        stream == 0 ? "主谱格数" : "叠加流格数");
                    cells.Add(new((double)clock, step, division, i, 0, "") { Comma = i, Stream = stream });
                    clock += increment;
                    append = ++i;
                    SkipTrivia(ref i, end);
                }
                if (limits != null)
                {
                    if (timeline.Tokens.Count + chart.Tempos.Count + timeline.OverlayTempos.Count > limits.Events)
                        throw new InvalidDataException($"事件与变速点超过 {limits.Events} 个");
                    if (chart.Errors.Count > 100) throw new InvalidDataException("语法错误过多");
                }
                if (i >= end) break;
                int position = i;
                double ms = (double)clock;
                try
                {
                    if (text[i] == '@' && i + 1 < end && text[i + 1] is '*' or '{')
                    {
                        Overlay(ref i, end, stream, ms, bpm);
                        continue;
                    }
                    if (text[i] is '@' or '&' && EditorDirectiveScanner.TryRead(text, i, out var directive))
                    {
                        i = Math.Min(end, i + directive.length);
                        if (directive.kind == EditorDirectiveKind.ClipStart) timeline.ClipStart = ms;
                        if (directive.kind == EditorDirectiveKind.ClipEnd) timeline.ClipEnd = ms;
                        timeline.Tokens.Add(new(position, text[position..i], ms, stream, directive.kind.ToString(), null, directive));
                        continue;
                    }
                    if (text[i] is '(' or '{')
                    {
                        bool tempo = text[i] == '(';
                        int close = text.IndexOf(tempo ? ')' : '}', i + 1, end - i - 1);
                        if (close < 0 || close > Boundary(i, end)) throw new FormatException(tempo ? "BPM 缺少 )" : "分拍缺少 }");
                        string value = text[(i + 1)..close].Trim();
                        i = close + 1;
                        if (tempo)
                        {
                            double parsed = Num(value);
                            if (parsed is < 1 or > 10000) throw new FormatException("BPM 超出范围");
                            bpm = parsed;
                            tempos.Add(new(ms, bpm, position, i - position) { Stream = stream });
                        }
                        else
                        {
                            Num(value.AsSpan(value.StartsWith('#') ? 1 : 0));
                            division = value;
                        }
                        step = division.StartsWith('#') ? Num(division.AsSpan(1)) * 1000 : 240000 / bpm / Num(division);
                        increment = (decimal)step;
                        continue;
                    }
                    if (text[i] == '<')
                    {
                        ParseAngleCommand(position, ref i, end, stream, ms, bpm);
                        continue;
                    }
                }
                catch (FormatException ex)
                {
                    Error(position, ex.Message);
                    if (position == i) i = Boundary(position, end);
                    continue;
                }
                if (text[i] == 'E' && (i + 1 == end || char.IsWhiteSpace(text[i + 1]) || text[i + 1] is ',' or '，' or '|'))
                {
                    int after = i + 1;
                    SkipTrivia(ref after, end);
                    if (after == end || text[after] is ',' or '，')
                    {
                        if (stream == 0) ended = true;
                        break;
                    }
                }

                if (limits != null) CheckCount(cells.Count, stream == 0 ? limits.MainCells : limits.OverlayCells,
                    stream == 0 ? "主谱格数" : "叠加流格数");
                int last = ReadSlot(ref i, end, ms, bpm, stream);
                cells.Add(new(ms, step, division, position, last - position, SlotText(text.AsSpan(position, last - position)))
                    { Comma = i, Stream = stream });
                clock += increment;
                if (i >= end)
                {
                    append = last;
                    break;
                }
                i++;
            }
            timeline.Continuations[stream] = new((double)clock, 0, division, append, 0, "") { Stream = stream };
        }

        void ParseAngleCommand(int position, ref int i, int end, int stream, double ms, double bpm)
        {
            int close = AlphaCommandBoundary.FindClose(text, i);
            if (close < 0 || close >= end) throw new FormatException("Alpha 指令缺少 > 或引号未闭合");
            i = close + 1;
            string raw = text[position..i];
            if (raw.StartsWith("<H", StringComparison.Ordinal) && !raw.Contains('*'))
            {
                double speed = Num(raw.AsSpan(2, raw.Length - 3), true);
                timeline.Speeds.Add(new() { time = ms / 1000, streamIndex = stream,
                    sourcePosition = position, multiplier = (float)speed });
                timeline.Tokens.Add(new(position, raw, ms, stream, "HS"));
            }
            else timeline.Tokens.Add(ReadCommand(raw, position, stream, ms, (float)bpm));
            if (limits != null && timeline.Tokens.Count + chart.Tempos.Count + timeline.OverlayTempos.Count > limits.Events)
                throw new InvalidDataException($"事件与变速点超过 {limits.Events} 个");
        }

        static readonly System.Buffers.SearchValues<char> simple = System.Buffers.SearchValues.Create("12345678ABCDExbhfm$/");

        // 无注释、错位、嵌套括号或跨行文本的常规格，直接使用原文位置。
        int ReadSlot(ref int i, int end, double ms, double bpm, int stream)
        {
            int comma = text.AsSpan(i, Math.Min(end - i, 128)).IndexOfAny(',', '，');
            if (comma >= 0) comma += i;
            if (comma < 0 || text.AsSpan(i, comma - i).ContainsAnyExcept(simple))
                return ReadComplexSlot(ref i, end, ms, bpm, stream);
            var slot = text.AsSpan(i, comma - i);
            foreach (var range in slot.Split('/'))
            {
                var token = slot[range];
                if (token.Length == 0) continue;
                int pos = i + range.Start.Value;
                if (token.Length > 1 && !token.ContainsAnyExceptInRange('1', '8'))
                {
                    for (int j = 0; j < token.Length; j++)
                        AddNote(keys[token[j] - '0'], pos + j, ms, bpm, stream);
                }
                else AddNote(SlotText(token), pos, ms, bpm, stream);
            }
            i = comma;
            return comma;
        }

        int ReadComplexSlot(ref int i, int end, double ms, double bpm, int stream)
        {
            int last = i, start = i, depth = 0;
            bool hasNote = false;
            var raw = new StringBuilder();
            List<int> positions = [];
            while (i < end)
            {
                char ch = text[i];
                if (depth == 0 && (char.IsWhiteSpace(ch) || ch == '|' && i + 1 < end && text[i + 1] is '|' or '*'))
                {
                    SkipTrivia(ref i, end);
                    continue;
                }
                if (depth == 0 && ch is '/' or '\u0060' or ',' or '，')
                {
                    Flush();
                    if (ch is ',' or '，') break;
                    if (ch == '\u0060')
                    {
                        ms += 1875d / bpm;
                        hasNote = false;
                    }
                    last = ++i;
                    continue;
                }
                if (ch == '<' && depth == 0)
                {
                    if (raw.Length == 0 && !hasNote)
                    {
                        int cmd = i;
                        try
                        {
                            ParseAngleCommand(cmd, ref i, end, stream, ms, bpm);
                            last = i;
                        }
                        catch (FormatException ex)
                        {
                            Error(cmd, ex.Message);
                            if (limits != null && chart.Errors.Count > 100) throw new InvalidDataException("语法错误过多");
                            last = cmd == i ? i = Boundary(cmd, end) : i;
                        }
                        continue;
                    }
                    if (i + 1 < end && char.IsLetter(text[i + 1]))
                    {
                        int close = AlphaCommandBoundary.FindClose(text, i);
                        if (close >= 0 && close < end && AlphaCommandGrammar.TryReadCommand(text[(i + 1)..close], out _))
                        {
                            Error(i, "Alpha 指令须放在本格物件之前");
                            if (limits != null && chart.Errors.Count > 100) throw new InvalidDataException("语法错误过多");
                            i = close + 1;
                            continue;
                        }
                    }
                }
                if (ch == '[') depth++;
                if (ch == ']' && depth > 0) depth--;
                if (depth > 0 && ch is '\r' or '\n' or ',')
                {
                    if (ch != ',' || text.IndexOf(']', i + 1, end - i - 1) < 0)
                    {
                        Error(start, "物件缺少闭合的 ]");
                        depth = 0;
                        continue;
                    }
                }
                if (raw.Length == 0) start = i;
                positions.Add(i);
                raw.Append(ch);
                last = ++i;
            }
            Flush();
            return last;

            void Flush()
            {
                if (raw.Length == 0) return;
                hasNote = true;
                string value = raw.ToString();
                if (value.Length > 1 && value.All(c => c is >= '1' and <= '8'))
                {
                    for (int j = 0; j < value.Length; j++) AddNote(value[j].ToString(), positions[j], ms, bpm, stream);
                }
                else AddNote(value, start, ms, bpm, stream);
                raw.Clear();
                positions.Clear();
            }
        }

        void AddNote(string raw, int pos, double ms, double bpm, int stream)
        {
            if (limits != null) CheckCount(points.Count + legacy.Count, limits.Notes, "音符");
            try
            {
                // 旧版的 @ 圆头星不是独立流标记。保持它在混合谱中的原始写法。
                if (raw.Contains('@') && !raw.Contains("~["))
                    legacy.Add(ParseClassic(raw, pos, ms, 60000 / bpm) with { Stream = stream });
                else if (taps.TryGetValue(raw, out var tap))
                    points.Add(new SimaiTimingPoint(ms / 1000, _content: raw, bpm: (float)bpm,
                        _sourcePosition: pos, _streamIndex: stream) { noteList = { tap.Copy() } });
                else
                {
                    var point = Point(raw, pos, ms, bpm, stream);
                    // Tap 和 Touch 不含依赖当前 BPM 的时长。缓存只存活于一次解析。
                    if (point.noteList.Count == 1 && raw.Length <= 32 &&
                        point.noteList[0].noteType is SimaiNoteType.Tap or SimaiNoteType.Touch)
                        taps[raw] = point.noteList[0];
                    points.Add(point);
                }
            }
            catch (FormatException ex) { Error(pos, ex.Message); }
        }
    }

    static SimaiTimingPoint Point(string raw, int pos, double ms, double bpm, int stream)
    {
        var point = new SimaiTimingPoint(ms / 1000, _content: raw, bpm: (float)bpm,
            _sourcePosition: pos, _streamIndex: stream);
        if (point.getNotes().Count == 0 || !string.IsNullOrEmpty(point.noteParseError))
            throw new FormatException(point.noteParseError ?? "无效物件 " + raw);
        return point;
    }

    static Note ToNote(SimaiTimingPoint point)
    {
        var head = point.noteList[0];
        string flags = (head.isBreak ? "b" : "") + (head.isEx ? "x" : "") +
            (head.isHanabi ? "f" : "") + (head.isMineHead ? "m" : "") +
            (head.noteType is SimaiNoteType.Hold or SimaiNoteType.TouchHold ? "h" : "") +
            (head.isFakeRotate ? "$$" : head.isForceStar ? "$" : "") +
            (head.isSlideNoHead ? head.suppressSlideGuideStarFade ? "!" : "?" : "");
        string zone = head.touchArea is ' ' or 'K' ? "" : head.touchArea.ToString();
        var slides = new List<Slide>();
        foreach (var branch in point.noteList)
        {
            if (branch.noteType != SimaiNoteType.Slide) continue;
            var segments = new List<Segment>(branch.slidePath.Count);
            foreach (var part in branch.slidePath)
            {
                double duration = 0;
                if (branch.slidePath.Count == 1) duration = branch.slideTime * 1000;
                else if (part.duration.Length != 0)
                {
                    if (!SlideSyntaxValidator.TryGetLengthSeconds(part.duration, point.currentBpm, out var seconds))
                        throw new FormatException("无效的轨迹时长 " + part.duration);
                    duration = seconds * 1000;
                }
                segments.Add(new(part.shape, part.start.position, part.hasMiddle ? part.middle.position : 0,
                    part.end.position, duration) { Alpha = part });
            }
            if (segments.Count == 0 || !double.IsFinite(branch.slideTime) || !double.IsFinite(branch.slideStartTime))
                throw new FormatException("轨迹或时长无效");
            slides.Add(new((branch.slideStartTime - point.time) * 1000, segments, branch.isSlideBreak,
                segments.Count > 1 && segments[0].Duration == 0) { Alpha = branch, Mine = branch.isMineSlide });
        }
        if (!double.IsFinite(head.holdTime)) throw new FormatException("长按时长无效");
        return new(point.time * 1000, point.notesContent, point.sourcePosition, zone, zone == "C" ? 0 : head.startPosition,
            flags, head.holdTime * 1000, slides)
        {
            Alpha = head,
            Stream = point.streamIndex,
            StreamEach = point.isEachInStream == true
        };
    }

    public static Note ParseNote(string raw, int pos, double time, double beat) =>
        extension.IsMatch(raw) ? ToNote(Point(raw, pos, time, 60000 / beat, 0)) : ParseClassic(raw, pos, time, beat);

    public Chart ParseAlpha(string text, double first = 0) =>
        new AlphaReader(text, Math.Clamp(first, -1e10, 1e10), Limits).Read();
}
