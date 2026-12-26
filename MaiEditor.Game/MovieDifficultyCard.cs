// 2026-12-27 按 Team-MiaCode/MiaCode 5af1192 的 MaimaiBannerCard.qml 和
// maimai_banner.json 移植布局、分层淡入与回弹时序（GPL-3.0）。卡框与等级环为本地绘制。
#if !ANDROID
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.UserInterface;
using SixLabors.ImageSharp.PixelFormats;

namespace MaiEditor;

public partial class Studio
{
    float movieCoverScale = 1;

    // 部分视频截帧在两侧保留几行黑色像素。只为片头识别成对的窄黑边，正文与源图不变。
    static float CoverScale(SixLabors.ImageSharp.Image<Rgba32> image)
    {
        float Zoom(int size, int across, bool vertical)
        {
            bool Black(int edge)
            {
                for (int i = 0; i < 64; i++)
                {
                    int p = (2 * i + 1) * across / 128;
                    var c = vertical ? image[p, edge] : image[edge, p];
                    if (c.A < 240 || c.R > 22 || c.G > 22 || c.B > 22) return false;
                }
                return true;
            }
            int limit = size / 32;
            if (limit < 1 || !Black(0) || !Black(size - 1)) return 1;
            int n = 1;
            while (n <= limit && (Black(n) || Black(size - 1 - n))) n++;
            // 多裁一个采样像素，避免缩放插值时混回黑色。整片深色背景不放大。
            return n > limit ? 1 : (float)size / (size - 2 * (n + 1));
        }
        return Math.Max(Zoom(image.Height, image.Width, true), Zoom(image.Width, image.Height, false));
    }

    sealed partial class MovieCard : Container
    {
        public Action<int> ShowFrame = null!;
    }

    MovieCard MovieDifficultyCard()
    {
        const int width = PreviewEncoder.Width, height = PreviewEncoder.Height;
        const float scale = height * .78f / 636;
        int difficulty = doc.Level;
        string tint = difficulty switch
        {
            1 => "498CEA", 2 => "47B765", 3 => "F4AE20", 4 => "F05467",
            5 => "8751DC", 6 => "CD75CC", _ => "FF8F39"
        };
        string dark = difficulty switch
        {
            1 => "16345E", 2 => "1E583F", 3 => "845007", 4 => "771D37",
            5 => "382063", 6 => "693167", _ => "8B3B18"
        };
        var screen = new MovieCard { Size = new(width, height), Depth = -2, Masking = true };
        screen.Add(Block(0, 0, width, height, "171B2B"));
        Sprite Jacket() => new()
        {
            RelativeSizeAxes = Axes.Both, Size = Vector2.One, FillMode = FillMode.Fill,
            Anchor = Anchor.Centre, Origin = Anchor.Centre, Scale = new(movieCoverScale), Texture = backdrop
        };
        if (backdrop != null)
        {
            screen.Add(Jacket());
            screen.Add(Block(0, 0, width, height, "0A0414", .55f));
        }

        var card = new Container { Size = new(420, 636), Origin = Anchor.Centre, X = width / 2f };
        screen.Add(card);
        Container Layer()
        {
            var layer = new Container { RelativeSizeAxes = Axes.Both };
            card.Add(layer);
            return layer;
        }
        static Container Shape(Container owner, float x, float y, float w, float h, float radius,
            string colour, float alpha = 1)
        {
            var panel = new Container { Position = new(x, y), Size = new(w, h), Masking = true, CornerRadius = radius, Alpha = alpha };
            panel.Add(Block(0, 0, w, h, colour));
            owner.Add(panel);
            return panel;
        }
        static void Text(Container parent, string value, float x, float y, float size, string colour, float limit,
            Anchor align = Anchor.Centre, bool bold = true)
        {
            var label = UiText(value.Replace('\n', ' ').Replace('\r', ' '), x, y, size, colour, bold, limit);
            label.Origin = align;
            parent.Add(label);
        }
        var frame = Layer();
        for (int i = 5; i >= 1; --i)
            Shape(frame, -i * 4, -54 - i * 4 + 7, 420 + i * 8, 690 + i * 8, 32 + i * 4, "050313", .095f);
        Shape(frame, 0, -54, 420, 690, 32, bright);
        var field = Shape(frame, 6, -48, 408, 678, 27, tint);
        var gradient = Block(0, 0, 408, 678, tint);
        gradient.Colour = ColourInfo.GradientVertical(Col(tint), Col(dark));
        field.Add(gradient);
        for (int i = -3; i < 12; i++)
        {
            var stripe = Block(i * 57, -40, 18, 640, bright, .045f);
            stripe.Rotation = 27;
            field.Add(stripe);
        }
        var tab = Layer();
        bool dx = chart.Notes.Any(n => n.Touch || n.Flags.Contains('x'));
        Shape(tab, 18, -34, 157, 50, 25, bright);
        Text(tab, dx ? "DELUXE" : "STANDARD", 96, -9, 24, dark, 142);
        Text(tab, levels[difficulty], 293, -9, 36, bright, 218);
        Shape(frame, 43, 34, 336, 336, 17, bright);
        var jacket = Shape(card, 51, 42, 320, 320, 10, backdrop == null ? dark : bright);
        if (backdrop != null) jacket.Add(Jacket());
        else
        {
            // 无 BG 时保留可辨识的封面和纯色背景，绝不借用第一帧 PV。
            for (int d = 248; d >= 72; d -= 22)
                Shape(jacket, 160 - d / 2, 160 - d / 2, d, d, d / 2f, tint, .17f);
            Shape(jacket, 147, 147, 26, 26, 13, dark);
            Text(jacket, "MaiEditor", 160, 275, 26, bright, 280);
        }
        var badge = Layer();
        Shape(badge, 220, 321, 172, 86, 43, dark, .98f);
        Text(badge, "Lv", 255, 364, 32, bright, 52);
        Shape(badge, 278, 307, 114, 114, 57, bright);
        Shape(badge, 283, 312, 104, 104, 52, dark);
        var ring = new CircularProgress
        {
            Origin = Anchor.Centre, Position = new(335, 364), Size = new(99),
            Colour = Col(tint), InnerRadius = .09f
        };
        badge.Add(ring);
        Text(badge, string.IsNullOrWhiteSpace(level) ? "?" : level, 335, 364, 43, bright, 86);

        var song = Layer();
        var author = Layer();
        string artist = doc.Get("artist").Trim();
        Text(song, string.IsNullOrWhiteSpace(title) ? "Untitled" : title, 210, artist.Length == 0 ? 468 : 448, 34, bright, 386);
        Text(author, artist, 210, 490, 22, "E8E4F5", 386, bold: false);
        var bars = Layer();
        Shape(bars, 14, 517, 392, 105, 19, bright);
        bars.Add(Block(28, 558, 364, 1, dark, .18f));
        bars.Add(Block(276, 568, 1, 41, dark, .18f));
        var info = Layer();
        string charter = doc.Get("des_" + difficulty).Trim();
        if (charter.Length == 0) charter = doc.Get("des").Trim();
        var bpm = chart.Tempos.Where(t => t.Stream == 0).Select(t => t.Bpm).DefaultIfEmpty(chart.At(0).Bpm);
        double low = bpm.Min(), high = bpm.Max();
        string tempo = Math.Abs(high - low) < .005 ? $"{low:0.##}" : $"{low:0.##}–{high:0.##}";
        Text(info, Ui.Tr("总连击"), 30, 538, 17, dark, 238, Anchor.CentreLeft);
        Text(info, previewStats.Total.Total.ToString(), 389, 538, 24, dark, 105, Anchor.CentreRight);
        Text(info, Ui.Tr("谱师"), 30, 575, 16, "63738F", 232, Anchor.CentreLeft);
        Text(info, charter.Length == 0 ? "—" : charter, 30, 599, 20, "233760", 235, Anchor.CentreLeft);
        Text(info, "BPM", 389, 575, 16, "63738F", 105, Anchor.CentreRight);
        Text(info, tempo, 389, 599, tempo.Length > 8 ? 16 : 20, "233760", 105, Anchor.CentreRight);

        // 只按目标帧求值。窗口刷新率、渲染速度与暂停均不改变输出时序。
        static float Smooth(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
        screen.ShowFrame = f =>
        {
            float leave = Smooth((f - MovieTransition.CardFrames) / 24f);
            float pop = f < 8 ? .95f + .10f * Smooth(f / 8f) : 1.05f - .05f * Smooth((f - 8) / 9f);
            card.Y = height * (.16f + .78f / 2) + 112 * MathF.Pow(1 - Math.Clamp(f / 22f, 0, 1), 3) - 122 * leave;
            card.Scale = new(scale * pop);
            card.Alpha = 1 - leave;
            frame.Alpha = tab.Alpha = Smooth(f / 11f);
            jacket.Alpha = Smooth(f / 12f);
            song.Alpha = Smooth((f - 1) / 11f);
            badge.Alpha = author.Alpha = Smooth((f - 4) / 11f);
            ring.Progress = Smooth((f - 4) / 22f);
            bars.Alpha = Smooth((f - 6) / 12f);
            info.Alpha = Smooth((f - 7) / 12f);
        };
        screen.ShowFrame(0);
        return screen;
    }
}
#endif
