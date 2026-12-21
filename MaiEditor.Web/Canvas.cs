using System.Runtime.InteropServices.JavaScript;
using System.Globalization;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    // 批次按桌面绘制顺序交给 Canvas，避免为每个音符单独跨越 JS 边界。
    [JSImport("paint", "studio")]
    private static partial void SendFrame([JSMarshalAs<JSType.MemoryView>] Span<byte> values, string[] names, int width, int height, bool moving, double fieldScale);

    [JSImport("makeTexture", "studio")]
    private static partial void MakeTexture(string key, int width, int height, string instructions);

    [JSImport("summaryTexture", "studio")]
    private static partial void SetSummaryTexture(string[] pixels);

    [JSImport("imageSize", "studio")]
    private static partial int ImageSize(string path);

    enum Primitive
    {
        Image, Rect, Line, Dot, Arc, Text, Wave, Media, Gradient, Icon, Clip, EndClip, NoiseWarning, NoiseActive,
        Transform, Dim, Subtitle, BeginFilters, EndFilters, Metronome
    }
    enum Axes { None }
    sealed record Texture(string Name, float Width, float Height, float Left = 0, float Top = 0)
    {
        public Texture Crop(D.RectangleF region, Axes _) => new(Name, region.Width, region.Height, region.X, region.Y);
    }
    sealed class NoteLayer
    {
        public readonly List<(Vector2 p, Note n)> Targets = [];
        public readonly List<(string Skin, Vector2 Position, float Width, float Angle, float Opacity, Note Note, Slide Slide, int Copies)> Stars = [];
        public bool Batch;
        public float Radius = 232;
        public Vector2 Centre;
    }
    readonly NoteLayer ui = new();
    sealed class AlphaSprite
    {
        public AlphaSprite Copy() => (AlphaSprite)MemberwiseClone();
        public Primitive Kind;
        public Texture? Texture;
        public string Name = "", Font = "";
        public Vector2 Position, Size, Scale;
        public float Rotation, Alpha, Value, Detail, TintWeight;
        public Color4 Colour;
        public int Effect;
        public void Tint(System.Numerics.Vector4 tint, bool isBreak, bool grayscale, bool arrow)
        {
            Colour = new(tint.X, tint.Y, tint.Z, 1f);
            TintWeight = tint.W;
            Effect = 64 | (grayscale ? 1 : 0) | (isBreak ? 2 : 0) | (arrow ? 4 : 0);
        }
        public void Repeat(int count) => Detail = count;
        public void Firework(float opacity, double now)
        {
            Alpha *= opacity;
            Value = (float)(Math.Ceiling(now / 400) % 5);
            Effect = 8;
        }
        public void TouchProgress(float elapsed) { Value = elapsed; Effect = 16; }
    }
    readonly List<AlphaSprite> pool = [];
    readonly Dictionary<string, Texture> cache = [];
    readonly HashSet<Texture> ringGuides = [];
    readonly Dictionary<string, Color4> coloursByHex = [];
    readonly Dictionary<(string Name, bool Dx), Texture> skins = [];
    int used;
    int W = 1440, H = 900;
    float extraX => W - 1440;
    const int timelineExtra = NoteTracks.Height - 80;
    const int layoutHeight = 900 + timelineExtra;
    int workHeight => H - NoteTracks.Bottom - 50;
    float extraY => H - layoutHeight + 2 * timelineExtra;
    float shiftX, shiftY;
    const string ink = "171C1A", panel = "222A27", muted = "94C2B3", bright = "FFFFFF",
        pink = "66FFCC", cyan = "66FFCC", gold = "FFD966", line = "394640", violet = "48C69D";

    Color4 Col(string color)
    {
        if (coloursByHex.TryGetValue(color, out var c)) return c;
        int rgb = int.Parse(color, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return coloursByHex[color] = new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)255);
    }

    Texture? Image(string path)
    {
        if (cache.TryGetValue(path, out var image)) return image;
        int size = ImageSize(path);
        return size > 0 ? cache[path] = new(path, size >> 16, size & 65535) : null;
    }

    string SkinPath(string name) => Skin(name).Name;
    Texture Skin(string name)
    {
        var key = (name, cfg.DxSkin);
        if (skins.TryGetValue(key, out var texture)) return texture;
        var alias = name switch
        {
            "touch_break_point" => "touch_point_break",
            "judge_text_cPerfect_break" => "judge_text_break",
            _ => name
        };
        texture = (cfg.DxSkin ? Image("Skin/dx/" + alias + ".png") : null)
            ?? Image("Skin/sd/" + alias + ".png") ?? Image("Skin/MajdataViewX/" + name + ".png")
            ?? throw new FileNotFoundException("找不到皮肤素材 " + name);
        if (name.StartsWith("Guide_", StringComparison.Ordinal)) ringGuides.Add(texture);
        return skins[key] = texture;
    }

    Texture Paint(string key, int width, int height, Action<Raster.Graphics> paint)
    {
        if (cache.TryGetValue(key, out var texture)) return texture;
        var graphics = new Raster.Graphics();
        paint(graphics);
        MakeTexture(key, width, height, JsonSerializer.Serialize(graphics.Operations, WebJson.Default.DrawOperations));
        return cache[key] = new(key, width, height);
    }

    AlphaSprite Add(Primitive kind, float x, float y, float w, float h, string color, float opacity, float angle = 0)
    {
        if (pool.Count == used) pool.Add(new());
        var item = pool[used++];
        item.Kind = kind;
        item.Name = item.Font = "";
        item.Texture = null;
        item.Position = new(x, y);
        item.Size = new(w, h);
        item.Scale = Vector2.One;
        item.Colour = Col(color);
        item.Alpha = opacity;
        item.Rotation = angle;
        item.Effect = 0;
        item.Detail = item.Value = item.TintWeight = 0;
        return item;
    }

    AlphaSprite Draw(Texture tex, float x, float y, float w, float h, string color = bright, float alpha = 1, float angle = 0)
    {
        var item = Add(Primitive.Image, x, y, w, h, color, alpha, angle);
        item.Texture = tex;
        item.Name = tex.Name;
        return item;
    }
    void Flat(Texture texture, float x, float y, float w, float h, string color = bright, float opacity = 1, float angle = 0, bool ring = false)
        => Draw(texture, x, y, w, h, color, opacity, angle);
    void Pic(string name, float x, float y, float w, float angle = 0, float opacity = 1, float height = 0, string tint = bright, Texture? custom = null)
    {
        var tex = custom ?? Skin(name);
        Draw(tex, x, y, w, height == 0 ? w * tex.Height / tex.Width : height, tint, opacity, angle);
    }
    void Box(float x, float y, float w, float h, string color, float opacity = 1, float r = 0)
    {
        if (w <= 0 || h <= 0) return;
        Add(Primitive.Rect, x + shiftX, y + shiftY, w, h, color, opacity).Value = r;
    }
    void Line(Vector2 a, Vector2 b, float width, string colour, float opacity = 1)
        => Add(Primitive.Line, a.X, a.Y, b.X, b.Y, colour, opacity).Value = width;
    void Dot(float x, float y, float r, string colour, float opacity = 1)
        => Add(Primitive.Dot, x, y, r, r, colour, opacity);
    void Arc(Vector2 point, float outer, float width, string colour, float opacity, float angle, float sweep)
        => Add(Primitive.Arc, point.X, point.Y, Math.Max(.001f, outer - width / 2), width, colour, opacity, angle).Value = sweep;
    void Ring(float x, float y, float radius, string colour, float thickness = 2, float opacity = 1)
        => Arc(new(x, y), radius, thickness * 2 * radius / 640, colour, opacity, 0, 1);
    void Label(string s, float x, float y, int size = 16, string colour = bright, bool bold = false, bool center = false, float max = 9999)
    {
        if (string.IsNullOrEmpty(s)) return;
        var item = Add(Primitive.Text, x + shiftX, y + shiftY, max, size + 2, colour, 1);
        item.Name = s.Length > 160 ? s[..159] + "…" : s;
        item.Value = bold ? 1 : 0;
        item.Detail = center ? 1 : 0;
    }
    void Btn(string text, float x, float y, float w, Action action, bool active = false, float h = 34,
        string accent = pink, int size = 15)
    {
        int first = used;
        Box(x, y, w, h, active ? accent : "394942", 1, 5);
        Label(text, x + w / 2, y + h / 2, size, active ? ink : bright, true, true, w - 8);
        ButtonFeedback(first, x, y, w, h, 5, Hover(x, y, w, h) * (active ? .07f : .12f));
        Hit(x, y, w, h, action);
    }
    void Panel(float x, float w, string heading)
    {
        shiftX = x;
        shiftY = 0;
        Box(0, NoteTracks.Bottom, w, workHeight, panel);
        float entered = OutQuint(Progress(pageStarted, 235));
        Label(heading, 9 + (1 - entered) * 26, NoteTracks.Bottom + 22, 11, bright, true);
        Box(9, NoteTracks.Bottom + 32, 25 * entered, 1, cyan);
        shiftY = extraY / 2;
    }

    float[] commandsBuffer = [];
    readonly List<string> names = [];
    void Finish()
    {
        const int stride = 20;
        if (commandsBuffer.Length < used * stride) commandsBuffer = new float[(used + 128) * stride];
        names.Clear();
        int i = 0;
        foreach (var s in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pool)[..used])
        {
            if (s.Alpha <= 0) continue;
            int name = -1;
            if (s.Name.Length != 0) { name = names.Count; names.Add(s.Name); }
            var t = s.Texture;
            var q = commandsBuffer.AsSpan(i, stride);
            q[0] = (int)s.Kind;
            q[1] = s.Position.X; q[2] = s.Position.Y; q[3] = s.Size.X; q[4] = s.Size.Y;
            q[5] = (int)MathF.Round(s.Colour.R * 255) * 65536 + (int)MathF.Round(s.Colour.G * 255) * 256 + (int)MathF.Round(s.Colour.B * 255);
            q[6] = Math.Clamp(s.Alpha * s.Colour.A, 0, 1);
            q[7] = s.Rotation; q[8] = s.Scale.X; q[9] = s.Scale.Y;
            q[10] = s.Value; q[11] = s.Detail; q[12] = name; q[13] = s.Effect; q[14] = s.TintWeight;
            q[15] = t?.Left ?? 0; q[16] = t?.Top ?? 0; q[17] = t?.Width ?? 0; q[18] = t?.Height ?? 0;
            q[19] = -1;
            if (s.Font.Length != 0) { q[19] = names.Count; names.Add(s.Font); }
            i += stride;
        }
        SendFrame(System.Runtime.InteropServices.MemoryMarshal.AsBytes(commandsBuffer.AsSpan(0, i)), names.ToArray(), W, H, animating, dialogScale);
    }
}
