// 从 osu.Game 的调色板提取编辑器控件依赖的颜色。
// Copyright (c) ppy Pty Ltd. MIT 许可见 OSU-LICENCE.txt。
using osu.Framework.Extensions.Color4Extensions;
namespace osu.Game.Graphics
{
    public class OsuColour
    {
        public readonly Color4 PinkLighter = Color4Extensions.FromHex("FFDDEE");
        public readonly Color4 Pink = Color4Extensions.FromHex("FF66AA");
        public readonly Color4 PinkDarker = Color4Extensions.FromHex("BB1177");
        public readonly Color4 Red=Color4Extensions.FromHex("FF4444");
        public readonly Color4 Orange0=Color4Extensions.FromHex("ffe699");
        public readonly Color4 Orange1=Color4Extensions.FromHex("ffd966");
        public readonly Color4 BlueDark=Color4Extensions.FromHex("44aadd");
        public readonly Color4 Blue3=Color4Extensions.FromHex("3399cc");
        public readonly Color4 Blue=Color4Extensions.FromHex("66ccff");
        public static Color4 Gray(float v)=>new(v,v,v,1f);
        public readonly Color4 Yellow=Color4Extensions.FromHex("ffcc22");
        public readonly Color4 Gray6 = Color4Extensions.FromHex("666");
        public readonly Color4 BlueLighter = Color4Extensions.FromHex("ddffff");
        public readonly Color4 Gray8=Color4Extensions.FromHex("888");
        public readonly Color4 GrayF=Color4.White;
        public readonly Color4 Green=Color4Extensions.FromHex("88b300");
        public readonly Color4 Gray9=Color4Extensions.FromHex("999");
    }
}
namespace osu.Game.Screens.Edit
{
    public enum EditorScreenMode
    {
        Setup, Compose, Design, Timing, Verify,
#if !ANDROID
        Review
#endif
    }
}
