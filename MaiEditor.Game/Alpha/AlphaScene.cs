// 两个宿主使用相同的镜头原点、旋转方向、镜像轴和物件命中坐标。
using Matrix = System.Numerics.Matrix3x2;
using ScenePoint = System.Numerics.Vector2;

namespace MaiEditor;

public partial class Studio
{
    // 这里只改变绘制和命中计算。始终用完整谱面解析时间、音效和事件，F5 与离线渲染走全谱。
    bool RenderChartEffects => full || page != 1 || cfg.ComposeEffects;
    AlphaTimeline? SceneTimeline => RenderChartEffects ? chart.Alpha : null;

    readonly record struct Camera(Vector2 Position, Vector2 Scale, float Rotation)
    {
        public Matrix Transform(Vector2 pivot) => Matrix.CreateTranslation(-pivot.X, -pivot.Y)
            * Matrix.CreateScale(Scale.X, Scale.Y)
            * Matrix.CreateRotation(float.DegreesToRadians(Rotation))
            * Matrix.CreateTranslation(Position.X, Position.Y);
    }

    Camera SceneCamera(AlphaScreen state, bool background)
    {
        var flip = state["Flip"].Event;
        bool reflected = !background && flip?.flipNotesOnly == true;
        float scale = Math.Clamp(1 + state.Value("Zoom"), .1f, 8);
        float rotation = state.Value(background ? "RotatePV" : "Rotate");
        var move = background ? state.VideoOffset : state.Offset;
        var offset = new ScenePoint(move.X * backgroundArea.Width, -move.Y * backgroundArea.Height);
        if (reflected) offset = AlphaScreen.MirrorPoint(offset, AlphaScreen.MirrorAxis(flip!.paramA));
        return new(centre + new Vector2(offset.X, offset.Y), new(scale, reflected ? -scale : scale),
            reflected ? -2 * flip!.paramA + rotation : -rotation);
    }

    // 物件命中表存放屏幕位置，放置、吸附与滑轨编辑则要回到圆盘坐标。
    Matrix localMatrix = Matrix.Identity;
    Vector2 AlphaLocal(Vector2 point) => onAlphaSurface ? ProjectPoint(point, localMatrix) : point;
    Vector2 DiscPointer => AlphaLocal(mouse);

    Matrix UpdateTargetTransform(Matrix disc, ScenePoint axis)
    {
        if (axis != default)
        {
            var middle = backgroundArea.Position + backgroundArea.Size * .5f;
            var x = AlphaScreen.MirrorPoint(ScenePoint.UnitX, axis);
            var y = AlphaScreen.MirrorPoint(ScenePoint.UnitY, axis);
            disc *= Matrix.CreateTranslation(-middle.X, -middle.Y)
                * new Matrix(x.X, x.Y, y.X, y.Y, 0, 0) * Matrix.CreateTranslation(middle.X, middle.Y);
        }
        if (!Matrix.Invert(disc, out localMatrix)) localMatrix = Matrix.Identity;
        return disc;
    }

    static Vector2 ProjectPoint(Vector2 position, Matrix transform)
    {
        var point = ScenePoint.Transform(new ScenePoint(position.X, position.Y), transform);
        return new(point.X, point.Y);
    }

#if !WEB
    readonly Container backgroundSlot = new() { RelativeSizeAxes = Axes.Both };
    readonly Container alphaWorld = new(), alphaBackground = new();
    readonly NoteLayer alphaDisc = new() { RelativeSizeAxes = Axes.Both };
    readonly AlphaSprite alphaCover = new();
    readonly AlphaSurface alphaSurface = new() { Alpha = 0 };
    readonly Container captionLayer = new() { Masking = true, Alpha = 0 };
    AlphaTimeline? shownAlpha;
    AlphaScreen? screen;
    bool onAlphaSurface;
    DiscDisplay display = DiscDisplay.Normal;

    void PrepareAlpha()
    {
        sceneSlot.Add(backgroundSlot);
        backgroundSlot.Add(backgroundArea);
        sceneSlot.Add(alphaSurface);
        alphaSurface.Add(alphaWorld);
        alphaWorld.Add(alphaBackground);
        PrepareMedia();
        alphaWorld.Add(alphaCover);
        alphaWorld.Add(alphaDisc);
        alphaDisc.Add(alphaDisc.Arcs);
        alphaDisc.Add(alphaSurface.Warnings);
        sceneSlot.Add(captionLayer);
    }

    void SyncAlpha()
    {
        bool active = SceneTimeline != null && ShowingDisc && welcome == null;
#if !ANDROID
        active &= !Reviewing;
#endif
        if (active != onAlphaSurface)
        {
            var before = onAlphaSurface ? alphaBackground : backgroundSlot;
            var after = active ? alphaBackground : backgroundSlot;
            before.Remove(backgroundArea, false);
            after.Add(backgroundArea);
            // Alpha 由外层视口统一裁剪，移动或旋转前保留媒体完整画幅。
            backgroundArea.Masking = !active;
            artwork.RelativeSizeAxes = active ? Axes.None : Axes.Both;
            artwork.FillMode = active ? FillMode.Stretch : FillMode.Fill;
            if (!active) artwork.Size = Vector2.One;
            var from = onAlphaSurface ? alphaDisc : ui;
            var to = active ? alphaDisc : ui;
            from.Remove(beatLayer, false);
            from.Remove(comboLayer, false);
            to.Add(beatLayer);
            to.Add(comboLayer);
            alphaSurface.Alpha = captionLayer.Alpha = active ? 1 : 0;
            onAlphaSurface = active;
            alphaSurface.ResetHistory();
        }
        if (shownAlpha != SceneTimeline)
        {
            shownAlpha = SceneTimeline;
            screen = shownAlpha == null ? null : new AlphaScreen(shownAlpha);
            alphaSurface.ResetHistory();
        }
        display = DiscDisplay.Normal with
        {
            JudgeInfo = cfg.ShowJudgeInfo ? 1 : 0,
            ComboInfo = cfg.ShowComboInfo ? 1 : 0,
            JudgeText = cfg.ShowJudgeText ? 1 : 0,
            Combo = cfg.ComboDisplay
        };
        if (!active || screen == null) return;
        screen.InitialDisplay = display;
        screen.BackgroundDim = cfg.Dim;
        screen.Seek(VisualTime);
        display = screen.Display;
        alphaSurface.Position = captionLayer.Position = backgroundArea.Position;
        alphaSurface.Size = captionLayer.Size = backgroundArea.Size;
        alphaWorld.Position = -backgroundArea.Position;
        alphaWorld.Size = alphaBackground.Size = new(W, H);
    }

    void DrawDiscScene()
    {
        if (!onAlphaSurface || screen == null)
        {
            Disc();
            return;
        }
        var previous = ui;
        ui = alphaDisc;
        noiseFrame = NoiseFrame.Empty;
        try
        {
            used = 0;
            eachLayer.Alpha = 0;
            Disc();
            Finish();
        }
        finally { ui = previous; }

        centre = alphaDisc.Centre;
        R = alphaDisc.Radius;
        var disc = SceneCamera(screen, false);
        void Transform(Container layer, Camera camera)
        {
            layer.OriginPosition = centre;
            layer.Position = camera.Position;
            layer.Rotation = camera.Rotation;
            layer.Scale = camera.Scale;
        }
        Transform(alphaDisc, disc);
        if (comboLayer.Alpha > 0)
        {
            // 抵消物件层的移动、缩放和反射，保持圆心文字与相机对齐。
            comboLayer.Position = alphaDisc.ToLocalSpace(stage.ToScreenSpace(centre));
            comboLayer.Rotation = disc.Scale.Y < 0 ? alphaDisc.Rotation : -alphaDisc.Rotation;
            comboLayer.Scale = new(1 / alphaDisc.Scale.X, 1 / alphaDisc.Scale.Y);
        }
        Transform(alphaBackground, SceneCamera(screen, true));
        alphaCover.Texture = renderer.WhitePixel;
        alphaCover.Position = backgroundArea.Position;
        alphaCover.Size = backgroundArea.Size;
        var coverCentre = stage.ToScreenSpace(alphaDisc.Position);
        float coverRadius = (stage.ToScreenSpace(alphaDisc.Position + new Vector2(R * disc.Scale.X, 0)) - coverCentre).Length;
        alphaCover.Cover(display.Inner, display.Outer, coverRadius, coverCentre);
        var warningLayer = alphaSurface.Warnings;
        if (noiseFrame.Warnings.Length > 0 && warningLayer.Depth != warningDepth)
            alphaDisc.ChangeChildDepth(warningLayer, warningDepth);
        warningLayer.Present(noiseFrame, centre, R, screen.Time);
        // 预警跟随物件图层。生效区在该图层完成移动、旋转、镜像与缩放后投影到画面。
        var projection = System.Numerics.Matrix3x2.Identity;
        if (noiseFrame.Active.Length > 0)
        {
            var offset = alphaDisc.Position - backgroundArea.Position;
            projection = System.Numerics.Matrix3x2.CreateScale(alphaDisc.Scale.X * R / NoiseField.Radius, alphaDisc.Scale.Y * R / NoiseField.Radius)
                * System.Numerics.Matrix3x2.CreateRotation(float.DegreesToRadians(alphaDisc.Rotation))
                * System.Numerics.Matrix3x2.CreateTranslation(offset.X, offset.Y)
                * System.Numerics.Matrix3x2.CreateScale(1 / Math.Max(1, backgroundArea.Width), 1 / Math.Max(1, backgroundArea.Height));
        }
        alphaSurface.Present(screen, noiseFrame.Active, projection);
        targets.Clear();
        var transform = UpdateTargetTransform(disc.Transform(centre), screen.ScreenMirrorAxis);
        foreach (var (position, note) in alphaDisc.Targets)
            targets.Add((ProjectPoint(position, transform), note));
        DrawCaptions(screen);
    }

#endif
    void DrawJudgeLine()
    {
        if (display.Opacity <= .001) return;
        float opacity = (onAlphaSurface ? 1 : .8f) * display.Opacity;
        int first = used;
        if (display.Style == 3)
        {
            Ring(centre.X, centre.Y, R * 1.015f, bright, 3, opacity);
            for (int lane = 1; lane <= 8; lane++)
            {
                var a = KeyAt(lane, "", .973f);
                var b = KeyAt(lane, "", 1.027f);
                Line(a, b, Math.Max(1.3f, R * .012f), bright, opacity);
            }
        }
        else Pic("outline", centre.X, centre.Y, R * 2.04f, 0, opacity);
        for (int i = first; i < used; i++) pool[i].Colour = new Color4(display.Color.X, display.Color.Y, display.Color.Z, 1);
        if (display.Overlay > 0)
        {
            Ring(centre.X, centre.Y, R * .974f, bright, 2, display.Overlay * .65f);
            for (int lane = 1; lane <= 8; lane++)
            {
                var p = KeyAt(lane, "", .92f);
                Dot(p.X, p.Y, R * .013f, bright, display.Overlay);
            }
        }
        if (display.Expansion is float angle) Pic("outline", centre.X, centre.Y, R * 2.04f, angle, opacity);
    }
}
