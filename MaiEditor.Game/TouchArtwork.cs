namespace MaiEditor;

public partial class Studio
{
    // 圆盘、两个工具栏、八轨时间轴和拖动虚影共用方向与配色。静态图标保留一点间隙，便于辨认中心点。
    readonly record struct TouchPiece(string Name, Vector2 Direction, float Angle);
    const float touchIconWidth = 152, touchIconGap = 32;

    // SkinManager 的扇片、中心点和边框独立选择。所有组合只初始化一次，拖动预览共用同一套切片。
    static readonly TouchPiece[][] touchArtwork = Enumerable.Range(0, 16).Select(flags =>
        BuildTouch((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0)).ToArray();

    static TouchPiece[] BuildTouch(bool hold, bool each, bool isBreak, bool mine)
    {
        string petal = hold
            ? mine ? "touchhold_mine_" : isBreak ? "touchhold_break_" : "touchhold_"
            : "touch" + SkinVariant(isBreak, each, mine);
        string centre = mine ? isBreak && !hold ? "touch_break_point_mine" : "touch_point_mine"
            : isBreak ? "touch_break_point" : each ? "touch_point_each" : "touch_point";
        var pieces = new TouchPiece[5];
        for (int i = 0; i < 4; i++)
        {
            int degrees = i * 90 + (hold ? 45 : 0);
            var offset = Geometry.Polar(degrees * Math.PI / 180);
            pieces[i] = new(hold ? petal + i : petal, new(offset.X, offset.Y), 180 + degrees);
        }
        pieces[4] = new(centre, Vector2.Zero, 0);
        return pieces;
    }

    static TouchPiece[] TouchPieces(bool hold, bool each, bool isBreak = false, bool mine = false) =>
        touchArtwork[(hold ? 1 : 0) | (each ? 2 : 0) | (isBreak ? 4 : 0) | (mine ? 8 : 0)];

    // 左侧工具和 Review 会复用图标。只在切换皮肤时更换贴图，不重建整个面板。
#if !WEB
    sealed partial class NoteSkinSprite : Sprite
    {
        readonly Studio owner;
        readonly string key;
        bool dx;
        public NoteSkinSprite(Studio owner, string key)
        {
            this.owner = owner;
            this.key = key;
            dx = owner.cfg.DxSkin;
            Texture = owner.Skin(key);
        }

        protected override void Update()
        {
            if (dx != owner.cfg.DxSkin)
            {
                dx = owner.cfg.DxSkin;
                Texture = owner.Skin(key);
            }
            base.Update();
        }
    }

    Drawable NoteToolIcon(int index)
    {
        if (index is not (4 or 5))
            return new NoteSkinSprite(this, index switch { 1 => "tap", 2 => "hold", 3 => "star", _ => throw new ArgumentOutOfRangeException(nameof(index)) }) { FillMode = FillMode.Fit };

        var icon = new Container();
        foreach (var piece in TouchPieces(index == 5, false))
        {
            var texture = Skin(piece.Name);
            icon.Add(new NoteSkinSprite(this, piece.Name)
            {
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

#endif
    void DrawTouchIcon(Note n, Vector2 centre, float size, float opacity)
    {
        float unit = size / touchIconWidth;
        foreach (var piece in TouchPieces(n.IsHold, n.Each, n.Flags.Contains('b'), n.Mine))
        {
            var p = centre + piece.Direction * (touchIconGap * unit);
            var texture = Skin(piece.Name);
            Flat(texture, p.X, p.Y, texture.Width * unit, texture.Height * unit, bright, opacity, piece.Angle);
        }
    }
}
