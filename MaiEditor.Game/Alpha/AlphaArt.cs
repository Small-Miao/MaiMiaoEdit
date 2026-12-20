using System.Runtime.CompilerServices;
using MajdataEdit;

namespace MaiEditor;

public partial class Studio
{
    sealed class AlphaView
    {
        public (float Speed, float Touch, float Hold) Rates;
        public AlphaPlayback? Playback;
    }

    readonly ConditionalWeakTable<Chart, AlphaView> alphaViews = new();
    readonly Dictionary<string, Texture?> localImages = new(StringComparer.Ordinal);
    string? alphaFolder;
    long imagePixels;

    AlphaPlayback? PlaybackFor(Chart map)
    {
        if (map.Alpha == null) return null;
        var view = alphaViews.GetOrCreateValue(map);
        var rates = (cfg.Speed, cfg.TouchSpeed, cfg.HoldSpeed);
        if (view.Playback == null || rates != view.Rates)
        {
            view.Rates = rates;
            view.Playback = new(map, cfg.Speed, cfg.TouchSpeed, cfg.HoldSpeed);
        }
        return view.Playback;
    }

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
        if (string.IsNullOrEmpty(name)) return null;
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
        Msg("Alpha 图片不可用，已保留默认贴图  " + name);
        return null;
    }

    Vector2 AlphaPoint(Note n, float radius) => OnDisc(Judgement.Contact(n, radius));

    // 先按原皮肤的锚点拼好各切片，再绕同一中心应用物件变换，避免花瓣或长条接缝分离。
    void StyleSprites(int begin, Vector2 pivot, AlphaStyle style, bool isBreak = false, bool flat = false)
    {
        if (style == AlphaStyle.Normal) return;
        Vector2 scale = new(style.Size.X, style.Size.Y);
        var (sin, cos) = MathF.SinCos(style.Angle * MathF.PI / 180);
        for (int i = begin; i < used; i++)
        {
            var sprite = pool[i];
            Vector2 d = (sprite.Position - pivot) * scale;
            sprite.Position = pivot + new Vector2(d.X * cos - d.Y * sin, d.Y * cos + d.X * sin);
            sprite.Rotation += style.Angle;
            sprite.Scale *= scale;
            sprite.Alpha *= style.Opacity;
            if (style.Tint.W > 0)
            {
                var c = style.Tint;
                if (flat) sprite.Colour = new Color4(c.X, c.Y, c.Z, 1);
                else
                {
                    sprite.Colour = Color4.White;
                    ((AlphaSprite)sprite).Tint(c, isBreak);
                }
            }
        }
    }

    void Carrier(Note n, Vector2 p, float width, float angle, float opacity)
    {
        var source = n.Alpha!;
        string variant = SkinVariant(n.Flags.Contains('b'), n.Each, n.Mine);
        bool hold = source.trajectoryCarrierType is SimaiNoteType.Hold or SimaiNoteType.TouchHold;
        if (source.trajectoryCarrierType is SimaiNoteType.Touch or SimaiNoteType.TouchHold)
        {
            foreach (var piece in TouchPieces(hold, n.Each, n.Flags.Contains('b'), n.Mine))
            {
                var at = p + piece.Direction * R * .047f;
                Pic(piece.Name, at.X, at.Y, Skin(piece.Name).Width * R / 480, piece.Angle, opacity,
                    custom: LocalImage(source.noteSkin));
            }
        }
        else if (hold)
        {
            float length = Math.Clamp((float)(n.Hold * Speed(n, cfg) / 4800), .03f, .55f);
            var tail = p + new Vector2(MathF.Cos((angle + 90) * MathF.PI / 180),
                MathF.Sin((angle + 90) * MathF.PI / 180)) * R * length;
            HoldBody("hold" + variant, p, tail, width, opacity, skin: source.noteSkin);
        }
        else Pic((source.isForceStar ? "star" : "tap") + variant, p.X, p.Y, width, angle, opacity,
            custom: LocalImage(source.noteSkin));
    }
}
