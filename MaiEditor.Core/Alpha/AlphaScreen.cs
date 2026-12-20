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
    readonly Dictionary<string, List<DisplayChange>> tracks = [];
    readonly List<ColorChange> lineColors;
    readonly SubtitleChange[][] captions;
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
        foreach (var item in a.Displays)
        {
            if (!tracks.TryGetValue(item.property, out var list)) tracks[item.property] = list = [];
            list.Add(item);
        }
        lineColors = a.Colors.Where(x => x.noteType == "judgeline").ToList();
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
                int[] characters = StringInfo.ParseCombiningCharacters(message);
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

    float Property(string name, float initial, Func<float, float>? convert = null)
    {
        if (!tracks.TryGetValue(name, out var list)) return initial;
        float from = initial, to = initial, duration = 0;
        double at = 0;
        foreach (var e in list)
        {
            if (e.time > Time) break;
            from = float.Lerp(from, to, Progress(e.time, at, duration));
            to = e.resetToDefault ? initial : convert?.Invoke(e.target) ?? e.target;
            duration = e.duration;
            at = e.time;
        }
        return float.Lerp(from, to, Progress(Time, at, duration));
    }

    DisplayChange? Current(string property)
    {
        if (!tracks.TryGetValue(property, out var list)) return null;
        int i = Last(list, Time, static x => x.time);
        return i < 0 ? null : list[i];
    }

    DiscDisplay SampleDisplay()
    {
        Vector4 from = Vector4.One, to = from;
        double at = 0;
        float duration = 0;
        foreach (var e in lineColors)
        {
            if (e.time > Time) break;
            from = Vector4.Lerp(from, to, Progress(e.time, at, duration));
            to = e.color == "NULL" ? Vector4.One : AlphaStyle.ParseColor(e.color);
            at = e.time;
            duration = e.duration;
        }
        Vector4 color = Vector4.Lerp(from, to, Progress(Time, at, duration));
        var style = Current("JudgeLineStyle");
        var combo = Current("ComboDisplay");
        var expand = Current("JudgeLineExpand");
        return new(
            style == null || style.resetToDefault ? 1 : JudgeLineStyles.Supported((int)style.target),
            color, Property("JudgeLineStyle", 1, static x => x > 0 ? 1 : 0),
            Property("JudgeLineStyle", 0, static x => x == 2 ? 1 : 0),
            expand is { target: not 0 } ? -expand.target * Progress(Time, expand.time, expand.duration) : null,
            Property("ShowJudgeInfo", InitialDisplay.JudgeInfo), Property("ShowComboInfo", InitialDisplay.ComboInfo),
            Property("ShowJudgeText", InitialDisplay.JudgeText),
            Property("InnerBrightness", BackgroundDim, x => Math.Clamp(x, 0, 1)),
            Property("OuterBrightness", BackgroundDim, x => Math.Clamp(x, 0, 1)),
            combo == null || combo.resetToDefault ? InitialDisplay.Combo : (EditorComboIndicator)combo.target);
    }
}
