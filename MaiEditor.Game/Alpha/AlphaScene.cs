namespace MaiEditor;

public partial class Studio
{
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
        stage.Add(backgroundSlot);
        backgroundSlot.Add(backgroundArea);
        stage.Add(alphaSurface);
        alphaSurface.Add(alphaWorld);
        alphaWorld.Add(alphaBackground);
        PrepareMedia();
        alphaWorld.Add(alphaCover);
        alphaWorld.Add(alphaDisc);
        alphaDisc.Add(alphaDisc.Arcs);
        alphaDisc.Add(alphaSurface.Warnings);
        stage.Add(captionLayer);
    }

    void SyncAlpha()
    {
        bool active = chart.Alpha != null && (full || page is 1 or 3 || alphaDesk != null) && welcome == null;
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
        if (shownAlpha != chart.Alpha)
        {
            shownAlpha = chart.Alpha;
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
        var flip = screen["Flip"].Event;
        bool notesOnly = flip?.flipNotesOnly == true;
        float scale = Math.Clamp(1 + screen.Value("Zoom"), .1f, 8);
        void Transform(Container layer, System.Numerics.Vector2 move, float rotation, bool reflected)
        {
            layer.OriginPosition = centre;
            var offset = new System.Numerics.Vector2(move.X * backgroundArea.Width, -move.Y * backgroundArea.Height);
            if (reflected) offset = AlphaScreen.MirrorPoint(offset, AlphaScreen.MirrorAxis(flip!.paramA));
            layer.Position = centre + new Vector2(offset.X, offset.Y);
            layer.Rotation = reflected ? -2 * flip!.paramA + rotation : -rotation;
            layer.Scale = new Vector2(scale, reflected ? -scale : scale);
        }
        Transform(alphaDisc, screen.Offset, screen.Value("Rotate"), notesOnly);
        if (comboLayer.Alpha > 0)
        {
            // 抵消物件层的移动、缩放和反射，保持圆心文字与相机对齐。
            comboLayer.Position = alphaDisc.ToLocalSpace(stage.ToScreenSpace(centre));
            comboLayer.Rotation = notesOnly ? alphaDisc.Rotation : -alphaDisc.Rotation;
            comboLayer.Scale = new(1 / alphaDisc.Scale.X, 1 / alphaDisc.Scale.Y);
        }
        Transform(alphaBackground, screen.VideoOffset, screen.Value("RotatePV"), false);
        alphaCover.Texture = renderer.WhitePixel;
        alphaCover.Position = backgroundArea.Position;
        alphaCover.Size = backgroundArea.Size;
        var coverCentre = stage.ToScreenSpace(alphaDisc.Position);
        float coverRadius = (stage.ToScreenSpace(alphaDisc.Position + new Vector2(R * scale, 0)) - coverCentre).Length;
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
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(alphaDisc.Rotation));
        foreach (var (position, note) in alphaDisc.Targets)
        {
            Vector2 v = (position - centre) * alphaDisc.Scale;
            var at = alphaDisc.Position + new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
            if (screen.ScreenMirrorAxis != default)
            {
                var origin = backgroundArea.Position + backgroundArea.Size * .5f;
                var reflected = AlphaScreen.MirrorPoint(new(at.X - origin.X, at.Y - origin.Y), screen.ScreenMirrorAxis);
                at = origin + new Vector2(reflected.X, reflected.Y);
            }
            targets.Add((at, note));
        }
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
