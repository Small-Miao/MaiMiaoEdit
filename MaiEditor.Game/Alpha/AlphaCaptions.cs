using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;

namespace MaiEditor;

public partial class Studio
{
    readonly List<(OsuSpriteText Text, Sprite Image)> captionText = [];

    void DrawCaptions(AlphaScreen screen)
    {
        activeCaptions.Clear();
        int count = 0;
        captionHits.Clear();
        movePivot = null;
        bool editing = page == 3 && !full;
        // 字号和阴影偏移按输出像素指定，位置按可见区域归一化。
        float pixel = 1 / Math.Max(.01f, stage.Scale.X);
        var contents = screen.Text;
        if (editing && !Playing && captionClips.FirstOrDefault(p => designSelection.Contains(p.Value.Token) || designDrag?.Current == p.Value.Token).Key is { } selected)
        {
            // 停在渐入首帧，也能抓住尚未显形的字幕。实际播放仍遵守淡入和打字机进度。
            contents = [.. contents.Where(c => c.Caption.index != selected.index), new(selected, selected.text, 1)];
        }
        foreach (var line in contents)
        {
            var e = line.Caption;
            float size = e.size > 0 ? Math.Clamp(MathF.Round(e.size), 1, 320) : 32;
            bool center = string.Equals(e.origin, "Center", StringComparison.OrdinalIgnoreCase);
            var origin = new Vector2(e.x, e.y) + (center ? new Vector2(.5f) : Vector2.Zero);
            if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y) || Math.Abs(origin.X) > 20 || Math.Abs(origin.Y) > 20) continue;
            var pos = origin * captionLayer.Size;
            var color = AlphaStyle.ParseColor(e.color);
            string[] lines = line.Text.Replace("\r", "").Split('\n');
            if (center) pos.Y -= (lines.Length - 1) * size * .55f * pixel;
            Vector2 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (var text in lines)
            {
                if (text.Length != 0)
                {
                    var stamp = CaptionImage(e.font, text, size);
                    for (int pass = 0; pass < 2; pass++)
                    {
                        if (count == captionText.Count)
                        {
                            var label = new OsuSpriteText();
                            var image = new Sprite();
                            captionLayer.Add(label);
                            captionLayer.Add(image);
                            captionText.Add((label, image));
                        }
                        var slot = captionText[count++];
                        Drawable t;
                        if (stamp != null)
                        {
                            slot.Text.Alpha = 0;
                            slot.Image.Texture = stamp;
                            slot.Image.Size = new(stamp.Width, stamp.Height);
                            t = slot.Image;
                        }
                        else
                        {
                            slot.Image.Alpha = 0;
                            slot.Text.Text = text;
                            slot.Text.Font = OsuFont.GetFont(size: size, weight: FontWeight.Bold);
                            t = slot.Text;
                        }
                        t.Origin = center ? Anchor.Centre : Anchor.TopLeft;
                        t.Scale = new(pixel);
                        t.Position = pass == 0 ? pos + new Vector2(2 * pixel) : pos;
                        t.Colour = pass == 0 ? Color4.Black : new Color4(color.X, color.Y, color.Z, 1);
                        t.Alpha = (pass == 0 ? .85f : color.W) * line.Opacity;
                        if (pass == 1 && editing)
                        {
                            var extent = t.DrawSize * pixel;
                            Vector2 a = captionLayer.Position + pos - (center ? extent / 2 : Vector2.Zero);
                            min = Vector2.ComponentMin(min, a);
                            max = Vector2.ComponentMax(max, a + extent);
                        }
                    }
                }
                pos.Y += size * 1.1f * pixel;
            }
            if (editing && max.X > min.X && captionClips.TryGetValue(e, out var clip))
                CaptionBounds(clip, min, max);
        }
        if (editing) DrawMoveHandle();
        for (int i = count; i < captionText.Count; i++) captionText[i].Text.Alpha = captionText[i].Image.Alpha = 0;
    }
}
