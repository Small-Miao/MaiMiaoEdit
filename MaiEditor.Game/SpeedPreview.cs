using osu.Framework.Input.Events;
using osu.Game.Graphics.Sprites;
using Fill = osu.Framework.Graphics.Shapes.Box;
namespace MaiEditor;

public partial class Studio
{
    // 试听窗使用合成谱面和独立循环时钟，复用正式预览的速度、轨迹和皮肤计算。
    sealed partial class SpeedPreview : Container
    {
        readonly Studio app;
        readonly NoteLayer layer = new() { Position = new(0, 60), Size = new(542, 522) };
        readonly Chart chart;
        readonly OsuSpriteText values;
        readonly QuietAction pause;
        bool visible, stopped;
        double elapsed;

        public int VisibleObjects => visible ? layer.Targets.Count : 0;

        public SpeedPreview(Studio owner)
        {
            app = owner;
            chart = new Document(Document.Set(Document.Empty, "inote_5",
                "\n(135){4},,1,3h[4:2],B6,8p4[4:2],2,5,E2,6h[4:2],4,2-6[4:2],A3,7,5,1,,,,E")).Read();
            Size = new(542, 644);
            Origin = Anchor.Centre;
            Masking = true;
            CornerRadius = 15;
            Alpha = 0;
            layer.Add(layer.Arcs);
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = preferencesPalette.Background5 });
            Add(Block(0, 60, 542, 522, "08070C"));
            Add(Glyph(FontAwesome.Solid.Play, 31, 30, 15, PaletteHex(preferencesPalette.Highlight1)));
            Add(UiText(Ui.Tr("流速预览"), 54, 30, 21, bright, true));
            Add(UiText("135 BPM", 335, 30, 16, PaletteHex(preferencesPalette.Light1), true));
            Add(pause = new QuietAction("", 432, 10, 42, 40, () =>
            {
                stopped = !stopped;
                pause!.Symbol!.Icon = stopped ? FontAwesome.Solid.Play : FontAwesome.Solid.Pause;
            }, FontAwesome.Solid.Pause));
            Add(new QuietAction("", 481, 10, 42, 40, () => elapsed = 0, FontAwesome.Solid.Redo));
            Add(layer);
            Add(values = UiText("", 271, 612, 17, bright, true, 505));
            values.Origin = Anchor.Centre;
        }

        public void ShowExample(bool show, Vector2 window)
        {
            if (visible != show)
            {
                visible = show;
                this.FadeTo(show ? 1 : 0, 240, Easing.OutQuint);
                this.ScaleTo(show ? 1 : .94f, 320, Easing.OutQuint);
            }
            if (!visible) return;
            Position = new((drawerWidth + window.X) / 2, window.Y / 2);
            if (!stopped) elapsed = (elapsed + Clock.ElapsedFrameTime) % (16 * 60000d / 135);
            var c = app.cfg;
            float hold = c.HoldSpeed > 0 ? c.HoldSpeed : c.Speed;
            values.Text = $"Tap / Slide   {c.Speed:0.##}       Hold   {hold:0.##}       Touch   {c.TouchSpeed:0.##}";
            app.DrawSpeedExample(layer, chart, elapsed + 315);
        }

        protected override bool OnHover(HoverEvent e) => true;
        protected override bool OnClick(ClickEvent e) => true;
    }

    void DrawSpeedExample(NoteLayer sample, Chart map, double at)
    {
        var previous = ui;
        try
        {
            ui = sample;
            ui.Used = 0;
            centre = ui.Size / 2;
            R = 209 * cfg.Scale;
            targets.Clear();
            guideStars.Clear();
            Pic("outline", centre.X, centre.Y, R * 2.04f, 0, .84f);
            DrawMapNotes(map, at, 0, null);
            Finish();
        }
        finally { ui = previous; }
    }
}
