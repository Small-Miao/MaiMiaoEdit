using MajdataEdit;
using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    sealed class ViewArea
    {
        public Vector2 Position, Size;
    }
    readonly ViewArea backgroundArea = new(), captionLayer = new();
    readonly Dictionary<string, Texture> userTextures = new(StringComparer.OrdinalIgnoreCase);
    Texture? LocalImage(string? name) => name == null ? null : userTextures.GetValueOrDefault(name);
    static readonly WebRenderer renderer = new();
    sealed class WebRenderer { public readonly Texture WhitePixel = new("pixel", 1, 1); }
    AutoPreview previewStats = new([]);
    DiscDisplay display = DiscDisplay.Normal;
    AlphaTimeline? shownAlpha;
    AlphaScreen? screen;
    bool onAlphaSurface;
    bool PreviewIndicatorsVisible => !Reviewing && (full || page == 3);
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
        Disc();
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
    void DrawCombo()
    {
        var mode = display.Combo;
        var hit = previewStats.At(VisualTime);
        if (mode == EditorComboIndicator.None || mode == EditorComboIndicator.Combo && hit.Total == 0) return;
        var number = hit.Indicator(previewStats.Total, mode);
        var (name, format, tint) = mode switch
        {
            EditorComboIndicator.Combo => ("COMBO", "0", "FF6CA9"),
            EditorComboIndicator.ScoreDeluxe => ("DX SCORE", "0", "86EF82"),
            EditorComboIndicator.AchievementClassic or EditorComboIndicator.AchievementDownClassic => ("ACHIEVEMENT", "0.00'%'", gold),
            EditorComboIndicator.AchievementDeluxe or EditorComboIndicator.AchievementDownDeluxe => ("ACHIEVEMENT", "0.0000'%'", gold),
            _ => ("SCORE", "#,##0", "86EF82")
        };
        Label(name, centre.X, centre.Y - R * .102f, (int)(R * .053f), tint, true, true);
        Label(number.ToString(format, CultureInfo.InvariantCulture), centre.X, centre.Y + R * .02f, (int)(R * .15f), tint, true, true, R * .81f);
        pool[used - 1].Effect = 32;
    }
    void DrawPreviewStats()
    {
        var hit = previewStats.At(VisualTime);
        var total = previewStats.Total;
        float x = backgroundArea.Position.X + 15, y = backgroundArea.Position.Y + 26;
        if (display.JudgeInfo > 0)
        {
            foreach (var row in new[] { ("TAP", hit.Tap, total.Tap), ("HOLD", hit.Hold, total.Hold),
                ("SLIDE", hit.Slide, total.Slide), ("TOUCH", hit.Touch, total.Touch), ("BREAK", hit.Break, total.Break) })
            {
                Label(row.Item1, x, y, 12, muted, true);
                Label($"{row.Item2} / {row.Item3}", x + 65, y, 12);
                y += 20;
            }
        }
        if (display.ComboInfo > 0)
        {
            x += backgroundArea.Size.X - 167;
            Label($"{hit.Total}   /   {total.Total}", x, y = backgroundArea.Position.Y + 26, 18, cyan, true);
            Label($"{hit.Deluxe(total):0.0000}%", x, y + 25, 17, gold, true);
        }
    }
}
