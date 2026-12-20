using MajdataCore;
using MajdataEdit;

namespace MaiEditor;

public readonly record struct AlphaPosition(float Radius, float Tail, float Scale, float TouchProgress, float Judge)
{
    public bool Visible => Scale > 0 && float.IsFinite(Radius) && float.IsFinite(Tail);
}

// 继承轨迹的位移按 Slide 专用 SV 积分。Touch Hold 进度圈仍走实际经过的时长。
public readonly record struct AlphaCarrierFrame(float Progress, float Elapsed, float HoldLength, bool Backward);

public sealed partial class AlphaPlayback
{
    readonly SvController sv = new();
    readonly Dictionary<object, MotionData> motions = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Note, double> carrierBirths = new(ReferenceEqualityComparer.Instance);
    readonly float ringSpeed, holdSpeed, touchSpeed;
    public NoiseZoneTimeline Noise { get; } = new();
    public IReadOnlyList<Note> NoiseNotes { get; } = [];

    // 速度调整后创建新的采样器。只有真正使用动画 HS 的物件会构造专属积分曲线。
    public AlphaPlayback(Chart chart, float rate = 7.5f, float touch = 7.5f, float hold = 0)
    {
        var a = chart.Alpha ?? throw new ArgumentException("需要 Alpha 谱面", nameof(chart));
        ringSpeed = AlphaVisualTiming.ToViewNoteSpeed(rate);
        holdSpeed = hold > 0 ? AlphaVisualTiming.ToViewNoteSpeed(hold) : ringSpeed;
        touchSpeed = touch;
        sv.Load(a.Scroll, (chart.Tempos.FirstOrDefault()?.Time ?? 0) / 1000);
        speeds = new(a.Speeds, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset);
        spawns = new(a.Spawns, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset);
        destroys = new(a.Destinations, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset);
        modes = new(a.SpawnModes, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset);
        bounces = new(a.Bounces, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset);
        sizes = new(a.Sizes, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset, x => x.live);
        opacities = new(a.Opacities, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset, x => x.live);
        angles = new(a.Angles, x => x.streamIndex, x => x.noteType, x => x.time, x => x.reset, x => x.live);
        colors = new(a.Colors, x => x.streamIndex, x => x.noteType, x => x.time, x => x.color == "NULL", x => x.live);
        NoiseNotes = chart.Notes.Where(n => n.Noise).ToArray();
        Noise.Configure(NoiseNotes.Select(n => new NoiseZoneEvent(
            NoiseZoneTimeline.SensorIndex(n.Zone[0], n.Lane), n.Time / 1000, n.Hold / 1000,
            n.Time / 1000 - Motion(n).Birth)));
    }

    sealed class MotionData
    {
        public required string Key;
        public double Birth, Head, Tail, BounceStart;
        public float Speed, Spawn, Destroy, Bounce, Direction, Rate;
        public bool Once;
        public NoteValueTransition? SpawnCurve, DestroyCurve;
        public SpawnCrossingMemo HeadMemo, TailMemo;
    }

    string ScrollKey(Target target)
    {
        int stream = target.Stream;
        string Key(string type) => SvController.MakeCurveKey(stream, type);
        if (target.Mine && sv.HasTypedCurve(Key("mine"))) return Key("mine");
        if (target.Break && sv.HasTypedCurve(Key("break"))) return Key("break");
        if (target.Each && sv.HasTypedCurve(Key("each"))) return Key("each");
        return Key(target.Type);
    }

    MotionData Motion(Note n, Slide? slide = null)
    {
        object obj = (object?)slide ?? n;
        if (motions.TryGetValue(obj, out var old)) return old;
        var target = Target.For(n, slide);
        double at = target.Time;
        bool pad = slide == null && n.Touch;
        float unit = slide != null ? ringSpeed : pad ? touchSpeed : n.IsHold ? holdSpeed : ringSpeed;
        var hs = slide == null ? speeds.At(target) : speeds.Find(n.Stream, "slide", at);
        float rate = hs?.transition?.from ?? hs?.multiplier ?? 1;
        float speed = unit * rate;
        var spawn = spawns.At(target);
        var destroy = destroys.At(target);
        float from = spawn?.transition?.from ?? spawn?.radius ?? AlphaVisualTiming.DefaultSpawnRadius;
        float to = destroy?.transition?.from ?? destroy?.radius ?? AlphaVisualTiming.DefaultDestroyRadius;
        float bounce = bounces.At(target)?.duration ?? 0;
        string key = ScrollKey(target);
        double lead = slide?.Alpha?.suppressSlideGuideStarFade == true ? 0 : 3.926913 / Math.Max(.001, Math.Abs(unit));
        double appeared = slide != null ? at - lead / Math.Max(.001, Math.Abs(rate))
            : pad ? at - sv.GetTouchWarningLead(at, speed, key) : sv.GetRingAppearanceTime(at, speed, from, to, key);
        if (hs?.transition is { } curve)
        {
            double distance = slide != null ? lead : pad ? AlphaVisualTiming.GetTouchMotionDuration(unit)
                : (Math.Abs(to - from) + AlphaVisualTiming.SpawnScaleDistance) / Math.Max(unit, .001f);
            key = sv.CreateBirthSpeedCurve(key, at, distance, curve, (n.Noise ? at : n.End / 1000) + .15, ref appeared, slide != null);
            speed = unit;
        }
        double takeoff = bounce > 0 ? sv.GetBounceStartTime(at, bounce, rate, key) : at;
        return motions[obj] = new()
        {
            Key = key, Speed = speed, Rate = rate, Spawn = from, Destroy = to,
            SpawnCurve = spawn?.transition, DestroyCurve = destroy?.transition,
            Once = modes.At(target)?.mode == SpawnVisualMode.Once,
            Birth = appeared, BounceStart = takeoff, Bounce = bounce,
            Direction = bounce > 0 ? sv.GetBounceDirection(at, rate, key) : 1,
            Head = sv.GetCumulativeScroll(at, key),
            Tail = sv.GetCumulativeScroll((n.Time + n.Hold) / 1000, key)
        };
    }

    public double Appearance(Note note, Slide? slide = null) => note.Carrier ? note.Time : Motion(note, slide).Birth * 1000;

    // TrajectoryCarrierDrop 在谱面拍点才出现。NotePropertyAnimation 使用的是
    // NoteDrop 的初始速度和轨道反推的动画起点，不从显示首帧重新计时。
    double AnimationBirth(Note note, Slide? slide = null)
    {
        if (!note.Carrier) return Motion(note, slide).Birth;
        if (carrierBirths.TryGetValue(note, out double birth)) return birth;
        var target = Target.For(note);
        var route = Target.For(note, note.Slides.FirstOrDefault());
        string key = ScrollKey(route with { Type = "slide" });
        const float defaultSpeed = 7;
        const float spawn = AlphaVisualTiming.DefaultSpawnRadius;
        const float destroy = AlphaVisualTiming.DefaultDestroyRadius;
        bool touch = target.Type is "touch" or "touchhold";
        double at = target.Time;
        birth = touch ? at - sv.GetTouchWarningLead(at, defaultSpeed, key)
            : sv.GetRingAppearanceTime(at, defaultSpeed, spawn, destroy, key);
        if (speeds.At(target)?.transition is { } curve)
        {
            double distance = touch ? AlphaVisualTiming.GetTouchMotionDuration(touchSpeed)
                : (AlphaVisualTiming.GetPathLength(spawn, destroy) + AlphaVisualTiming.SpawnScaleDistance) / ringSpeed;
            sv.CreateBirthSpeedCurve(key, at, distance, curve, at + .15, ref birth);
        }
        return carrierBirths[note] = birth;
    }

    public AlphaCarrierFrame? CarrierAt(Note note, Slide slide, double ms)
    {
        if (!note.Carrier) return null;
        double duration = Math.Max(10, slide.Duration);
        if (ms < note.Time || ms > note.Time + duration) return null;
        double now = ms / 1000, at = note.Time / 1000;
        string key = SvController.MakeCurveKey(note.Stream, "slide");
        float progress = sv.GetTypedOnlyProgress(at, duration / 1000, now, key);
        float length = 0;
        bool backward = false;
        if (note.Alpha!.trajectoryCarrierType == SimaiNoteType.Hold)
        {
            var target = Target.For(note);
            string scroll = ScrollKey(target);
            var hs = speeds.At(target);
            float speed = ringSpeed * (hs?.transition?.from ?? hs?.multiplier ?? 1);
            length = Math.Abs((float)(sv.GetCumulativeScroll(at + note.Hold / 1000, scroll) -
                sv.GetCumulativeScroll(at, scroll)) * speed);
            backward = sv.GetTypedOnlyMultiplier(now, key) < 0;
        }
        return new(progress, (float)((ms - note.Time) / duration), length, backward);
    }

    public AlphaPosition Position(Note n, double ms)
    {
        var m = Motion(n);
        double now = ms / 1000, at = n.Time / 1000;
        double current = sv.GetCumulativeScroll(now, m.Key);
        if (n.Touch)
        {
            float progress = now >= at ? 1 : AlphaVisualTiming.GetTouchWarningProgress(m.Head, current, m.Speed);
            float pad = n.Alpha?.touchRadius ?? 0;
            return new(pad, pad, progress < 0 ? 0 : 1, progress, pad);
        }
        double elapsed = now - m.Birth;
        float spawn = m.SpawnCurve?.Evaluate(elapsed) ?? m.Spawn;
        float destroy = m.DestroyCurve?.Evaluate(elapsed) ?? m.Destroy;
        float Present(double target, ref SpawnCrossingMemo memo, out float size)
        {
            float radius = AlphaVisualTiming.GetVisualRadius(target, current, m.Speed, spawn, destroy);
            bool crossed = AlphaVisualTiming.GetPathPosition(radius, spawn, destroy) >= -AlphaVisualTiming.Epsilon ||
                m.Once && sv.HasEverCrossedSpawn(ref memo, target, m.Speed, now, spawn, m.Key, destroy);
            size = crossed ? 1 : Math.Clamp(AlphaVisualTiming.GetSpawnScale(radius, spawn, destroy), 0, 1);
            return crossed ? radius : spawn;
        }
        float scale = 1;
        float head = now >= at ? destroy : Present(m.Head, ref m.HeadMemo, out scale);
        float tail = !n.IsHold || ms >= n.Time + n.Hold ? destroy : Present(m.Tail, ref m.TailMemo, out _);
        if (m.Bounce > 0 && now < at)
        {
            float p = sv.GetBounceProgress(at, m.Bounce, m.Rate, m.Direction, now, m.Key);
            if (now < m.BounceStart || !m.Once && p < -AlphaVisualTiming.Epsilon) return default;
            head = destroy - m.Direction * (destroy - spawn) * 4 * p * (1 - p);
            scale = 1;
        }
        return new(head, tail, scale, 1, destroy);
    }

    public float SlideFade(Note note, Slide slide, double ms)
    {
        if (note.Carrier) return CarrierAt(note, slide, ms).HasValue ? 1 : 0;
        var m = Motion(note, slide);
        double now = ms / 1000, at = note.Time / 1000;
        if (now >= at) return 1;
        if (now <= m.Birth) return 0;
        if (m.Key.Contains("#hs", StringComparison.Ordinal))
        {
            double origin = sv.GetCumulativeScroll(m.Birth, m.Key);
            double total = m.Head - origin;
            return Math.Abs(total) < .000001 ? 0 :
                (float)Math.Clamp((sv.GetCumulativeScroll(now, m.Key) - origin) / total, 0, 1);
        }
        return (float)Math.Clamp((now - m.Birth) / Math.Clamp(at - m.Birth, .000001, .2), 0, 1);
    }

    public SlideFrame SlideAt(Note note, Slide slide, double ms, double trail = 0, double linger = 0)
    {
        double start = note.Time + slide.Delay;
        double elapsed = ms - start;
        if (elapsed >= 0 && elapsed < slide.Duration)
        {
            string key = SvController.MakeCurveKey(note.Stream, "slide");
            elapsed = slide.Duration * sv.GetTypedOnlyProgress(start / 1000, slide.Duration / 1000, ms / 1000, key);
        }
        return new(elapsed, slide.Duration, trail, linger);
    }
}
