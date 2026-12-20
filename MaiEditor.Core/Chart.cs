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
    public double Duration => Parts.Sum(s => s.Duration);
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
    public bool Hidden => Flags.IndexOfAny(['!', '?']) >= 0;
    public bool Each
    {
        get; set;
    }
    public double End => Time + Math.Max(Hold, Slides.Select(s => s.Delay + s.Duration).DefaultIfEmpty().Max());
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
    public int Stream { get; init; }
    // 尾随注释中也可能有逗号，拆格时沿用解析器确认的分隔位置。
    public int Comma { get; init; } = Position + Length;
}
public record Issue(int Position, string Message);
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
    public Tempo At(double ms) => Tempos.LastOrDefault(p => p.Time <= ms + .00001) ?? Tempos.FirstOrDefault() ?? new(0, 120, 0, 0);
    public double End => Math.Max(Math.Max(Alpha?.End ?? 0, Cells.LastOrDefault()?.Time ?? 0), Notes.Select(n => n.End).DefaultIfEmpty().Max());
    public static string Number(double n) => n.ToString("0.############", CultureInfo.InvariantCulture);
}
