namespace MaiEditor;

public partial class Studio
{
    sealed class ViewArea
    {
        public Vector2 Position, Size;
        public float X => Position.X;
        public float Y => Position.Y;
        public float Width => Size.X;
        public float Height => Size.Y;
    }
    readonly ViewArea backgroundArea = new(), captionLayer = new();
    readonly Dictionary<string, Texture> userTextures = new(StringComparer.OrdinalIgnoreCase);
    Texture? LocalImage(string? name) => name == null ? null : userTextures.GetValueOrDefault(name);
    static readonly WebRenderer renderer = new();
    sealed class WebRenderer { public readonly Texture WhitePixel = new("pixel", 1, 1); }
    DiscDisplay display = DiscDisplay.Normal;
    AlphaTimeline? shownAlpha;
    AlphaScreen? screen;
    bool onAlphaSurface;
    Vector2 AlphaLocal(Vector2 point) => point;
    void SyncScene()
    {
        bool wide = full || page == 1 && compact;
        captionLayer.Position = backgroundArea.Position = new(wide ? 0 : 240, full ? 0 : NoteTracks.Bottom);
        captionLayer.Size = backgroundArea.Size = new(wide ? W : W - 600, full ? H : workHeight);
        if (shownAlpha != chart.Alpha)
        {
            shownAlpha = chart.Alpha;
            screen = shownAlpha == null ? null : new AlphaScreen(shownAlpha);
        }
        onAlphaSurface = screen != null && !Reviewing;
        display = DiscDisplay.Normal with { JudgeInfo = cfg.ShowJudgeInfo ? 1 : 0, ComboInfo = cfg.ShowComboInfo ? 1 : 0,
            JudgeText = cfg.ShowJudgeText ? 1 : 0, Combo = cfg.ComboDisplay };
        if (screen != null)
        {
            screen.InitialDisplay = display;
            screen.BackgroundDim = cfg.Dim;
            screen.Seek(VisualTime);
            display = screen.Display;
        }
        if (page == 3) designShelf ??= new(this);
        else designShelf = null;
    }
    void DrawDiscScene()
    {
        var area = backgroundArea;
        Add(Primitive.Clip, area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, bright, 1);
        if (BackgroundEnabled && bgPath != "")
            Add(Primitive.Media, area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, bright, 1 - cfg.Dim).Value = cfg.FillVideo ? 1 : 0;
        noiseFrame = NoiseFrame.Empty;
        warningPlane = null;
        Disc();
        PresentNoise(System.Numerics.Matrix3x2.Identity);
        captionHits.Clear();
        if (screen != null)
        {
            foreach (var text in screen.Text)
            {
                Label(text.Text, centre.X, centre.Y + R * .7f, 25, bright, true, true, area.Size.X);
                if (text.Text.Length != 0) pool[used - 1].Alpha = text.Opacity;
            }
            if (page == 3) DrawMoveHandle();
        }
        Add(Primitive.EndClip, 0, 0, 0, 0, bright, 1);
    }
}
