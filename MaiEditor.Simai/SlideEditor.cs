using static MaiEditor.Chart;
namespace MaiEditor;

// 一次双击到确认之间只修改局部状态。每个快照保留完整词元，撤销不丢失自定义写法。
public sealed class SlideEditor
{
    sealed record State(Note Note, int Branch, int Part, bool[] Unified);
    readonly Stack<State> undo = [], redo = [];
    readonly Func<Segment, double> length;
    State state;
    public Note Original { get; }
    public Note Current => state.Note;
    public int Branch => state.Branch;
    public int Part => state.Part;
    public Slide Path => Current.Slides[Branch];
    public Segment Section => Path.Parts[Part];
    public double Beat { get; }
    public int Divisor { get; }
    public bool Unified => state.Unified[Branch];
    public bool Changed => Original.Raw != Current.Raw;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public SlideEditor(Note note, double beat, int divisor, Func<Segment, double> measure)
    {
        if (note.Slides.Count == 0 || !(beat > 0) || divisor < 1)
            throw new FormatException(Ui.Tr("请选择有效的 Slide"));
        Original = note;
        Beat = beat;
        Divisor = divisor;
        length = s => Math.Max(1e-6, measure(s with { Duration = 1 }));
        state = new(note, 0, 0, note.Slides.Select(s => s.Shared || s.Parts.Count == 1).ToArray());
    }

    public void Select(int branch, int part = 0)
    {
        if ((uint)branch >= Current.Slides.Count || (uint)part >= Current.Slides[branch].Parts.Count)
            throw new FormatException(Ui.Tr("分支或段落已改变"));
        state = state with { Branch = branch, Part = part };
    }
    public void Undo(bool forward = false)
    {
        var from = forward ? redo : undo;
        if (!from.TryPop(out var previous))
            return;
        (forward ? undo : redo).Push(state);
        state = previous;
    }

    void Apply(string raw, int branch, int part, bool[]? modes = null)
    {
        var parsed = Codec.ParseNote(raw, Original.Position, Original.Time, Beat);
        parsed.Speed = Original.Speed;
        if (raw == Current.Raw && (modes == null || modes.SequenceEqual(state.Unified)))
            return;
        undo.Push(state);
        redo.Clear();
        state = new(parsed, branch, part, modes ?? state.Unified);
    }

    string Head => Current.Lane + Current.Flags;
    string[] Branches => Current.Raw[Head.Length..].Split('*');
    public void EditNode(SlideNode node, int lane, string? shape = null) =>
        Apply(Codec.EditNode(Current, node, lane, shape), node.Kind == NodeKind.Start ? Branch : node.Branch,
            node.Kind == NodeKind.Start ? Part : node.Part);
    public void SetFlag(char flag, bool enabled) => Apply(Codec.SetFlag(Current, flag, enabled), Branch, Part);
    public void SetHeadFlags(string flags)
    {
        if (flags.Any(c => !"bxm$@!?".Contains(c)))
            throw new FormatException(Ui.Tr("无效星头修饰符"));
        Apply(Current.Lane + flags + Current.Raw[Head.Length..], Branch, Part);
    }
    public void ReplaceRaw(string raw)
    {
        var note = Codec.ParseNote(raw.Trim(), Original.Position, Original.Time, Beat);
        if (note.Slides.Count == 0)
            throw new FormatException(Ui.Tr("草稿必须保留至少一条 Slide"));
        if (note.Raw == Current.Raw)
            return;
        Apply(note.Raw, 0, 0, note.Slides.Select(s => s.Shared || s.Parts.Count == 1).ToArray());
    }
    public void SetDelay(double beats) => Apply(SlideTiming.SetDelay(Current, Branch, Snap(beats, true), Beat), Branch, Part);
    public void SetBreak(bool enabled) => Apply(Codec.SetPathFlag(Current, Branch, 'b', enabled), Branch, Part);
    public void SetMine(bool enabled) => Apply(Codec.SetPathFlag(Current, Branch, 'm', enabled), Branch, Part);

    double Snap(double beats, bool zero = false)
    {
        if (!double.IsFinite(beats) || beats < 0 || (!zero && beats == 0))
            throw new FormatException(Ui.Tr("请填写有效的拍数"));
        return Math.Max(zero ? 0 : 1, Math.Round(beats * Divisor, MidpointRounding.AwayFromZero)) * Beat / Divisor;
    }
    string Span(double duration)
    {
        string result = SlideTiming.Span(duration, Beat, Divisor);
        if (!result.StartsWith('#'))
            return result;
        // 优先保留其他常见细分上的整拍比例。
        for (int d = 1; d <= 192; d++)
        {
            result = SlideTiming.Span(duration, Beat, d);
            if (!result.StartsWith('#'))
                return result;
        }
        return result;
    }

    // 新增、移动或删除首段时，等待前缀随整条分支迁移，保留原有独立 BPM。
    string FirstSpan(string span, double delay)
    {
        if (Math.Abs(Codec.SpanDelay(span, Beat) - delay) < .00001)
            return span;
        return Number(delay / 1000) + "##" + span.Split("##")[^1].TrimStart('#');
    }
    public readonly record struct Piece(Segment Curve, string Timing);
    List<Piece> Parts()
    {
        var tags = Codec.BranchTimes(Branches[Branch]);
        return Path.Parts.Select((s, i) => new Piece(s, tags[i])).ToList();
    }
    public Piece CopyPart() => Unified ? new(Section with { Duration = PartDuration(Part) }, Span(PartDuration(Part))) : Parts()[Part];

    public double PartDuration(int i)
    {
        if (!Unified)
            return Path.Parts[i].Duration;
        return Path.Duration * length(Path.Parts[i]) / Path.Parts.Sum(length);
    }
    string Build(IReadOnlyList<Piece> parts, bool unified, double delay, string total, bool br, bool mine)
    {
        if (parts.Count == 0)
            throw new FormatException(Ui.Tr("分支至少保留一段"));
        if (parts.Count > 1 && parts.Any(p => p.Curve.Shape == "w"))
            throw new FormatException(Ui.Tr("扇形 Slide 请单独作为一条分支"));
        var path = new System.Text.StringBuilder();
        for (int i = 0; i < parts.Count; i++)
        {
            path.Append(SlideDraft.Token(parts[i].Curve));
            if (unified && i != parts.Count - 1)
                continue;
            string tag = unified ? total : parts[i].Timing;
            if (tag == "")
                tag = Span(parts[i].Curve.Duration);
            if (i == 0 || unified)
                tag = FirstSpan(tag, delay);
            else if (tag.Contains("##"))
            {
                tag = tag.Split("##")[^1];
                if (!tag.Contains(':') && !tag.Contains('#'))
                    tag = "#" + tag;
            }
            path.Append('[').Append(tag).Append(']');
        }
        return path + (br ? "b" : "") + (mine ? "m" : "");
    }

    void Replace(List<Piece> parts, int selection, bool? mode = null, string? total = null, int? start = null)
    {
        var paths = Branches;
        bool[] modes = [.. state.Unified];
        modes[Branch] = mode ?? Unified;
        paths[Branch] = Build(parts, modes[Branch], Path.Delay,
            total ?? (Unified ? Parts()[^1].Timing : Span(Path.Duration)), Path.Break, Path.Mine);
        Apply((start ?? Current.Lane) + Current.Flags + string.Join("*", paths), Branch, selection, modes);
    }

    // 按弧长比例取最接近的网格边界。网格格数不足时保留原时长，防止零长度段。
    double[] Distribute(IReadOnlyList<Segment> parts, double duration, bool preserveTiming = false)
    {
        double Weight(Segment s) => preserveTiming ? s.Duration : length(s);
        double sum = parts.Sum(Weight), elapsed = 0, weight = 0;
        double step = Beat / Divisor;
        bool grid = duration + .00001 >= parts.Count * step;
        var result = new double[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            weight += Weight(parts[i]);
            double next = i == parts.Count - 1 ? duration : weight / sum * duration;
            if (grid && i < parts.Count - 1)
                next = Math.Clamp(Math.Round(next / step, MidpointRounding.AwayFromZero) * step, elapsed + step,
                    Math.Max(elapsed + step, duration - (parts.Count - i - 1) * step));
            result[i] = next - elapsed;
            elapsed = next;
        }
        return result;
    }

    public void SetUnified(bool unified)
    {
        if (unified == Unified)
            return;
        if (Path.Parts.Count == 1)
        {
            bool[] modes = [.. state.Unified];
            modes[Branch] = unified;
            Apply(Current.Raw, Branch, Part, modes);
            return;
        }
        var parts = Parts();
        if (!unified)
        {
            double[] spans = Distribute(Path.Parts, Path.Duration);
            for (int i = 0; i < parts.Count; i++)
                parts[i] = parts[i] with { Timing = Span(spans[i]) };
        }
        Replace(parts, Part, unified);
    }

    public void SetDuration(double beats, bool total = false)
    {
        double value = Snap(beats);
        var parts = Parts();
        if (total && Unified)
            Replace(parts, Part, true, Span(value));
        else if (total || Unified)
        {
            var times = Distribute(Path.Parts, total ? value : Path.Duration, total && !Unified);
            if (!total)
                times[Part] = value;
            for (int i = 0; i < parts.Count; i++)
                parts[i] = parts[i] with { Timing = Span(times[i]) };
            Replace(parts, Part, false);
        }
        else
        {
            parts[Part] = parts[Part] with { Timing = Span(value) };
            Replace(parts, Part);
        }
    }

    public void DuplicateBranch()
    {
        var paths = Branches;
        Apply(Current.Raw + "*" + paths[Branch], paths.Length, Part, [.. state.Unified, Unified]);
    }
    public void AddBranch(IReadOnlyList<Segment> segments, double beats = 1)
    {
        var pieces = segments.Select(s => new Piece(s, "")).ToList();
        string path = Build(pieces, true, Path.Delay, Span(Snap(beats)), false, false);
        Apply(Current.Raw + "*" + path, Current.Slides.Count, 0, [.. state.Unified, true]);
    }
    public void DeleteBranch()
    {
        if (Current.Slides.Count == 1)
            throw new FormatException(Ui.Tr("至少保留一条分支。如需删除整个 Slide，请退出编辑后删除"));
        var paths = Branches.ToList();
        paths.RemoveAt(Branch);
        Apply(Head + string.Join("*", paths), Math.Min(Branch, paths.Count - 1), 0,
            state.Unified.Where((_, i) => i != Branch).ToArray());
    }

    public static Segment Connect(int from, int to)
    {
        int delta = (to - from + 8) % 8;
        return new(delta switch { 0 => "v", 1 or 7 => "^", _ => "-" }, from, 0, to, 1);
    }
    public sealed class InvalidConnection(Segment proposal) : FormatException(Ui.Tr("下一段无法衔接，请选择新的连接方式"))
    {
        public Segment Proposal => proposal;
    }
    static void Reconnect(List<Piece> parts, int index, int from, Segment? bridge)
    {
        if (index == parts.Count)
            return;
        var part = parts[index];
        var next = bridge ?? part.Curve with { From = from };
        try
        {
            Codec.ParseNote(from + SlideDraft.Token(next) + "[4:1]", 0, 0, 500);
        }
        catch (FormatException) when (bridge == null)
        {
            throw new InvalidConnection(Connect(from, next.To));
        }
        parts[index] = part with { Curve = next };
    }
    public void Insert(int index, IReadOnlyList<Segment> segments, Segment? bridge = null, Piece? copy = null)
    {
        if (segments.Count == 0 || (uint)index > Path.Parts.Count)
            throw new FormatException(Ui.Tr("请先绘制新段"));
        int from = index == 0 ? Current.Lane : Path.Parts[index - 1].To;
        var parts = Parts();
        foreach (var segment in segments)
        {
            int shift = from - segment.From;
            var next = segment with
            {
                From = from, To = Codec.RotateLane(segment.To, shift),
                Via = segment.Via == 0 ? 0 : Codec.RotateLane(segment.Via, shift),
                Shape = Codec.RemapShape(segment.Shape, segment.From, from, false)
            };
            parts.Insert(index++, new(next, copy?.Timing ?? Span(Beat)));
            from = next.To;
        }
        Reconnect(parts, index, from, bridge);
        Replace(parts, index - 1);
    }
    public void Delete(bool following = false, Segment? bridge = null)
    {
        var parts = Parts();
        int index = following ? Part + 1 : Part;
        if (index == parts.Count)
            return;
        if (parts.Count == 1)
        {
            DeleteBranch();
            return;
        }
        parts.RemoveRange(index, following ? parts.Count - index : 1);
        Reconnect(parts, index, index == 0 ? Current.Lane : parts[index - 1].Curve.To, bridge);
        Replace(parts, Math.Min(index, parts.Count - 1));
    }
    public (Segment First, Segment Second) SplitPreview(int via)
    {
        if (via is < 1 or > 8 || via == Section.From || via == Section.To || Section.Shape == "w")
            throw new FormatException(Ui.Tr("请在其他外圈键位拆分普通轨迹"));
        int from = Section.From, to = Section.To;
        if (Section.Shape is "<" or ">" or "^")
        {
            int direction = Section.Shape == "^" ? ((to - from + 8) % 8 < 4 ? 1 : -1)
                : Codec.RemapShape(Section.Shape, from, 1, false) == ">" ? 1 : -1;
            int Steps(int lane) => ((lane - from) * direction + 7) % 8 + 1;
            if (Steps(via) < Steps(to))
            {
                string Arc(int lane) => Codec.RemapShape(direction == 1 ? ">" : "<", 1, lane, false);
                return (new(Arc(from), from, 0, via, 1), new(Arc(via), via, 0, to, 1));
            }
        }
        return (Connect(from, via), Connect(via, to));
    }
    public void Split(int via)
    {
        var (a, b) = SplitPreview(via);
        var parts = Parts();
        var times = Distribute([a, b], Unified ? Path.Duration : Section.Duration);
        parts.RemoveAt(Part);
        parts.InsertRange(Part, [new(a, Span(times[0])), new(b, Span(times[1]))]);
        Replace(parts, Part + 1);
    }
    public void Reverse()
    {
        int end = Path.Parts[^1].To;
        if (Current.Slides.Count > 1 && end != Current.Lane)
            throw new FormatException(Ui.Tr("多分支共用起点，只有回到起点的分支可独立反向"));
        var parts = Parts();
        parts.Reverse();
        for (int i = 0; i < parts.Count; i++)
        {
            var s = parts[i].Curve;
            if (s.Shape == "V" && Math.Abs(s.Via - s.To) is not (2 or 6))
                throw new FormatException(Ui.Tr("反向后的 V 折返点距离不合法，请先拆分"));
            // S/Z 的两端相隔半圈，交换起终点后同一形状恰好沿原轨迹返回。
            string shape = s.Shape is "s" or "z" ? s.Shape : Codec.RemapShape(s.Shape, s.From, s.To, true);
            parts[i] = parts[i] with
            {
                Curve = s with { From = s.To, To = s.From, Shape = shape }
            };
        }
        Replace(parts, parts.Count - 1 - Part, start: end);
    }
}

public sealed partial class Codec
{
    internal static double SpanDelay(string span, double beat)
    {
        Duration(span, beat, out var delay);
        return delay;
    }
    internal static string[] BranchTimes(string branch) =>
        segment.Matches(branch).Select(m => m.Groups["dur"].Value).ToArray();
}
