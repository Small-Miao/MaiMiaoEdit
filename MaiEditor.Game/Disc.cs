// 同一个圆盘用于在编辑时定位和按音频时钟演示。
namespace MaiEditor;

public partial class Studio
{
    readonly Dictionary<(Slide, int), Geometry> shapes = [];
    static readonly string[] eachLines = ["Guide_EachLine1", "Guide_EachLine2", "Guide_EachLine3", "Guide_EachLine4"];

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<Slide>, SlideRuns> runs = new();
    SlideRuns? Runs(IReadOnlyList<Slide> slides) =>
        slides.Count < 16 ? null : runs.GetValue(slides, static list => new SlideRuns(list));

    List<(Vector2 p, Note n)> targets => ui.Targets;
    float R { get => ui.Radius; set => ui.Radius = value; }
    Vector2 centre { get => ui.Centre; set => ui.Centre = value; }
    Vector2 OnDisc(System.Numerics.Vector2 v, float r = 1) => centre + new Vector2(v.X, v.Y) * R * r;
    Vector2 KeyAt(int lane, string zone = "", float r = 1) => OnDisc(Geometry.Key(lane, zone), r);
    static float Angle(Vector2 d) => (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI);
    // 旧版 HS 也会写入 Note.Speed，关闭编排特效时不能再叠加一次。
    double Speed(Note n, Settings cfg) => (RenderChartEffects ? Math.Max(.01, n.Speed) : 1) *
        (n.Touch ? cfg.TouchSpeed : PreviewSpeed.Units(n.IsHold && cfg.HoldSpeed > 0 ? cfg.HoldSpeed : cfg.Speed));
    double Lead(Note n, Settings cfg) => PreviewSpeed.Lead(Speed(n, cfg), n.Touch);
    // 采用 osu! 圆形吸附网格同款 CircularProgress，按连续半径绘制边缘。
#if !WEB
    readonly Container<osu.Framework.Graphics.UserInterface.CircularProgress> beatLayer = new() { RelativeSizeAxes = Axes.Both };
#endif
    BeatDisplay BeatMode => !cfg.RhythmLines ? BeatDisplay.Off : cfg.FollowNoteSpeed ? BeatDisplay.FollowSpeed : BeatDisplay.Adaptive;
    string BeatModeName => BeatMode switch { BeatDisplay.Adaptive => Ui.Tr("自适应"), BeatDisplay.FollowSpeed => Ui.Tr("跟随流速"), _ => Ui.Tr("关") };
    void CycleBeatMode()
    {
        var current = BeatMode;
        cfg.RhythmLines = current != BeatDisplay.FollowSpeed;
        cfg.FollowNoteSpeed = current == BeatDisplay.Adaptive;
        saveAt = Clock.CurrentTime + 350;
    }
    void DrawBeatRings(double now)
    {
        if (cfg.RingBrightness <= 0)
            return;
#if !WEB
        float depth = .5f - used;
        if (beatLayer.Depth != depth)
            ui.ChangeChildDepth(beatLayer, depth);
        beatLayer.Alpha = 1;
        int count = 0;
#endif
        var mode = BeatMode;
        double travel = BeatPreview.Travel(EditMap.At(now), cfg.Speed, mode);
        foreach (var beat in BeatPreview.Visible(EditMap, now, travel, divisor, meter, mode))
        {
            float progress = (float)(1 - BeatPreview.Remaining(EditMap, now, beat.Time, travel, mode));
            if (progress <= 0 || progress >= 1)
                continue;
            float fade = Math.Clamp(progress * 4, 0, 1);
            if (mode == BeatDisplay.Adaptive)
            {
                fade *= (.38f + .62f * progress * progress) * (beat.Whole ? 1 : .72f);
            }
            float radius = R * progress;
            float width = cfg.RingThickness * beat.Style.Width;
            float outer = radius + width / 2;
#if WEB
            float alpha = cfg.RingBrightness * beat.Style.Height * fade;
            Arc(centre, outer, width, beat.Style.Colour, alpha, 0, 1);
            if (alpha > 0 && beat.Time <= Duration)
#else
            if (count == beatLayer.Count)
                beatLayer.Add(new osu.Framework.Graphics.UserInterface.CircularProgress { Origin = Anchor.Centre, Progress = 1 });
            var ring = beatLayer[count++];
            ring.Position = centre;
            ring.Size = new Vector2(outer * 2);
            ring.InnerRadius = Math.Min(1, width / outer);
            ring.Colour = Col(beat.Style.Colour);
            ring.Alpha = cfg.RingBrightness * beat.Style.Height * fade;
            if (ring.Alpha > 0 && beat.Time <= Duration)
#endif
                visibleRings.Add(new(radius, beat.Time));
        }
#if !WEB
        for (int i = count; i < beatLayer.Count; i++)
            beatLayer[i].Alpha = 0;
#endif
    }
#if !WEB
    Container<osu.Framework.Graphics.UserInterface.CircularProgress> eachLayer => ui.Arcs;
    // 圆弧从正上方顺时针绘制，反向短弧通过交换起点实现。
    void EachArc(int index, float angle, double sweep, float radius, float opacity = 1)
    {
        if (index == eachLayer.Count)
            eachLayer.Add(new osu.Framework.Graphics.UserInterface.CircularProgress { Origin = Anchor.Centre, Colour = Col(gold) });
        var arc = eachLayer[index];
        float outer = radius + 1;
        arc.Position = centre;
        arc.Size = new Vector2(outer * 2);
        arc.InnerRadius = Math.Min(1, 2 / outer);
        arc.Rotation = angle;
        arc.Progress = sweep;
        arc.Alpha = .58f * opacity;
    }
#else
    void EachArc(int index, float angle, double sweep, float radius, float opacity = 1) =>
        Arc(centre, radius + 1, 2, gold, .58f * opacity, angle, (float)sweep);
#endif
    void Disc()
    {
        if (!full) discSelectArea = new(DiscLeft, NoteTracks.Bottom, DiscWidth, workHeight);
        centre = backgroundArea.Position + backgroundArea.Size * .5f;
        float radius = full ? Math.Min(Math.Min(W, H) * .404f, PreviewRadiusLimit(centre.Y)) : Math.Min(workHeight * .385f, backgroundArea.Width * .40f);
        if (!full && page == 3 && cfg.DesignStats)
        {
            // 为右下统计框与判定外圈留出间隔，保持字幕与镜头的坐标系不变。
            float scale = PreviewStatsScale;
            float gapX = Math.Max(0, backgroundArea.Width / 2 - 199 * scale);
            float gapY = Math.Max(0, workHeight / 2 - 265 * scale);
            radius = Math.Min(radius, MathF.Sqrt(gapX * gapX + gapY * gapY) / 1.25f);
        }
        R = radius * cfg.Scale;
#if WEB
        BeginDiscLayers();
#else
        video?.Layout(R, backgroundArea.Size, cfg.FillVideo, onAlphaSurface);
        if (onAlphaSurface)
        {
            if (artwork.Texture != null) artwork.Size = ChartVideo.FrameSize(artwork.Texture, R, backgroundArea.Size, cfg.FillVideo, true);
            outgoing.Layout(R, backgroundArea.Size, cfg.FillVideo);
            incoming.Layout(R, backgroundArea.Size, cfg.FillVideo);
        }
#endif
        if ((cfg.Sensors || extensionShelf != null || alphaDesk?.Picking == true) && !full && !PickingZones)
            DrawSensors();
        else if (BackgroundEnabled && !onAlphaSurface && !PlainDisc)
            Dot(centre.X, centre.Y, R * 1.14f, "000000", .55f);
        if (PickingZones && !pending.Active)
            DrawZoneGuide();
        if (PreviewIndicatorsVisible) DrawCombo();
        visibleRings.Clear();
        if (cfg.RhythmLines && session == null)
            DrawBeatRings(VisualTime);
#if WEB
        if (onAlphaSurface) warningPlane = Plane(Primitive.NoiseWarning, 0);
#else
        if (ui == alphaDisc) warningDepth = .5f - used;
#endif
        DrawJudgeLine();
        var pointer = DiscPointer;
        for (int lane = 1; lane <= 8; lane++)
        {
            var p = KeyAt(lane);
            var label = KeyAt(lane, "", 1.09f);
            if (cfg.Numbers && !full && !cfg.Sensors && !PickingZones)
                Label(lane.ToString(), label.X, label.Y, 18, bright, true, true);
            if (Math.Abs(pointer.X - p.X) < 26 && Math.Abs(pointer.Y - p.Y) < 26 && page == 1 && !full && !PickingZones && tool < 4)
                Ring(p.X, p.Y, 28, pink, 20);
        }
        double now = VisualTime;
        targets.Clear();
        guideStars.Clear();
        if (session != null)
        {
            // 草稿已绘制全部分支，跳过原始物件和打击特效，避免旧轨迹盖住控制点。
            Dot(centre.X, centre.Y, R * 1.13f, "000000", pending.Active ? .66f : .48f);
            DrawEditing(session);
            if (PickingZones && pending.Active)
                DrawZoneGuide();
            DrawDraft();
            DrawStroke();
            DrawNodes();
            DrawDiscGhosts(now);
            return;
        }
        if (PreviewIndicatorsVisible)
        {
            if (cfg.Effects) DrawFirework(now);
            if (cfg.NoteGuides) DrawNoteGuides(now);
        }
        DrawStreamReferences(now);
        DrawMapNotes(EditMap, now, 0, null);
        if (LayerSurface && layers.HasLocks) targets.RemoveAll(hit => layers.Locked(hit.n.Stream));
        if (PreviewIndicatorsVisible)
            DrawJudgements(now);
#if !ANDROID && !WEB
        if (movieExport != null) return;
#endif
        if (extensionShelf != null)
        {
            if (DrawingExtension && !Playing) Dot(centre.X, centre.Y, R * 1.13f, "000000", .57f);
            DrawExtension();
            DrawDiscGhosts(now);
            return;
        }
        if (alphaDesk != null)
        {
            alphaDesk.Guides();
            return;
        }
        if (!full && (pending.Active || drag == "brush" || activeNode != null))
            Dot(centre.X, centre.Y, R * 1.13f, "000000", .66f);
        DrawPlacementSnap();
        if (PickingZones && pending.Active)
            DrawZoneGuide();
        DrawDraft();
        DrawStroke();
        DrawNodes();
        DrawDiscGhosts(now);
        if (drag != "brush" && !PickingZones && !full && page == 1 && tool > 0 && PlacementSnap(pointer) == null && Math.Abs((pointer - centre).Length - R) < 36 && tool < 4)
        {
            var p = KeyAt(Lane(pointer));
            Pic(tool == 3 ? "star" : tool == 2 ? "hold" : "tap", p.X, p.Y, 50, 0, .48f);
        }
    }
#if !ANDROID
    // 点击仍覆盖每一个轨迹箭头，选框和协作占用只标记可见的物件头或引导星。
    readonly List<(Vector2 At, Note Note)> markerTargets = [];
    readonly HashSet<Note> markedHeads = new(ReferenceEqualityComparer.Instance);
#endif
    // 单机、协作和审阅共用物件渲染。双盘共用圆弧对象池，各自在自己的盘心绘制。
    int DrawMapNotes(Chart map, double now, int arcCount, Dictionary<Note, NoteHighlight>? differences,
        List<Note>? ghosts = null)
    {
        var notes = ghosts == null ? VisibleNotes(map, now) : System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ghosts);
        var alpha = PlaybackFor(map);
        if (alpha != null && ghosts == null) DrawNoise(map, alpha, now);
        float arcDepth = .5f - used;
#if !WEB
        if (arcCount == 0 && eachLayer.Depth != arcDepth)
            ui.ChangeChildDepth(eachLayer, arcDepth);
#endif
        bool dense = notes.Length > 64;
        Note? previous = null;
        double afterSlide = Math.Max(320, Math.Max(cfg.StarTrail, cfg.StarLinger));
        foreach (var n in notes)
        {
            if (ghosts != null && n.End < now - afterSlide) continue;
            if (alpha == null && n.Time - now > Lead(n, cfg))
                continue;
            if (ghosts == null && n.Each && cfg.Each && !n.Touch && !n.Hidden && n.Time >= now)
            {
                if (previous != null && Math.Abs(previous.Time - n.Time) < .0001)
                {
                    float f = (float)Math.Clamp(1 + (now - n.Time) * Speed(n, cfg) / 4800, 1.225 / 4.8, 1);
                    var (angle, sweep) = Geometry.EachArc(previous.Lane, n.Lane);
                    float opacity = 1;
                    if (alpha != null)
                    {
                        var position = alpha.Position(n, now);
                        f = Math.Abs(position.Radius) / 4.8f;
                        float a = (previous.Lane - (previous.DKey ? 1 : .5f)) * 45;
                        float b = (n.Lane - (n.DKey ? 1 : .5f)) * 45;
                        float delta = (b - a + 540) % 360 - 180;
                        angle = a + Math.Min(delta, 0) + (position.Radius < 0 ? 180 : 0);
                        sweep = Math.Abs(delta) / 360;
                        opacity = position.Scale * alpha.LineOpacity(n, now);
                    }
                    if (sweep > 0 && opacity > 0 && f is > .001f and < 8)
                    {
                        if (PreviewIndicatorsVisible && Math.Abs(sweep * 8 - Math.Round(sweep * 8)) < .001)
                        {
                            string line = eachLines[(int)Math.Round(sweep * 8) - 1];
                            var texture = Skin(line);
                            float width = R * f * (980f / 480);
                            ui.Batch = dense;
                            Flat(texture, centre.X, centre.Y, width, width * texture.Height / texture.Width, bright,
                                opacity, angle - 22.5f, ringGuides.Contains(texture));
                            ui.Batch = false;
                        }
                        else
                            EachArc(arcCount++, angle, sweep, R * f, opacity);
                    }
                }
                previous = n;
            }
            if (n.Carrier || n.Slides.Count == 0) continue;
            var groups = Runs(n.Slides);
            for (int i = 0; i < n.Slides.Count;)
            {
                int copies = groups?.At(i) ?? 1;
                Trace(n, n.Slides[i], now, differences?.GetValueOrDefault(n) ?? default, alpha, copies);
                i += copies;
            }
        }
#if !ANDROID
        int headStart = targets.Count;
#endif
        foreach (var star in guideStars)
        {
            int begin = used;
            var highlight = differences?.GetValueOrDefault(star.Note) ?? default;
            if (highlight.Edge is { } colour)
                ChangeEdge(star.Skin, star.Position, star.Width, star.Angle, star.Opacity, false, colour);
            Pic(star.Skin, star.Position.X, star.Position.Y, star.Width, star.Angle, star.Opacity * highlight.Fill);
            if (alpha != null)
                StyleSprites(begin, star.Position, alpha.Style(star.Note, now, star.Slide, true),
                    star.Slide.Break && !star.Slide.Mine);
            if (star.Copies > 1) ((AlphaSprite)pool[used - 1]).Repeat(star.Copies);
            if (used > begin && pool[used - 1].Alpha > 0) targets.Add((star.Position, star.Note));
        }
#if !WEB
        eachLayer.Alpha = arcCount > 0 ? 1 : 0;
        for (int i = arcCount; i < eachLayer.Count; i++)
            eachLayer[i].Alpha = 0;
#endif
        float headOpacity = track.IsRunning || full ? 1 : .96f;
        for (int i = notes.Length - 1; i >= 0; i--)
        {
            var n = notes[i];
            if (n.Carrier && alpha != null)
            {
                foreach (var s in n.Slides)
                    Carrier(n, s, alpha, now, differences?.GetValueOrDefault(n) ?? default);
                continue;
            }
            if (n.Hidden || n.Noise || now > n.Time + n.Hold) continue;
            double wait = alpha == null || n.Touch ? Lead(n, cfg) : 0;
            if (alpha == null && n.Time - now > wait) continue;
            var position = alpha?.Position(n, now);
            if (position is { Visible: false }) continue;
            double dist = alpha == null ? 4.8 + (now - n.Time) * Speed(n, cfg) / 1000 : 4.8;
            float f = (float)Math.Clamp(dist / 4.8, 1.225 / 4.8, 1);
            float a = headOpacity;
            var highlight = differences?.GetValueOrDefault(n) ?? default;
            var p = position is { } frame ? AlphaPoint(n, frame.Radius) : KeyAt(n.Lane, n.Zone, n.Touch ? 1 : f);
            if ((p - centre).LengthSquared > R * R * 64) continue;
            var style = alpha?.Style(n, now) ?? AlphaStyle.Normal;
            bool highlighted = selected.Count != 0 && (selected.Contains(n) || n.Slides.Count > 1 && selected.Overlaps(Edits.VisualNotes(n)));
            if (style.Opacity <= 0 && !highlighted) continue;
            targets.Add((p, n));
            bool mineArt = n.Mine && alpha == null;
            var variant = SkinVariant(n.Flags.Contains('b'), n.Each && !n.Mine, mineArt);
            float w = R * (1.22f / 4.8f) * (position?.Scale ?? (float)Math.Clamp(dist * .4 + .51, .001, 1));
            if (differences == null && highlighted)
                Ring(p.X, p.Y, w * .8f, bright, 16);
            if (PreviewIndicatorsVisible && cfg.Markers && differences == null && n.PlayableHead && n.IsHold &&
                now >= n.Time && now < n.Time + n.Hold)
                DrawHoldLight(p, now - n.Time);
            int begin = used;
            float axis = 0;
            if (n.Touch)
            {
                DrawTouch(map, n, p, now, wait, highlight, position?.TouchProgress);
            }
            else if (n.IsHold)
            {
                var tail = position is { } hold ? AlphaPoint(n, hold.Tail) : KeyAt(n.Lane, "", Math.Clamp((float)(1 + (now - n.Time - n.Hold) * Speed(n, cfg) / 4800), 1.225f / 4.8f, 1));
                axis = Angle((p - tail).LengthSquared < .001f ? p - centre : p - tail) + 90;
                HoldBody("hold" + variant + (now >= n.Time + 10 && !n.Mine ? "_on" : ""), p, tail, w, a, highlight, n.Alpha?.noteSkin);
                if (n.Flags.Contains('x'))
                    HoldBody("hold_ex", p, tail, w, a * highlight.Fill);
                if (PreviewIndicatorsVisible && cfg.NoteGuides && n.Hold > 0 &&
                    (position is { } tailFrame ? Math.Abs(tailFrame.Tail) > 1.225f : dist - n.Hold * Speed(n, cfg) / 1000 >= 1.225))
                {
                    string cap = n.Mine ? "Hold_Mine_End" : n.Flags.Contains('b') ? "Hold_Break_End" :
                        n.Each ? "Hold_Each_End" : "Hold_End";
                    Pic("Guide_" + cap, tail.X, tail.Y, R * 64 / 480, Angle(p - centre) + 90, a);
                }
            }
            else
            {
                string type = n.Star ? "star" : "tap", duo = n.DoubleStar ? "_double" : "";
                float angle = 0;
                if (n.Star)
                {
                    w *= cfg.StarScale * 1.033f;
                    if (cfg.Spin)
                        angle = StarAngle(n, now);
                }
                string head = mineArt && n.DoubleStar ? n.Flags.Contains('b') ? "star_break_double_mine" : "star_double_mine"
                    : type + variant + duo;
                if (highlight.Edge is { } edge) ChangeEdge(head, p, w, angle, a, false, edge);
                a *= highlight.Fill;
                var custom = LocalImage(n.Alpha?.noteSkin);
                if (dense && style == AlphaStyle.Normal)
                {
                    var texture = custom ?? Skin(head);
                    ui.Batch = true;
                    Flat(texture, p.X, p.Y, w, w * texture.Height / texture.Width, bright, a, angle);
                    ui.Batch = false;
                }
                else Pic(head, p.X, p.Y, w, angle, a, custom: custom);
                if (n.Flags.Contains('x'))
                    Pic(type + "_ex" + duo, p.X, p.Y, w * Skin(type + "_ex" + duo).Width / Skin(head).Width, angle, a);
            }
            if (alpha != null) StyleSprites(begin, p, style, n.Flags.Contains('b') && !n.Mine,
                axis: axis);
        }
#if !ANDROID
        if (ghosts != null)
        {
            // 单盘的删除提示只参与绘制，不能选中、抢占拖动或为新版重复生成引导星。
            targets.Clear();
            guideStars.Clear();
            return arcCount;
        }
        markerTargets.Clear();
        markedHeads.Clear();
        if (InRoom || differences != null)
            for (int i = targets.Count - 1; i >= headStart; i--)
                if (markedHeads.Add(targets[i].n)) markerTargets.Add(targets[i]);
#endif
        return arcCount;
    }

    // 先完成各分支箭头，再绘制引导星，避免后画的轨迹遮住正在滑动的星星。
    List<(string Skin, Vector2 Position, float Width, float Angle, float Opacity, Note Note, Slide Slide, int Copies)> guideStars => ui.Stars;
    const string mineTint = "AD92D8";
    Geometry PathFor(Slide s, int branch)
    {
        if (!shapes.TryGetValue((s, branch), out var g))
            shapes[(s, branch)] = g = new(s, branch);
        return g;
    }
    float StarAngle(Note n, double now)
    {
        double rate = n.Flags.Contains("$$") ? -3 : 0;
        if (n.StarPaths.Count > 0)
        {
            double length = 0, duration = 0;
            var groups = Runs(n.StarPaths);
            for (int i = 0; i < n.StarPaths.Count;)
            {
                var path = n.StarPaths[i];
                int copies = groups?.At(i) ?? 1;
                length += PathFor(path, 0).Length * 4.8 * copies;
                duration += path.Duration / 1000 * copies;
                i += copies;
            }
            rate = Math.Min(6, length / (duration * Math.Tau));
        }
        return (float)((now - n.Time) * .18 * rate);
    }
    void Trace(Note n, Slide s, double now, NoteHighlight highlight, AlphaPlayback? alpha, int copies)
    {
        var frame = alpha?.SlideAt(n, s, now, cfg.StarTrail, cfg.StarLinger) ?? new SlideFrame(now - n.Time - s.Delay, s.Duration, cfg.StarTrail, cfg.StarLinger);
        if (frame.Finished)
            return;
        double progress = frame.Progress;
        double lead = alpha == null ? 3926.913 / Speed(n, cfg) : 0;
        float appear = alpha?.SlideFade(n, s, now) ?? (float)Math.Clamp((now - n.Time + lead) / Math.Min(lead, 200), 0, 1);
        if (appear == 0)
            return;
        bool mineArt = s.Mine && alpha == null;
        string variant = s.Mine && alpha != null ? "" : SkinVariant(s.Break, s.Each, mineArt);
        bool fan = s.Parts.Count == 1 && s.Parts[0].Shape == "w";
        int width = fan ? 1 : 0;
        for (int branch = -width; branch <= width; branch++)
        {
            var g = PathFor(s, branch);
            if (cfg.Paths && branch == 0)
            {
                var style = alpha?.Style(n, now, s) ?? AlphaStyle.Normal;
                double cleared = s.Alpha?.isFakeSlide == true && g.TrailLead > 0 ? 0 :
                    cfg.StarTrail <= 0 ? g.ClearedProgress(progress) : progress;
                foreach (var bar in g.Bars)
                {
                    double until = bar.Progress - g.TrailLead;
                    float opacity = cleared == progress ? frame.BarOpacity(until) : cleared < until ? 1 : 0;
                    if (opacity <= 0)
                        continue;
                    var p = OnDisc(bar.Position);
                    bool wifi = bar.Wifi >= 0;
                    var name = wifi ? "wifi" + (mineArt ? "_mine" : variant) + "_" + bar.Wifi : "slide" + variant;
                    int begin = used;
                    var original = Skin(name);
                    var texture = LocalImage(s.Parts[bar.Part].Alpha?.end.skin) ?? original;
                    if (highlight.Edge is { } edge) ChangeEdge(name, p, original.Width * R / 480, bar.Angle, appear * opacity, wifi, edge);
                    var sprite = Draw(texture, p.X, p.Y, original.Width * R / 480, original.Height * R / 480, bright, appear * opacity * highlight.Fill, bar.Angle);
                    if (wifi)
                        sprite.Scale = new(-1, 1);
                    if (alpha != null) StyleSprites(begin, p, style, s.Break && !s.Mine,
                        baseArrow: !wifi && texture == original);
                    if (copies > 1) ((AlphaSprite)sprite).Repeat(copies);
                    if (style.Opacity > 0) targets.Add((p, n));
                }
            }
            if (frame.StarOpacity > 0 && (progress >= 0 || now > n.Time && !n.Flags.Contains('!') || n.Flags.Contains('?')))
            {
                var p = OnDisc(g.Point(progress));
                float growth = progress >= 0 ? 1 : (float)Math.Clamp((now - n.Time) / Math.Max(1, s.Delay), 0, 1);
                if (alpha != null && g.TrailLead > 0 && progress < 0)
                {
                    double start = n.Time + s.Delay, fade = start + alpha.Appearance(n, s) - n.Time;
                    growth = (float)Math.Clamp((now - fade) / Math.Clamp(start - fade, .001, 200), 0, 1);
                }
                var tangent = g.Tangent(progress);
                float angle = Angle(new(tangent.X, tangent.Y)) + g.StarRotationOffset;
                guideStars.Add(("star" + variant, p, R * .2625f * cfg.StarScale * (.5f + growth), angle, appear * growth * frame.StarOpacity, n, s, copies));
            }
        }
    }
}
