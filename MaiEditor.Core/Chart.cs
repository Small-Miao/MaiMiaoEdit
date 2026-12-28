// 谱面事件以毫秒为单位，保留原始文本位置供局部编辑。
using System.Globalization;
using MajdataCore;
using MajdataEdit;
namespace MaiEditor;

public record Segment(string Shape, int From, int Via, int To, double Duration)
{
    public SlidePathSegmentData? Alpha { get; init; }
}
public record Slide(double Delay, List<Segment> Parts, bool Break, bool Shared)
{
    public SimaiNote? Alpha { get; init; }
    public bool VisualOnly => Alpha?.isFakeSlide == true;
    public bool Each
    {
        get; set;
    }
    public bool Mine
    {
        get; init;
    }
    public double Duration
    {
        get
        {
            double total = 0;
            foreach (var part in Parts)
                total += part.Duration;
            return total;
        }
    }
}
public record Note(double Time, string Raw, int Position, string Zone, int Lane, string Flags, double Hold, List<Slide> Slides)
{
    public SimaiNote? Alpha { get; init; }
    public int Stream { get; init; }
    public bool StreamEach { get; init; }
    public bool Noise => Alpha?.noteType == SimaiNoteType.NoiseZone;
    public bool Carrier => Alpha?.isTrajectoryOnly == true;
    public bool DKey => Alpha?.isDZone == true;
    public bool VisualOnly => Alpha?.isFakeHead == true;
    public bool Touch => Zone.Length > 0;
    public bool Mine => Flags.Contains('m');
    public bool PlayableHead => !Hidden && !Mine && !VisualOnly;
    public IReadOnlyList<Slide> StarPaths { get; set; } = Slides;
    public bool DoubleStar => Star && StarPaths.Count > 1;
    public bool Star => Flags.Contains('$') || Slides.Count > 0 && !Flags.Contains('@');
    public bool Hidden => Flags.AsSpan().IndexOfAny('!', '?') >= 0;
    public bool Each
    {
        get; set;
    }
    public double End
    {
        get
        {
            double length = Hold;
            foreach (var slide in Slides)
                length = Math.Max(length, slide.Delay + slide.Duration);
            return Time + length;
        }
    }
    public bool IsHold => Flags.Contains('h');
    public string Kind => Noise ? "噪域" : Carrier ? "轨迹继承" : Alpha?.isTouchSlide == true ? "Touch Slide" : Touch ? IsHold ? "Touch Hold" : "Touch" : Slides.Count > 0 ? "Slide" : IsHold ? "Hold" : Star ? "Star" : "Tap";
    public double Speed { get; set; } = 1;
}
public record Tempo(double Time, double Bpm, int Position, int Length)
{
    public int Stream { get; init; }
    public double Beat => 60000 / Bpm;
    public double Snap(double ms, int divisor) => Time + Math.Round((ms - Time) * divisor / Beat) * Beat / divisor;
}
public record Cell(double Time, double Step, string Division, int Position, int Length, string Text)
{
    // 曲包和协作协议可接受的最短拍格。事件拆格也遵守同一边界。
    public const double MinimumStepMs = .01;
    public int Stream { get; init; }
    // 尾随注释中也可能有逗号，拆格时沿用解析器确认的分隔位置。
    public int Comma { get; init; } = Position + Length;
}
public record Issue(int Position, string Message)
{
    // 例如 MissingEnd 是文件处理所需的稳定标识，显示时才翻译。
    public string DisplayMessage => Ui.Tr(Message);
}
public interface ITimingMap
{
    Tempo At(double ms);
}
public interface ISimaiCodec
{
    Chart Parse(string text, double first = 0);
}
public interface IPreviewClock
{
    double Time
    {
        get;
    }
    void Seek(double time);
}
public interface IEditCommand
{
    string Apply(string source);
}
public class Chart : ITimingMap
{
    public AlphaTimeline? Alpha { get; set; }
    public List<Note> Notes { get; } = [];
    public List<Cell> Cells { get; } = [];
    public List<Issue> Errors { get; } = [];
    public List<Tempo> Tempos { get; } = [];
    public int? EndPosition { get; set; }
    public string EndDivision { get; set; } = "4";
    // 主谱和各独立流内部按时间递增，同拍最后一条 BPM 生效。
    public int TempoAfter(double time)
    {
        int lo = 0, hi = Tempos.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (Tempos[mid].Time <= time) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    public int CellAt(double time)
    {
        int lo = 0, hi = Cells.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (Cells[mid].Time <= time) lo = mid + 1;
            else hi = mid;
        }
        return lo - 1;
    }

    public Tempo At(double ms) => Tempos.Count == 0 ? new(0, 120, 0, 0) : Tempos[Math.Max(0, TempoAfter(ms + .00001) - 1)];
    public double End
    {
        get
        {
            double end = Notes.Count == 0 ? 0 : double.NegativeInfinity;
            foreach (var note in Notes)
                end = Math.Max(end, note.End);
            return Math.Max(Math.Max(Alpha?.End ?? 0, Cells.LastOrDefault()?.Time ?? 0), end);
        }
    }
    public static string Number(double n) => n.ToString("0.############", CultureInfo.InvariantCulture);
}
