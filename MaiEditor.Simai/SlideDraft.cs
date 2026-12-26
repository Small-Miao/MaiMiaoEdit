namespace MaiEditor;

// 绘制中的轨迹独立于文档，整条 Slide 只产生一条撤销记录。
public sealed class SlideDraft
{
    readonly List<Segment> segments = [];
    public IReadOnlyList<Segment> Segments => segments;
    public int Start
    {
        get; private set;
    }
    public double Time
    {
        get; private set;
    }
    public int Via
    {
        get; private set;
    }
    public int Last => segments.Count > 0 ? segments[^1].To : Start;
    public bool Active => Start != 0;
    public bool Complete => segments.Count > 0 && Via == 0;

    public static string Token(Segment s) => s.Shape + (s.Via == 0 ? "" : s.Via.ToString()) + s.To;

    public Segment Next(int lane, string shape)
    {
        int d = (lane - Last + 8) % 8;
        if (shape == "auto")
            shape = d switch
            {
                1 or 7 => "^",
                0 => "v",
                _ => "-"
            };
        if ((shape == "w" && segments.Count > 0) || segments.Any(s => s.Shape == "w"))
            throw new FormatException(Ui.Tr("扇形 Slide 请单独绘制"));
        if (shape == "V" && Via == 0)
            throw new FormatException(Ui.Tr("请先选择折返点"));
        var s = new Segment(shape, Last, shape == "V" ? Via : 0, lane, 1);
        Codec.ParseNote(Last + Token(s) + "[4:1]", 0, 0, 500);
        return s;
    }

    public void Add(int lane, string shape, double time)
    {
        if (lane is < 1 or > 8)
            throw new FormatException(Ui.Tr("无效键位"));
        if (!Active)
        {
            Start = lane;
            Time = time;
            return;
        }
        if (shape == "V" && Via == 0)
        {
            if (Math.Abs(Last - lane) is not (2 or 6))
                throw new FormatException(Ui.Tr("折返点应距上一点两个键位"));
            Via = lane;
            return;
        }
        var s = Next(lane, shape);
        segments.Add(s);
        Via = 0;
    }

    public void Undo()
    {
        if (Via != 0)
            Via = 0;
        else if (segments.Count > 0)
        {
            Via = segments[^1].Via;
            segments.RemoveAt(segments.Count - 1);
        }
        else
            Clear();
    }
    public void Clear()
    {
        Start = Via = 0;
        segments.Clear();
    }
    public string Build(string flags, string length)
    {
        if (!Complete)
            throw new FormatException(Ui.Tr("请补齐轨迹终点"));
        string raw = Start + flags + string.Concat(segments.Select(Token)) + "[" + length + "]";
        Codec.ParseNote(raw, 0, Time, 500);
        return raw;
    }
}
