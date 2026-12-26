using System.Runtime.CompilerServices;
using MajdataEdit;

namespace MaiEditor;

public partial class Studio
{
    sealed class AlphaView
    {
        public (float Speed, float Touch, float Hold) Rates;
        public AlphaPlayback? Playback;
        public (float Speed, float Touch, float Hold, bool Effects) WindowRates;
        public NoteWindow? Window;
        public AlphaPlayback? FieldSource;
        public NoiseField? Field;
    }

    readonly ConditionalWeakTable<Chart, AlphaView> alphaViews = new();
#if !WEB
    readonly Dictionary<string, Texture?> localImages = new(StringComparer.Ordinal);
    string? alphaFolder;
    long imagePixels;
#endif

    AlphaPlayback? PlaybackFor(Chart map)
    {
        if (!RenderChartEffects || map.Alpha == null) return null;
        var view = alphaViews.GetOrCreateValue(map);
        var rates = (cfg.Speed, cfg.TouchSpeed, cfg.HoldSpeed);
        if (view.Playback == null || rates != view.Rates)
        {
            view.Rates = rates;
            view.Playback = new(map, cfg.Speed, cfg.TouchSpeed, cfg.HoldSpeed);
        }
        return view.Playback;
    }

    ReadOnlySpan<Note> VisibleNotes(Chart map, double now)
    {
        var view = alphaViews.GetOrCreateValue(map);
        var rates = (cfg.Speed, cfg.TouchSpeed, cfg.HoldSpeed, RenderChartEffects);
        if (view.Window == null || rates != view.WindowRates)
        {
            var alpha = PlaybackFor(map == streamMap ? chart : map);
            view.WindowRates = rates;
            view.Window = new(map.Notes, alpha != null ? alpha.VisibleFrom : n => n.Time - Lead(n, cfg) - .001);
        }
        return view.Window.At(now, Math.Max(320, Math.Max(cfg.StarTrail, cfg.StarLinger)));
    }

#if !WEB
    string? SongRoot => doc.Path is { } file ? Path.GetDirectoryName(Path.GetFullPath(file)) :
        audioFile.Length > 0 ? Path.GetDirectoryName(Path.GetFullPath(audioFile)) : null;

    void ClearAlphaImages()
    {
        ReleaseCaptions();
        foreach (var key in holdSlices.Keys.Where(k => k.StartsWith("alpha:", StringComparison.Ordinal)).ToArray())
            holdSlices.Remove(key);
        foreach (var image in localImages.Values) image?.Dispose();
        localImages.Clear();
        imagePixels = 0;
    }

    Texture? LocalImage(string? name)
    {
        if (!RenderChartEffects || string.IsNullOrEmpty(name)) return null;
        if (localImages.TryGetValue(name, out var cached)) return cached;
        if (localImages.Count >= 256) return null;
        localImages[name] = null;
        var path = AlphaAssets.Resolve(alphaFolder, name, ".png", ".jpg", ".jpeg");
        if (path != null)
        {
            try
            {
                using var stream = File.OpenRead(path);
                var info = SixLabors.ImageSharp.Image.Identify(stream);
                long pixels = (long)info.Width * info.Height;
                if (info.Width <= 4096 && info.Height <= 4096 && imagePixels + pixels <= 48 * 1024 * 1024)
                {
                    stream.Position = 0;
                    var result = Load(stream);
                    imagePixels += pixels;
                    return localImages[name] = result;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or
                SixLabors.ImageSharp.UnknownImageFormatException or SixLabors.ImageSharp.InvalidImageContentException or NotSupportedException) { }
        }
        Msg(Ui.Tr("Alpha 图片不可用，已保留默认贴图  ") + name);
        return null;
    }

#endif
    Vector2 AlphaPoint(Note n, float radius) => OnDisc(Judgement.Contact(n, radius));

    // 先按原皮肤的锚点拼好各切片，再绕同一中心应用物件变换，避免花瓣或长条接缝分离。
    void StyleSprites(int begin, Vector2 pivot, AlphaStyle style, bool isBreak = false, bool flat = false,
        float axis = 0, bool baseArrow = false)
    {
        // 原图决定星形和描边，Alpha 只应用谱面中指定的显示效果。
        if (style == AlphaStyle.Normal) return;
        Vector2 scale = new(style.Size.X, style.Size.Y);
        // Unity 的正角为逆时针，屏幕坐标 Y 向下。Hold 的长轴始终从头部沿局部 Y 伸展。
        var (sin, cos) = MathF.SinCos(-style.Angle * MathF.PI / 180);
        var (ay, ax) = MathF.SinCos(axis * MathF.PI / 180);
        for (int i = begin; i < used; i++)
        {
            var sprite = pool[i];
            Vector2 d = sprite.Position - pivot;
            if (axis == 0 || scale.X == scale.Y) d *= scale;
            else
            {
                var local = new Vector2(d.X * ax + d.Y * ay, -d.X * ay + d.Y * ax) * scale;
                d = new(local.X * ax - local.Y * ay, local.X * ay + local.Y * ax);
            }
            sprite.Position = pivot + new Vector2(d.X * cos - d.Y * sin, d.Y * cos + d.X * sin);
            sprite.Rotation -= style.Angle;
            sprite.Scale *= scale;
            sprite.Alpha *= style.Opacity;
            if (style.Tint.W > 0 || style.Grayscale)
            {
                var c = style.Tint;
                if (flat) sprite.Colour = new Color4(c.X, c.Y, c.Z, 1);
                else
                {
                    sprite.Colour = Color4.White;
                    ((AlphaSprite)sprite).Tint(c, isBreak, style.Grayscale, baseArrow);
                }
            }
        }
    }

    // 借轨物件只使用路径的位置。尺寸、皮肤、EX 和触摸拼接沿用承载物件，完全独立于引导星的生长与残留。
    void Carrier(Note n, Slide slide, AlphaPlayback alpha, double now, NoteHighlight highlight)
    {
        if (alpha.CarrierAt(n, slide, now) is not { } frame) return;
        var style = alpha.Style(n, now);
        if (style.Opacity <= 0 && !selected.Contains(n)) return;
        var source = n.Alpha!;
        var path = PathFor(slide, 0);
        var head = OnDisc(path.Point(frame.Progress));
        if (!InPreview(head)) return;
        bool each = n.StreamEach;
        string variant = SkinVariant(source.isBreak, each, false);
        int begin = used;
        float axis = 0;
        if (source.trajectoryCarrierType is SimaiNoteType.Touch or SimaiNoteType.TouchHold && !source.isForceStar)
        {
            bool hold = source.trajectoryCarrierType == SimaiNoteType.TouchHold;
            float distance = hold ? 0 : Math.Clamp(.42f - MathF.Exp(3.2f * (frame.Progress - 1) - .85f), 0, .4f);
            TouchParts(n, head, hold, each, false, (.226f + distance) * R / 4.8f, 1, highlight, frame.Elapsed);
        }
        else if (source.trajectoryCarrierType == SimaiNoteType.Hold && !source.isForceStar)
        {
            var tangent = path.Tangent(frame.Progress, !frame.Backward);
            var dir = new Vector2(tangent.X, tangent.Y) * (frame.Backward ? -1 : 1);
            var tail = head - dir * (frame.HoldLength * R / 4.8f);
            axis = Angle(dir) + 90;
            float width = R * 1.22f / 4.8f;
            if (source.isEx) HoldBody("hold_ex", head, tail, width, highlight.Fill, facing: dir);
            HoldBody("hold" + variant, head, tail, width, 1, highlight, source.noteSkin, dir);
            if (frame.HoldLength > .001f)
            {
                string end = n.Mine ? "Hold_End" : source.isBreak ? "Hold_Break_End" : each ? "Hold_Each_End" : "Hold_End";
                Pic("Guide_" + end, tail.X, tail.Y, R * 64 / 480, axis, highlight.Fill);
            }
        }
        else
        {
            string type = source.isForceStar ? "star" : "tap";
            if (source.isForceStar)
                axis = Angle(OnDisc(path.Point(0)) - centre) + 90 - (source.isFakeRotate ? (float)(now - n.Time) * .4f : 0);
            float width = (source.isForceStar ? 126 : 122) * R / 480;
            string name = type + variant;
            if (highlight.Edge is { } edge) ChangeEdge(name, head, width, axis, 1, false, edge);
            if (source.isEx)
                Pic(type + "_ex", head.X, head.Y, Skin(type + "_ex").Width * R / 480, axis, highlight.Fill);
            var custom = LocalImage(source.noteSkin);
            Pic(name, head.X, head.Y, width, axis, highlight.Fill, custom: custom);
        }
        StyleSprites(begin, head, style, source.isBreak && !n.Mine, axis: axis);
        targets.Add((head, n));
    }
}
