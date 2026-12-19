namespace MaiEditor;

public partial class Studio
{
    // 圆盘、两个工具栏、八轨时间轴和拖动虚影共用方向与配色。静态图标保留一点间隙，便于辨认中心点。
    readonly record struct TouchPiece(string Name, Vector2 Direction, float Angle);
    static readonly TouchPiece[] normalTouch = BuildTouch(false, false);
    static readonly TouchPiece[] eachTouch = BuildTouch(false, true);
    static readonly TouchPiece[] holdTouch = BuildTouch(true, false);
    const float touchIconWidth = 152, touchIconGap = 32;

    static TouchPiece[] BuildTouch(bool hold, bool each)
    {
        var pieces = new TouchPiece[5];
        for (int i = 0; i < 4; i++)
        {
            int degrees = i * 90 + (hold ? 45 : 0);
            var offset = Geometry.Polar(degrees * Math.PI / 180);
            string sprite = hold ? "touchhold_" + i : each ? "touch_each" : "touch";
            pieces[i] = new(sprite, new(offset.X, offset.Y), 180 + degrees);
        }
        pieces[4] = new(each ? "touch_point_each" : "touch_point", Vector2.Zero, 0);
        return pieces;
    }

    static TouchPiece[] TouchPieces(bool hold, bool each) => hold ? holdTouch : each ? eachTouch : normalTouch;

    Drawable NoteToolIcon(int index)
    {
        if (index is not (4 or 5))
            return new Sprite
            {
                Texture = Skin(index switch { 1 => "tap", 2 => "hold", 3 => "star", _ => throw new ArgumentOutOfRangeException(nameof(index)) }),
                FillMode = FillMode.Fit
            };

        var icon = new Container();
        foreach (var piece in TouchPieces(index == 5, false))
        {
            var texture = Skin(piece.Name);
            icon.Add(new Sprite
            {
                Texture = texture,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativePositionAxes = Axes.Both,
                RelativeSizeAxes = Axes.Both,
                Position = piece.Direction * (touchIconGap / touchIconWidth),
                Size = new Vector2(texture.Width, texture.Height) / touchIconWidth,
                Rotation = piece.Angle
            });
        }
        return icon;
    }

    void DrawTouchIcon(Note n, Vector2 centre, float size, float opacity)
    {
        float unit = size / touchIconWidth;
        foreach (var piece in TouchPieces(n.IsHold, n.Each))
        {
            var p = centre + piece.Direction * (touchIconGap * unit);
            var texture = Skin(piece.Name);
            Draw(texture, p.X, p.Y, texture.Width * unit, texture.Height * unit, bright, opacity, piece.Angle);
        }
    }
}
