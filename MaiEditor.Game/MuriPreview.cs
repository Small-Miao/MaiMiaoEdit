// 与流速示例一样使用独立时钟。手部和 A 区统一按 1080 px 参考判定区的比例放大。
using osu.Framework.Input.Events;
using osu.Game.Graphics.Sprites;
using Circle = osu.Framework.Graphics.Shapes.Circle;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class MuriPreview : Container
    {
        // 最大半径时，手部移出触区仍需完整留在图内，右边给参数文字留白。
        const float pad = 67, travel = 112, cx = 161, cy = 223;
        readonly Circle reach, hand, centre;
        readonly Fill band;
        readonly OsuSpriteText radius, limit, contact, threshold, interval, example;
        readonly List<(OsuSpriteText Label, string Key)> captions = [];
        public MuriOptions? Shown { get; private set; }
        int language = -1;
        bool? touching;
        double elapsed;

        public MuriPreview()
        {
            Size = new(564, 620);
            Origin = Anchor.Centre;
            Masking = true;
            CornerRadius = 15;
            Alpha = 0;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = preferencesPalette.Background5 });
            Add(Glyph(FontAwesome.Solid.ExclamationTriangle, 32, 30, 18, gold));
            Caption("无理检测范围", 54, 30, 21, bright, 300);
            Add(UiText("MiaCode", 447, 30, 16, muted, true));
            Add(Block(0, 60, Width, 320, EditorTheme.Base));
            reach = Disc(cx, cy, 0, cyan, .19f);
            Disc(cx, cy, pad, cyan, .62f);
            Disc(cx, cy, pad - 2, EditorTheme.Canvas, 1);
            Add(UiText("A1", cx - 10, cy - 51, 18, cyan, true));
            Add(Block(15, cy - 1, 292, 2, bright, .42f));
            hand = Disc(cx, cy, 0, gold, .72f);
            centre = Disc(cx, cy, 3, bright, 1);
            Caption("手部半径", 324, 88, 19, bright, 230);
            Caption("0%–200% · 每档 10%", 324, 116, 15, muted, 230);
            Add(radius = UiText("", 324, 148, 24, gold, true, 230));
            Caption("A 区触达半径", 324, 196, 16, muted, 225);
            Add(limit = UiText("", 324, 228, 21, cyan, true));
            Add(contact = UiText("", 324, 270, 17, bright, true, 228));
            Caption("Wi-Fi 扇形固定为 100 px", 324, 319, 15, muted, 225);
            Caption("以 1080 px 判定区为参照", 38, 355, 14, muted, 278);

            Add(Block(0, 383, Width, 182, EditorTheme.Base));
            Caption("撞尾阈值", 26, 410, 19, bright, 186);
            Caption("150–250 ms · 每档 5 ms", 221, 410, 15, muted, 214);
            Add(threshold = UiText("", 535, 410, 19, gold, true));
            threshold.Origin = Anchor.CentreRight;
            Add(interval = UiText("", 26, 445, 17, cyan, true, 280));
            Add(example = UiText("", 535, 445, 15, bright, true, 235));
            example.Origin = Anchor.CentreRight;
            Add(Block(32, 475, 500, 12, EditorTheme.Canvas));
            Add(band = Block(32, 475, 0, 12, cyan, .8f));
            Add(Block(XAt(0) - 1, 469, 2, 24, bright));
            Add(Block(XAt(210) - 1.5f, 466, 3, 30, gold));
            Add(UiText("−100 ms", 32, 510, 14, muted));
            Add(UiText("0", XAt(0) - 4, 510, 14, bright));
            var upper = UiText("+250 ms", 532, 510, 14, muted);
            upper.Origin = Anchor.CentreRight;
            Add(upper);
            Caption("白线为进入触区，黄线为晚 210 ms 的按键", 26, 542, 15, muted, 510);
            Caption("仅影响校验警告，不改变谱面或播放。", 26, 592, 15, muted, 510);
        }

        static float XAt(int ms) => 32 + (ms + 100) * (500f / 350);

        Circle Disc(float x, float y, float r, string colour, float alpha)
        {
            var shape = new Circle { Origin = Anchor.Centre, Position = new(x, y), Size = new(2 * r), Colour = Col(colour), Alpha = alpha };
            Add(shape);
            return shape;
        }

        void Caption(string key, float x, float y, float size, string colour, float max)
        {
            var label = UiText("", x, y, size, colour, true, max);
            captions.Add((label, key));
            Add(label);
        }

        public void ShowExample(bool show, Vector2 window, MuriOptions options, int locale)
        {
            if (show != (Shown != null)) this.FadeTo(show ? 1 : 0, 180, Easing.OutQuint);
            if (!show) { Shown = null; return; }
            Position = new((drawerWidth + window.X) / 2, window.Y / 2);
            Scale = new(Math.Clamp(Math.Min((window.X - drawerWidth - 32) / Width, (window.Y - 32) / Height), .1f, 1));
            if (Shown != options || language != locale)
            {
                Shown = options;
                language = locale;
                foreach (var (label, key) in captions) label.Text = Ui.Tr(key);
                touching = null;
                int px = options.HandRadiusPx(), thresholdMs = options.TapOnSlideMs;
                hand.Size = new(2 * pad * px / MuriOptions.PadRadiusA);
                reach.Size = new(2 * pad + hand.Width);
                radius.Text = $"{options.HandRadiusPercent}%   ·   {px} px";
                limit.Text = $"{MuriOptions.PadRadiusA + px} px";
                threshold.Text = $"{thresholdMs} ms";
                interval.Text = $"{-options.EarlyMs()} ms   …   +{thresholdMs} ms";
                band.X = XAt(-options.EarlyMs());
                band.Width = XAt(thresholdMs) - band.X;
                example.Text = "210 ms   ·   " + (thresholdMs >= 210 ? Ui.Tr("范围内") : Ui.Tr("范围外"));
                example.Colour = Col(thresholdMs >= 210 ? gold : bright);
            }
            elapsed = (elapsed + Clock.ElapsedFrameTime) % 4800;
            float offset = travel * (float)Math.Cos(elapsed * Math.Tau / 4800);
            hand.X = centre.X = cx + offset;
            bool hit = Math.Abs(offset) <= reach.Width / 2;
            if (hit == touching) return;
            touching = hit;
            contact.Text = hit ? Ui.Tr("已触及 A1") : Ui.Tr("未触及 A1");
            contact.Colour = Col(hit ? gold : muted);
            reach.Alpha = hit ? .3f : .13f;
        }

        protected override bool OnHover(HoverEvent e) => true;
        protected override bool OnClick(ClickEvent e) => true;
    }
}
