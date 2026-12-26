// 浏览器端按背景、物件、屏幕滤镜、字幕的顺序合成，裁剪和命中使用同一逻辑视口。
using System.Runtime.InteropServices.JavaScript;
using Matrix = System.Numerics.Matrix3x2;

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
    static readonly WebRenderer renderer = new();
    sealed class WebRenderer { public readonly Texture WhitePixel = new("pixel", 1, 1); }
    DiscDisplay display = DiscDisplay.Normal;
    AlphaTimeline? shownAlpha;
    AlphaScreen? screen;
    bool onAlphaSurface;
    [JSImport("isVideoFrame", "studio")]
    private static partial bool IsVideoFrame();
    Matrix discMatrix = Matrix.Identity, hitMatrix = Matrix.Identity;
    void SyncScene()
    {
        captionLayer.Position = backgroundArea.Position = new(DiscLeft, full ? 0 : NoteTracks.Bottom);
        captionLayer.Size = backgroundArea.Size = new(DiscWidth, full ? H : workHeight);
        if (shownAlpha != SceneTimeline)
        {
            shownAlpha = SceneTimeline;
            screen = shownAlpha == null ? null : new AlphaScreen(shownAlpha);
            filterEpoch++;
            if (screen?.HasEffects == true)
                Signal("filters-init", shownAlpha!.Effects.Any(e => e.effect == "Shatter") ? "glass" : "");
        }
        onAlphaSurface = screen != null && !Reviewing && ShowingDisc;
        display = DiscDisplay.Normal with { JudgeInfo = cfg.ShowJudgeInfo ? 1 : 0, ComboInfo = cfg.ShowComboInfo ? 1 : 0,
            JudgeText = cfg.ShowJudgeText ? 1 : 0, Combo = cfg.ComboDisplay };
        if (onAlphaSurface && screen != null)
        {
            screen.InitialDisplay = display;
            screen.BackgroundDim = cfg.Dim;
            screen.Seek(VisualTime);
            display = screen.Display;
        }
        SyncAlphaMedia();
        if (page == 3) (designShelf ??= new(this)).SyncDesign();
        else if (!full && designShelf != null)
        {
            designShelf = null;
            ClearEffects();
        }
    }

    void PushTransform(Matrix matrix)
    {
        var item = Add(Primitive.Transform, matrix.M11, matrix.M12, matrix.M21, matrix.M22, bright, 1);
        item.Value = matrix.M31;
        item.Detail = matrix.M32;
    }

    // 圆盘中心和半径由共用 Disc 在这里之前计算，背景和物件分别绕同一个中心变换。
    void BeginDiscLayers()
    {
        showingVideo = !onAlphaSurface && PreviewMovie && IsVideoFrame();
        if (!onAlphaSurface || screen == null)
        {
            if (BackgroundEnabled)
            {
                // 普通 BG 铺满预览区，PV 按判定圈宽度或用户选定的铺满模式绘制。
                var media = Plane(Primitive.Media, 1 - cfg.Dim);
                media.Value = !showingVideo || cfg.FillVideo ? 1 : 2;
                media.Detail = R * VideoWidthPerRadius;
            }
            return;
        }
        var camera = SceneCamera(screen, false);
        discMatrix = camera.Transform(centre);
        hitMatrix = UpdateTargetTransform(discMatrix, screen.ScreenMirrorAxis);
        PushTransform(SceneCamera(screen, true).Transform(centre));
        DrawAlphaMedia();
        Plane(Primitive.EndClip);
        if (display.Inner > 0 || display.Outer > 0)
        {
            var shade = Plane(Primitive.Dim);
            shade.Scale = camera.Position;
            shade.Value = R * camera.Scale.X;
            shade.Detail = display.Inner;
            shade.TintWeight = display.Outer;
        }
        PushTransform(discMatrix);
    }

    void DrawDiscScene()
    {
        Plane(Primitive.Clip);
        bool effects = BeginFilters();
        noiseFrame = NoiseFrame.Empty;
        warningPlane = null;
        Disc();
        captionHits.Clear();
        movePivot = null;
        if (onAlphaSurface && screen != null)
        {
            Plane(Primitive.EndClip);
            PresentNoise(discMatrix);
            if (effects) Plane(Primitive.EndFilters);
            if (!hitMatrix.IsIdentity)
            {
                for (int i = 0; i < targets.Count; i++)
                    targets[i] = (ProjectPoint(targets[i].p, hitMatrix), targets[i].n);
            }
            DrawCaptions(screen);
        }
        Plane(Primitive.EndClip);
    }
}
