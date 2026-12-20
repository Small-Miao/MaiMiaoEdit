using System.Globalization;
using System.Numerics;
using MajdataCore;
using MajdataEdit;

namespace MaiEditor;

public readonly record struct CaptionFrame(SubtitleChange Caption, string Text, float Opacity);
public readonly record struct AlphaEffect(float Amount, EffectChange? Event);
public readonly record struct DiscDisplay(int Style, Vector4 Color, float Opacity, float Overlay, float? Expansion,
    float JudgeInfo, float ComboInfo, float JudgeText, float Inner, float Outer, EditorComboIndicator Combo)
{
    public static DiscDisplay Normal => new(1, Vector4.One, 1, 0, null, 1, 1, 1, 1, 1, EditorComboIndicator.None);
}

// 合成时刻由音乐时钟提供，不依赖帧率。相同索引的新字幕会终止旧字幕，短字幕结束后也不回退。
public sealed partial class AlphaScreen
{
    readonly Dictionary<string, EffectTrack> effects = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DisplayChange[]> tracks;
    readonly Dictionary<string, LevelTrack> levels = [];
    readonly LineTint[] lineColors;
    readonly DisplayChange?[] visibleStyles;
    readonly SubtitleChange[][] captions;
    readonly Dictionary<int, (string Source, int[] Starts)> typewriter = [];
    readonly Dictionary<string, AlphaEffect> sampled = new(StringComparer.OrdinalIgnoreCase);

    public AlphaScreen(AlphaTimeline a)
    {
        foreach (var group in a.Effects.GroupBy(e => e.effect))
        {
            string key = group.Key;
            bool triangular = key is "Flash" or "Vignette" or "Zoom" or "Hue" or "Tint" or "Move" or "Rotate" or "Shake"
                || AlphaExtraFilters.All.Any(f => f.Canonical == key);
            effects.Add(key, new(group.ToList(), triangular));
            if (key == "Kaleidoscope")
                effects.Add("KaleidoscopeBlend", new(group.Select(e => new EffectChange
                {
                    time = e.time, intensity = 1, duration = e.duration, stateful = e.stateful,
                    enabled = e.enabled, transition = e.transition, attack = e.attack,
                    holdTime = e.holdTime, release = e.release
                }).ToList(), true));
            if (key is "Rotate" or "Move")
                effects.Add(key + "PV", new(group.Select(e => e.rotatePV || e.movePV ? e :
                    new EffectChange { time = e.time, stateful = e.stateful, transition = e.transition }).ToList(), true));
        }
        tracks = a.Displays.GroupBy(d => d.property).ToDictionary(g => g.Key, g => g.ToArray());
        foreach (var (property, changes) in tracks)
            if (property is "ShowJudgeInfo" or "ShowComboInfo" or "ShowJudgeText" or "InnerBrightness" or "OuterBrightness")
                levels.Add(property, new(changes, static value => Math.Clamp(value, 0, 1)));

        var styles = tracks.GetValueOrDefault("JudgeLineStyle") ?? [];
        levels.Add("Line", new(styles, static value => value == 0 ? 0 : 1));
        levels.Add("Overlay", new(styles, static value => value == 2 ? 1 : 0));
        // 淡出到 0 时沿用最后一张可见图案。Default 恢复当前预览设置。
        visibleStyles = new DisplayChange?[styles.Length];
        DisplayChange? last = null;
        for (int i = 0; i < styles.Length; i++)
        {
            if (styles[i].resetToDefault || styles[i].target != 0) last = styles[i];
            visibleStyles[i] = last;
        }
        var tints = new List<LineTint>();
        foreach (var color in a.Colors.Where(e => string.Equals(e.noteType, "judgeline", StringComparison.OrdinalIgnoreCase)))
        {
            var from = tints.Count == 0 ? Vector4.One : tints[^1].At(color.time);
            var to = string.IsNullOrEmpty(color.color) || color.color.Equals("NULL", StringComparison.OrdinalIgnoreCase)
                ? Vector4.One : AlphaStyle.ParseColor(color.color);
            // 判定线的透明度由 JUDGELINE 单独控制。
            to.W = 1;
            tints.Add(new(color.time, color.duration, from, to));
        }
        lineColors = tints.ToArray();
        captions = a.Captions.GroupBy(t => t.index).OrderBy(g => g.Key).Select(g => g.ToArray()).ToArray();
    }

    public AlphaEffect this[string name] => sampled.GetValueOrDefault(name);
    public float Value(string name) => this[name].Amount;
    public double Time { get; private set; }
    public float BackgroundDim { get; set; }
    public DiscDisplay InitialDisplay { get; set; } = DiscDisplay.Normal;
    public DiscDisplay Display { get; private set; } = DiscDisplay.Normal;
    public bool PrepareTrail => effects.TryGetValue("Trail", out var track) && track.IsUpcoming((float)Time, .5f);
    public Vector2 ShakeOffset { get; private set; }
    public Vector2 ScreenMirrorAxis { get; private set; }
    public bool HasEffects => effects.Count != 0;
    public Vector2 Offset { get; private set; }
    public Vector2 VideoOffset { get; private set; }
    public List<CaptionFrame> Text { get; } = [];
    public void Seek(double ms)
    {
        Time = ms / 1000;
        foreach (var (name, track) in effects)
        {
            float amount = track.Evaluate((float)Time, out var source);
            sampled[name] = new(amount, source);
        }
        ShakeOffset = AlphaShake.At((float)Time, this["Shake"]);
        var flip = this["Flip"].Event;
        ScreenMirrorAxis = flip?.flipNotesOnly == false ? MirrorAxis(flip.paramA) : default;
        Offset = Move("Move");
        VideoOffset = Move("MovePV");
        Display = SampleDisplay();
        Text.Clear();
        foreach (var group in captions)
        {
            int index = Last(group, Time, static c => c.time);
            if (index < 0) continue;
            var caption = group[index];
            double elapsed = Math.Max(0, Time - caption.time);
            if (caption.text == "" || caption.duration >= 0 && elapsed > caption.duration) continue;
            float progress = caption.transition <= 0 ? 1 : (float)Math.Clamp(elapsed / caption.transition, 0, 1);
            string message = caption.text;
            bool type = caption.style.Equals("Typewriter", StringComparison.OrdinalIgnoreCase);
            if (type && progress < 1)
            {
                if (!typewriter.TryGetValue(caption.index, out var cached) || cached.Source != message)
                    typewriter[caption.index] = cached = (message, StringInfo.ParseCombiningCharacters(message));
                int[] characters = cached.Starts;
                int count = (int)Math.Ceiling(progress * characters.Length);
                if (count < characters.Length) message = message[..characters[count]];
            }
            if (message.Length > 0) Text.Add(new(caption, message, type ? 1 : progress));
        }
    }

    // 屏幕滤镜使用左下原点。物件坐标与鼠标位置使用左上原点。
    public static Vector2 MirrorAxis(float degrees)
    {
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(degrees % 180f));
        return new(cos, sin);
    }

    public static Vector2 MirrorPoint(Vector2 offset, Vector2 axis)
    {
        if (axis == default) return offset;
        var yDown = new Vector2(axis.X, -axis.Y);
        return 2 * Vector2.Dot(offset, yDown) * yDown - offset;
    }

    static int Last<T>(IReadOnlyList<T> items, double now, Func<T, double> at)
    {
        int lo = 0, hi = items.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (at(items[mid]) <= now + .0000001) lo = mid + 1;
            else hi = mid;
        }
        return lo - 1;
    }

    Vector2 Move(string key)
    {
        if (!effects.TryGetValue(key, out var value)) return default;
        value.EvaluateVector((float)Time, out var x, out var y);
        return new(x, y);
    }

    static float Progress(double now, double at, float duration) =>
        duration <= 0 ? 1 : (float)Math.Clamp((now - at) / duration, 0, 1);

    readonly record struct LineTint(double Time, float Duration, Vector4 From, Vector4 To)
    {
        public Vector4 At(double time) => Vector4.Lerp(From, To, Progress(time, Time, Duration));
    }

    // 分别存储默认设置的权重和固定值，允许拖回任意时刻或修改设置，无需每帧重跑历史事件。
    sealed class LevelTrack
    {
        readonly record struct Segment(double Time, float Duration, Vector2 From, Vector2 To)
        {
            public Vector2 At(double time) => Vector2.Lerp(From, To, Progress(time, Time, Duration));
        }

        readonly Segment[] segments;
        public LevelTrack(DisplayChange[] changes, Func<float, float> convert)
        {
            segments = new Segment[changes.Length];
            for (int i = 0; i < changes.Length; i++)
            {
                var change = changes[i];
                var from = i == 0 ? Vector2.UnitX : segments[i - 1].At(change.time);
                var to = change.resetToDefault ? Vector2.UnitX : new Vector2(0, convert(change.target));
                segments[i] = new(change.time, change.duration, from, to);
            }
        }

        public float At(double time, float initial)
        {
            int i = Last(segments, time, static s => s.Time);
            if (i < 0) return initial;
            var value = segments[i].At(time);
            return value.X * initial + value.Y;
        }
    }

    float Property(string name, float initial) =>
        levels.TryGetValue(name, out var level) ? level.At(Time, initial) : initial;

    DisplayChange? Current(string property)
    {
        if (!tracks.TryGetValue(property, out var list)) return null;
        int i = Last(list, Time, static x => x.time);
        if (i < 0) return null;
        return property == "JudgeLineStyle" ? visibleStyles[i] : list[i];
    }

    DiscDisplay SampleDisplay()
    {
        int tint = Last(lineColors, Time, static s => s.Time);
        Vector4 color = tint < 0 ? Vector4.One : lineColors[tint].At(Time);
        var style = Current("JudgeLineStyle");
        int id = style == null || style.resetToDefault ? InitialDisplay.Style : JudgeLineStyles.Supported((int)style.target);
        float opacity = Property("Line", InitialDisplay.Style == 0 ? 0 : 1);
        float overlay = id == 2 ? Math.Min(opacity, Property("Overlay", InitialDisplay.Style == 2 ? 1 : 0)) : 0;
        var combo = Current("ComboDisplay");
        var expand = Current("JudgeLineExpand");
        return new(id, color, opacity, overlay,
            expand is { target: not 0 } ? -expand.target * Progress(Time, expand.time, expand.duration) : null,
            Property("ShowJudgeInfo", InitialDisplay.JudgeInfo), Property("ShowComboInfo", InitialDisplay.ComboInfo),
            Property("ShowJudgeText", InitialDisplay.JudgeText),
            Property("InnerBrightness", BackgroundDim),
            Property("OuterBrightness", BackgroundDim),
            combo == null || combo.resetToDefault ? InitialDisplay.Combo : (EditorComboIndicator)combo.target);
    }
}
