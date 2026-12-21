// 使用框架的精灵池渲染，缓存系统字体字形以支持中日文。
global using System;
global using System.IO;
global using System.Linq;
global using System.Collections.Generic;
global using osu.Framework.Graphics;
global using osu.Framework.Graphics.Containers;
global using osu.Framework.Graphics.Sprites;
global using osu.Framework.Graphics.Textures;
global using osuTK;
global using osuTK.Graphics;
global using D = System.Drawing;
#if ANDROID
global using Raster = MaiEditor.MobileRaster;
#elif LINUX
global using Raster = MaiEditor.LinuxRaster;
#else
global using Raster = System.Drawing;
#endif
global using static MaiEditor.Chart;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Allocation;
namespace MaiEditor;

public partial class Studio : osu.Framework.Game
{
#if !ANDROID
    static string AssetRoot => AppContext.BaseDirectory;
#endif
    int W = 1440, H = 900;
    float extraX => W - 1440;
    const int timelineExtra = NoteTracks.Height - 80;
    const int layoutHeight = 900 + timelineExtra;
    int workHeight => H - NoteTracks.Bottom - 50;
    float extraY => H - layoutHeight + 2 * timelineExtra;
    float shiftX, shiftY;
    const string ink = "171C1A", panel = "222A27", muted = "94C2B3", bright = "FFFFFF", pink = "66FFCC", cyan = "66FFCC", gold = "FFD966", line = "394640", violet = "48C69D";
    readonly Container stage = new() { Size = new(1440, 900), Anchor = Anchor.Centre, Origin = Anchor.Centre, Masking = true };
    // 副预览有独立的精灵、命中列表和同押线。共享谱面绘制逻辑，不操作编辑器的播放头或选区。
    sealed partial class NoteLayer : Container
    {
        public readonly List<Sprite> Sprites = [];
        public readonly Container<osu.Framework.Graphics.UserInterface.CircularProgress> Arcs = new() { RelativeSizeAxes = Axes.Both };
        public readonly List<(Vector2 p, Note n)> Targets = [];
        public readonly List<(string Skin, Vector2 Position, float Width, float Angle, float Opacity, Note Note, Slide Slide, int Copies)> Stars = [];
        public int Used;
        public float Radius = 232;
        public Vector2 Centre;
    }
    NoteLayer ui = new() { RelativeSizeAxes = Axes.Both };
    List<Sprite> pool => ui.Sprites;
    readonly Dictionary<string, Texture> cache = [];
    readonly List<(D.RectangleF bounds, Action action)> clicks = [];
    int used { get => ui.Used; set => ui.Used = value; }
    Vector2 mouse;
    [Resolved] private IRenderer renderer { get; set; } = null!;
    static Color4 Col(string c)
    {
        if (c == bright) return Color4.White;
        if (c == ink) return new Color4((byte)0x17, (byte)0x1c, (byte)0x1a, (byte)255);
        var v = int.Parse(c, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        return new Color4((byte)(v >> 16), (byte)(v >> 8), (byte)v, (byte)255);
    }
    TextureAtlas? symbols, guides, eachGuides;
    Texture ImageTexture(int width, int height, bool atlas)
    {
        if (atlas && width <= 256 && height <= 256)
        {
            symbols ??= new(renderer, 1024, 1024);
            if (symbols.Add(width, height) is { } region) return region;
        }
        return renderer.CreateTexture(width, height);
    }

    readonly HashSet<Texture> ringGuides = [];

    Texture Load(Stream stream, bool atlas = false, bool guide = false)
    {
        var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(stream);
        bool ring = guide && SpriteBatch.IsRing(image);
        Texture? shared = null;
        if (ring && renderer.MaxTextureSize >= 2304)
        {
            var atlasForGuide = image.Width == 980
                ? eachGuides ??= new(renderer, 2112, 2112)
                : guides ??= new(renderer, 2304, 2304);
            shared = atlasForGuide.Add(image.Width, image.Height);
        }
        var texture = shared ?? ImageTexture(image.Width, image.Height, atlas);
        texture.SetData(new TextureUpload(image));
        if (ring) ringGuides.Add(texture);
        return texture;
    }
    // 同名资源优先使用所选套装。以实际路径缓存，Mine 和 Hit 等共用补图只需上传一次。
    readonly Dictionary<(string Name, bool Dx), string> skinPaths = [];

    string SkinPath(string name, bool? dx = null)
    {
        bool useDx = dx ?? cfg.DxSkin;
        var key = (name, useDx);
        if (skinPaths.TryGetValue(key, out var path)) return path;

        string root = Path.Combine(AssetRoot, "Skin");
        string file = name switch
        {
            "touch_break_point" => "touch_point_break.png",
            "judge_text_cPerfect_break" => "judge_text_break.png",
            _ => name + ".png"
        };
        if (useDx)
        {
            path = Path.Combine(root, "dx", file);
            if (File.Exists(path)) return skinPaths[key] = path;
        }
        path = Path.Combine(root, "sd", file);
        if (File.Exists(path)) return skinPaths[key] = path;
        path = Path.Combine(root, "MajdataViewX", name + ".png");
        return skinPaths[key] = File.Exists(path) ? path : Path.Combine(root, file);
    }

    readonly Dictionary<(string Name, bool Dx), Texture> skinTextures = [];
    Texture Skin(string name)
    {
        var key = (name, cfg.DxSkin);
        if (skinTextures.TryGetValue(key, out var texture)) return texture;
        string path = SkinPath(name);
        if (cache.TryGetValue(path, out var found)) return skinTextures[key] = found;
        using var stream = File.OpenRead(path);
        return skinTextures[key] = cache[path] = Load(stream, true,
            name is "Guide_Normal" or "Guide_Slide" or "Guide_Break" or "Guide_Each" or "Guide_Mine" ||
            name.StartsWith("Guide_EachLine", StringComparison.Ordinal));
    }
#if WINDOWS
    Texture Paint(string key, int w, int h, Action<D.Graphics> draw)
    {
        if (cache.TryGetValue(key, out var tex))
            return tex;
        using var bmp = new D.Bitmap(w, h);
        using (var g = D.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
            draw(g);
        }
        using var ms = new MemoryStream();
        bmp.Save(ms, D.Imaging.ImageFormat.Png);
        ms.Position = 0;
        return cache[key] = Load(ms, key == "dot" || key.StartsWith("timeline/", StringComparison.Ordinal));
    }
#endif
    Sprite Draw(Texture tex, float x, float y, float w, float h, string color = bright, float alpha = 1, float angle = 0)
    {
        if (used == pool.Count)
        {
            var s = new AlphaSprite { Origin = Anchor.Centre, Depth = -used };
            pool.Add(s);
            ui.Add(s);
        }
        var p = pool[used++];
        ((AlphaSprite)p).ResetStyle();
        p.Scale = Vector2.One;
        p.Texture = tex;
        p.Size = new(Math.Max(.01f, w), Math.Max(.01f, h));
        p.Position = new(x, y);
        p.Colour = Col(color);
        p.Alpha = Math.Clamp(alpha, 0, 1);
        p.Rotation = angle;
        return p;
    }
    void Pic(string name, float x, float y, float w, float angle = 0, float opacity = 1, float height = 0, string tint = "FFFFFF", Texture? custom = null)
    {
        var t = custom ?? Skin(name);
        Draw(t, x, y, w, height == 0 ? w * t.Height / t.Width : height, tint, opacity, angle);
    }
    void Box(float x, float y, float w, float h, string color, float opacity = 1, float r = 0)
    {
        x += shiftX;
        y += shiftY;
        if (w <= 0 || h <= 0)
            return;
        if (r <= 0)
        {
            Flat(renderer.WhitePixel, x + w / 2, y + h / 2, w, h, color, opacity);
            return;
        }
        int a = (int)Math.Ceiling(w), b = (int)Math.Ceiling(h);
        int d = (int)Math.Min(Math.Min(a, b) - 1, r * 2);
#if ANDROID || LINUX
        var t = Paint($"box{a} {b} {d}", a, b, g => g.RoundRect(a, b, d));
#else
        var t = Paint($"box{a} {b} {d}", a, b, g =>
        {
            using var path = new D.Drawing2D.GraphicsPath();
            path.AddArc(0, 0, d, d, 180, 90);
            path.AddArc(a - d - 1, 0, d, d, 270, 90);
            path.AddArc(a - d - 1, b - d - 1, d, d, 0, 90);
            path.AddArc(0, b - d - 1, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(D.Brushes.White, path);
        });
#endif
        Draw(t, x + w / 2, y + h / 2, w, h, color, opacity);
    }
    void Line(Vector2 a, Vector2 b, float width, string colour, float opacity = 1)
    {
        var v = b - a;
        Draw(renderer.WhitePixel, (a.X + b.X) / 2, (a.Y + b.Y) / 2, v.Length, width, colour, opacity, (float)(Math.Atan2(v.Y, v.X) * 180 / Math.PI));
    }
    void Ring(float x, float y, float radius, string colour, float thickness = 2, float opacity = 1)
    {
        const int n = 640;
        var tex = Paint("ring" + thickness, n, n, g =>
        {
#if ANDROID || LINUX
            g.Ring(n, thickness);
#else
            using var pen = new D.Pen(D.Color.White, thickness);
            g.DrawEllipse(pen, thickness, thickness, n - 2 * thickness - 1, n - 2 * thickness - 1);
#endif
        });
        Flat(tex, x, y, 2 * radius, 2 * radius, colour, opacity);
    }
    Texture? circle;
    Texture Circle => circle ??= Paint("dot", 100, 100, g => g.FillEllipse(Raster.Brushes.White, 1, 1, 98, 98));
    void Dot(float x, float y, float r, string colour, float opacity = 1) =>
        Flat(Circle, x, y, r * 2, r * 2, colour, opacity);
    void Hit(float x, float y, float w, float h, Action a) => clicks.Add((new(x + shiftX, y + shiftY, w, h), a));
    bool Over(float x, float y, float w, float h) => mouse.X >= x && mouse.X < x + w && mouse.Y >= y && mouse.Y < y + h;
    void Finish() => ui.FinishFrame();
}
