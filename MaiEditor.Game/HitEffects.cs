// SPDX-License-Identifier: GPL-3.0-only
// 参考 re-poem/MajdataViewX 9c7100c 和 minepig 等上游开发者的工作。烟花来自青山散人。
// 贴图、预制体和时序来源见 THIRD-PARTY-NOTICES.txt。
namespace MaiEditor;

public partial class Studio
{
    // 与 ViewX 的层次一致，烟花在物件下方，命中特效和判定文字依次位于上方。
    void DrawFirework(double now)
    {
        var hits = previewStats.Recent(now, HitAnimation.FireworkLifetime);
        for (int i = hits.Length - 1; i >= 0; i--)
        {
            var hit = hits[i];
            if (hit.Branch != null || !hit.Note.Flags.Contains('f')) continue;
            var n = hit.Note;
            var p = AlphaPoint(n, PlaybackFor(chart)?.Position(n, hit.Time).Judge ?? (n.Touch ? 0 : 4.8f));
            if (!InPreview(p)) return;
            var f = HitAnimation.Firework(now - hit.Time);
            if (f.Scale > 0 && f.Alpha > 0)
            {
                var fire = Skin("Firework");
                float size = f.Scale * R * fire.Width / 480;
                var sprite = (AlphaSprite)Draw(fire, p.X, p.Y, size, size, angle: f.Angle);
                sprite.Firework(f.Alpha, now);
            }
            if (f.GlowAlpha > 0)
            {
                HitSprite("ColorBall", p, f.Glow, f.GlowAlpha);
                pool[used - 1].Colour = new Color4(1f, f.GlowTint, f.GlowTint, 1f);
            }
            if (f.BallAlpha > 0) HitSprite("ColorBall", p, f.Ball, f.BallAlpha);
            return; // 上游只有一个烟花播放器，新触发替换上一次。
        }
    }

    bool InPreview(Vector2 p) => float.IsFinite(p.X + p.Y) && (p - centre).LengthSquared <= R * R * 64;

    void HitSprite(string texture, Vector2 p, float scale, float opacity, float angle = 0, string tint = bright)
    {
        var t = Skin(texture);
        float ratio = scale * R / 480;
        Flat(t, p.X, p.Y, t.Width * ratio, t.Height * ratio, tint, opacity, angle,
            ui.Batch && ringGuides.Contains(t));
    }

    // 引导贴图以圆心为轴，只在 Design 和 F5 出现，独立于编辑器的节拍线与同押线。
    void DrawNoteGuides(double now)
    {
        var alpha = PlaybackFor(chart);
        var notes = VisibleNotes(EditMap, now);
        ui.Batch = notes.Length > 64;
        for (int i = notes.Length - 1; i >= 0; i--)
        {
            var n = notes[i];
            if (n.Carrier && alpha != null)
            {
                if (n.Alpha!.trajectoryCarrierType is MajdataEdit.SimaiNoteType.Touch or MajdataEdit.SimaiNoteType.TouchHold)
                    continue;
                foreach (var slide in n.Slides)
                {
                    if (alpha.CarrierAt(n, slide, now) is not { } frame) continue;
                    var point = PathFor(slide, 0).Point(frame.Progress);
                    if (point.LengthSquared() < .000001f) continue;
                    string guide = n.Mine ? "Guide_Mine" : n.Alpha.isBreak ? "Guide_Break" : n.StreamEach ? "Guide_Each" :
                        n.Alpha.isForceStar ? "Guide_Slide" : "Guide_Normal";
                    HitSprite(guide, centre, point.Length(), alpha.LineOpacity(n, now), Angle(new(point.X, point.Y)) + 90);
                }
                continue;
            }
            if (n.Hidden || n.Touch || n.Noise || n.Time + n.Hold <= now) continue;
            float scale, radius, opacity = 1;
            if (alpha != null)
            {
                var position = alpha.Position(n, now);
                if (!position.Visible) continue;
                scale = position.Scale;
                radius = position.Radius;
                opacity = alpha.LineOpacity(n, now);
            }
            else
            {
                if (n.Time - now > Lead(n, cfg)) continue;
                float distance = 4.8f + (float)((now - n.Time) * Speed(n, cfg) / 1000);
                scale = distance * .4f + .51f;
                radius = Math.Clamp(distance, 1.225f, 4.8f);
            }
            if (scale <= .3f || opacity <= 0 || Math.Abs(radius) is < .001f or > 38.4f) continue;
            string texture = n.Mine ? "Guide_Mine" : n.Flags.Contains('b') ? "Guide_Break" : n.Each ? "Guide_Each" :
                n.Star ? "Guide_Slide" : "Guide_Normal";
            float angle = (n.Lane - (n.DKey ? 1 : .5f)) * 45 + (radius < 0 ? 180 : 0);
            HitSprite(texture, centre, Math.Abs(radius) / 4.8f, opacity, angle);
        }
        ui.Batch = false;
    }

    void DrawHoldLight(Vector2 p, double elapsed)
    {
        for (int i = 2; i >= 0; i--)
        {
            var (diameter, alpha) = HitAnimation.Hold(elapsed, i);
            Pic("Circle", p.X, p.Y, diameter * R / 4.8f, opacity: alpha, tint: "FFED9C");
        }
    }

    void DrawTouchHit(Vector2 p, double elapsed)
    {
        var (circle, alpha, inner, outer) = HitAnimation.Touch(elapsed);
        if (inner == 0) return;
        HitSprite("TouchEffectCircle", p, circle, alpha, tint: "FFFE77");
        const string yellow = "FFE677";
        float unit = R / 4.8f;
        for (int i = 0; i < 4; i++)
        {
            Vector2 axis = i switch { 0 => Vector2.UnitX, 1 => Vector2.UnitY, 2 => -Vector2.UnitX, _ => -Vector2.UnitY };
            Vector2 diagonal = new(i < 2 ? .254f : -.254f, i % 2 == 0 ? .256f : -.256f);
            HitSprite("TouchEffectStar_2", p + axis * (.246f * inner * unit), .1725238f * inner, 1, tint: yellow);
            HitSprite("TouchEffectStar_2", p + diagonal * (outer * unit), .3146144f * outer, 1, 45, yellow);
            HitSprite("TouchEffectStar_1", p + axis * (.359f * unit), .3146144f, 1, tint: yellow);
        }
    }

    void DrawTapHit(Vector2 p, double elapsed, float rotation, bool isBreak)
    {
        var burst = HitAnimation.Tap(elapsed, isBreak);
        if (burst.Alpha <= 0 || burst.Scale <= 0) return;
        string texture = isBreak ? "Star_Perfect" : "Hex_Perfect";
        float angle = rotation - 90;
        HitSprite(texture, p, burst.Scale, burst.Alpha, angle);
        for (int i = 0; i < 4; i++)
        {
            var (offset, scale) = burst.Petal(i, angle);
            var pos = p + new Vector2(offset.X, offset.Y) * (R / 4.8f);
            HitSprite(texture, pos, scale, burst.Alpha, angle);
        }
    }

    void DrawJudgements(double now)
    {
        bool showText = display.JudgeText > .001f;
        if (!cfg.Markers && !showText) return;
        var hits = previewStats.Recent(now, cfg.Markers ? HitAnimation.Lifetime : Judgement.SlideLifetime);
        if (hits.IsEmpty) return;
        var alpha = PlaybackFor(chart);
        // 每个外键、扩展 D 键和触摸区均只保留最后一次命中。分支的末端各自结算。
        ulong slots = 0;
        if (cfg.Markers)
        {
            for (int i = hits.Length - 1; i >= 0; i--)
            {
                var hit = hits[i];
                var n = hit.Note;
                if (hit.Branch != null || !TakeSlot(n, ref slots)) continue;
                float radius = alpha?.Position(n, hit.Time).Judge ?? (n.Touch ? 0 : 4.8f);
                var p = AlphaPoint(n, radius);
                if (!InPreview(p)) continue;
                if (n.Touch) DrawTouchHit(p, now - hit.Time);
                else DrawTapHit(p, now - hit.Time, Judgement.Head(n, radius).Angle, hit.Break);
            }
        }
        if (!showText) return;
        slots = 0;
        for (int i = hits.Length - 1; i >= 0; i--)
        {
            var hit = hits[i];
            bool slide = hit.Branch != null;
            // 判定表按分支稳定排序，完整的一组具有同一结束时刻。
            int copies = hit.Branch == null ? 1 : Runs(hit.Note.Slides)?.EndingAt(hit.Branch) ?? 1;
            i -= copies - 1;
            double elapsed = now - hit.Time;
            var (scale, opacity) = Judgement.Animate(elapsed, slide);
            if (opacity <= 0) continue;
            Judgement pose;
            if (hit.Branch is { } branch)
                pose = Judgement.Tail(branch, PathFor(branch, 0));
            else
            {
                var n = hit.Note;
                if (!TakeSlot(n, ref slots)) continue;
                pose = Judgement.Head(n, alpha?.Position(n, hit.Time).Judge ?? (n.Touch ? 0 : 4.8f));
            }

            var p = OnDisc(pose.Position);
            if (!InPreview(p)) continue;
            float width = R * pose.Width * scale;
            float a = opacity * display.JudgeText;
            bool flash = hit.Break && Judgement.Flash(elapsed, slide);
            if (!slide || !flash)
                Pic(pose.Texture, p.X, p.Y, width, pose.Angle, a);
            if (flash)
                Pic(pose.Texture + "_break", p.X, p.Y, width, pose.Angle, a);
            if (copies > 1) ((AlphaSprite)pool[used - 1]).Repeat(copies);
        }
    }

    static bool TakeSlot(Note note, ref ulong usedSlots)
    {
        ulong bit = 1UL << Judgement.Slot(note);
        if ((usedSlots & bit) != 0) return false;
        usedSlots |= bit;
        return true;
    }
}
