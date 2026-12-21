// 状态查询规则对应 MajdataViewAlpha 的 JsonDataLoader 和 NotePropertyAnimation。
// 以时间二分查找，暂停、循环、拖动和审阅切换无需重放历史帧。
using System.Globalization;
using System.Numerics;
using MajdataCore;
using MajdataEdit;

namespace MaiEditor;

public readonly record struct AlphaStyle(Vector2 Size, float Opacity, float Angle, Vector4 Tint, bool Grayscale = false)
{
    public static readonly AlphaStyle Normal = new(Vector2.One, 1, 0, Vector4.Zero);
    public static Vector4 ParseColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Vector4.Zero;
        var text = value.AsSpan().TrimStart('#');
        if (text.Length is not (6 or 8) || !uint.TryParse(text, NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out var rgb)) return Vector4.Zero;
        float alpha = text.Length == 8 ? (rgb & 255) / 255f : 1;
        if (text.Length == 8) rgb >>= 8;
        return new((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
    }
}

public sealed partial class AlphaPlayback
{
    static string CarrierType(SimaiNote carrier) => carrier.isForceStar ? "star" : carrier.trajectoryCarrierType switch
    {
        SimaiNoteType.Hold => "hold",
        SimaiNoteType.Touch => "touch",
        SimaiNoteType.TouchHold => "touchhold",
        _ => "tap"
    };

    readonly record struct Target(int Stream, string Type, double Time, bool Mine, bool Break, bool Each)
    {
        public static Target For(Note n, Slide? slide = null) => new(n.Stream,
            slide != null ? "slide" : n.Carrier ? CarrierType(n.Alpha!) : n.Noise ? "blockarea" : n.Touch ? n.IsHold ? "touchhold" : "touch" :
            n.IsHold ? "hold" : n.Star ? "star" : "tap", n.Time / 1000,
            slide?.Mine ?? n.Mine, slide?.Break ?? n.Flags.Contains('b'), n.StreamEach && !n.Noise);
    }

    // 每一流、目标、实时标记组成独立通道。NULL 停止本通道，从低优先级通道取值。
    sealed class Tracks<T> where T : class
    {
        readonly Dictionary<(int Stream, string Type, bool Live), T[]> values;
        readonly Func<T, double> time;
        readonly Func<T, bool> reset;
        public Tracks(IEnumerable<T> items, Func<T, int> stream, Func<T, string?> type,
            Func<T, double> time, Func<T, bool> reset, Func<T, bool>? live = null)
        {
            this.time = time;
            this.reset = reset;
            values = items.GroupBy(x => (stream(x), type(x)?.ToLowerInvariant() ?? "", live?.Invoke(x) ?? false))
                .ToDictionary(x => x.Key, x => x.ToArray());
        }

        public T? Find(int stream, string type, double at, bool live = false)
        {
            if (!values.TryGetValue((stream, type, live), out var list)) return null;
            int lo = 0, hi = list.Length;
            while (lo < hi)
            {
                int middle = (lo + hi) >> 1;
                if (time(list[middle]) <= at + 1e-7) lo = middle + 1;
                else hi = middle;
            }
            return lo == 0 || reset(list[lo - 1]) ? null : list[lo - 1];
        }

        public T? At(Target target, double? now = null, bool global = true, bool color = false)
        {
            if (values.Count == 0) return null;
            int stream = target.Stream;
            T? Typed(double at, bool live)
            {
                var mine = target.Mine ? Find(stream, "mine", at, live) : null;
                if (mine != null || color && target.Mine) return mine;
                return (target.Break ? Find(stream, "break", at, live) : null)
                    ?? (target.Each ? Find(stream, "each", at, live) : null)
                    ?? Find(stream, target.Type, at, live)
                    ?? (color && target.Type == "star" ? Find(stream, "tap", at, live) : null);
            }
            var value = (now.HasValue ? Typed(now.Value, true) : null) ?? Typed(target.Time, false);
            if (value != null || !global || color && target.Mine) return value;
            return (now.HasValue ? Find(stream, "", now.Value, true) : null) ?? Find(stream, "", target.Time);
        }
    }

    readonly Tracks<SpeedChange> speeds;
    readonly Tracks<SpawnChange> spawns;
    readonly Tracks<DestroyChange> destroys;
    readonly Tracks<SpawnModeChange> modes;
    readonly Tracks<BounceChange> bounces;
    readonly Tracks<SizeChange> sizes;
    readonly Tracks<AlphaChange> opacities;
    readonly Tracks<AngleChange> angles;
    readonly Tracks<ColorChange> colors;

    public AlphaStyle Style(Note note, double ms, Slide? slide = null, bool guide = false)
    {
        if (defaultStyle)
            return (note.Carrier ? note.Mine : slide?.Mine ?? note.Mine)
                ? AlphaStyle.Normal with { Grayscale = true } : AlphaStyle.Normal;
        // 借轨只改变运动，外观按被承载的物件和头部修饰符查找。
        var target = Target.For(note, note.Carrier ? null : slide);
        if (guide && !note.Carrier) target = target with { Type = "slidestar" };
        double now = ms / 1000;
        double elapsed = now - AnimationBirth(note, slide);
        var size = sizes.At(target, now, target.Type is not ("slide" or "blockarea"));
        var alpha = opacities.At(target, now, target.Type != "blockarea");
        var angle = angles.At(target, now, target.Type is not ("slide" or "slidestar" or "blockarea"));
        var color = colors.At(target, now, target.Type != "blockarea", true);
        var scale = Vector2.One;
        if (size != null)
        {
            double t = size.live ? now - size.time : elapsed;
            scale = size.transition is { } curve
                ? new(curve.Evaluate(t), curve.EvaluateY(t))
                : new(size.scaleX == 0 ? size.scale : size.scaleX, size.scaleY == 0 ? size.scale : size.scaleY);
        }
        float opacity = alpha?.transition?.Evaluate(alpha.live ? now - alpha.time : elapsed) ?? alpha?.alpha ?? 1;
        float rotation = angle?.transition?.Evaluate(angle.live ? now - angle.time : elapsed) ?? angle?.angle ?? 0;
        var tint = AlphaStyle.ParseColor(color?.color);
        if (color?.transition is { } fade)
        {
            double t = color.live ? now - color.time : elapsed;
            var (r, g, b) = fade.EvaluateColor(t);
            tint = Vector4.Clamp(new(r, g, b, fade.fromUntinted ? fade.Progress(t) : 1), Vector4.Zero, Vector4.One);
        }
        return new(Vector2.Clamp(scale, new(-64), new(64)), Math.Clamp(opacity, 0, 1), rotation % 360, tint, target.Mine && tint.W == 0);
    }

    // 噪域的无染色基准是红色。从原色开始的过渡只影响生效区，预警沿用默认的暖红色。
    public (Vector2 Size, Vector4 Color, bool Custom) NoiseStyle(Note note, double ms)
    {
        var style = Style(note, ms);
        var change = colors.At(Target.For(note), ms / 1000, false, true);
        var red = new Vector4(1, 0, 0, 1);
        bool custom = !string.IsNullOrEmpty(change?.color) && change?.transition?.fromUntinted != true;
        var tint = style.Tint;
        Vector4 color = custom ? tint : Vector4.Lerp(red, new(tint.X, tint.Y, tint.Z, 1), tint.W);
        color.W *= style.Opacity;
        return (style.Size, color, custom);
    }

    public float LineOpacity(Note note, double ms)
    {
        if (defaultOpacity) return 1;
        double now = ms / 1000;
        var value = opacities.Find(note.Stream, "tapline", now, true) ??
            opacities.Find(note.Stream, "tapline", note.Time / 1000) ?? opacities.At(Target.For(note), now);
        if (value == null) return 1;
        return Math.Clamp(value.transition?.Evaluate(now - (value.live ? value.time : AnimationBirth(note))) ?? value.alpha, 0, 1);
    }
}
