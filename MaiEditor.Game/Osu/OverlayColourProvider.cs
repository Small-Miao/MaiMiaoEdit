// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osuTK.Graphics;
using osu.Framework.Extensions.Color4Extensions;
using MaiEditor;

namespace osu.Game.Overlays
{
    public class OverlayColourProvider
    {
        /// <summary>
        /// The hue degree associated with the colour shades provided by this <see cref="OverlayColourProvider"/>.
        /// </summary>
        public int Hue { get; private set; }

        public OverlayColourProvider(OverlayColourScheme colourScheme)
            : this(colourScheme.GetHue())
        {
        }

        public OverlayColourProvider(int hue)
        {
            Hue = hue;
        }

        // Note that the following five colours are also defined in `OsuColour` as `{colourScheme}{0,1,2,3,4}`.
        // The difference as to which should be used where comes down to context.
        // If the colour in question is supposed to always match the view in which it is displayed theme-wise, use `OverlayColourProvider`.
        // If the colour usage is special and in general differs from the surrounding view in choice of hue, use the `OsuColour` constants.
        private bool IsMint => Hue == OverlayColourScheme.Aquamarine.GetHue();
        public Color4 Colour0 => getColour(1, 0.8f);
        private static readonly Color4 mintColour1 = Color4Extensions.FromHex(EditorTheme.Accent);
        public Color4 Colour1 => IsMint ? mintColour1 : getColour(1, 0.7f);
        public Color4 Colour2 => getColour(0.8f, 0.6f);
        public Color4 Colour3 => getColour(0.6f, 0.5f);
        public Color4 Colour4 => getColour(0.4f, 0.3f);

        private static readonly Color4 mintHighlight1 = Color4Extensions.FromHex(EditorTheme.Accent);
        public Color4 Highlight1 => IsMint ? mintHighlight1 : getColour(1, 0.7f);
        private static readonly Color4 mintHighlight2 = Color4Extensions.FromHex(EditorTheme.Hover);
        public Color4 Highlight2 => IsMint ? mintHighlight2 : getColour(0.5f, 0.45f);
        public Color4 Content1 => getColour(0.4f, 1);
        public Color4 Content2 => getColour(0.4f, 0.9f);
        private static readonly Color4 mintLight1 = Color4Extensions.FromHex(EditorTheme.Secondary);
        public Color4 Light1 => IsMint ? mintLight1 : getColour(0.4f, 0.8f);
        public Color4 Light2 => getColour(0.4f, 0.75f);
        public Color4 Light3 => getColour(0.4f, 0.7f);
        public Color4 Light4 => getColour(0.4f, 0.5f);
        public Color4 Dark1 => getColour(0.2f, 0.35f);
        public Color4 Dark2 => getColour(0.2f, 0.3f);
        public Color4 Dark3 => getColour(0.2f, 0.25f);
        public Color4 Dark4 => getColour(0.2f, 0.2f);
        public Color4 Dark5 => getColour(0.2f, 0.15f);
        public Color4 Dark6 => getColour(0.2f, 0.1f);
        private static readonly Color4 mintForeground1 = Color4Extensions.FromHex(EditorTheme.Secondary);
        public Color4 Foreground1 => IsMint ? mintForeground1 : getColour(0.1f, 0.6f);
        private static readonly Color4 mintBackground1 = Color4Extensions.FromHex(EditorTheme.Hover);
        public Color4 Background1 => IsMint ? mintBackground1 : getColour(0.1f, 0.4f);
        private static readonly Color4 mintBackground2 = Color4Extensions.FromHex(EditorTheme.Button);
        public Color4 Background2 => IsMint ? mintBackground2 : getColour(0.1f, 0.3f);
        private static readonly Color4 mintBackground3 = Color4Extensions.FromHex(EditorTheme.Elevated);
        public Color4 Background3 => IsMint ? mintBackground3 : getColour(0.1f, 0.25f);
        private static readonly Color4 mintBackground4 = Color4Extensions.FromHex(EditorTheme.Base);
        public Color4 Background4 => IsMint ? mintBackground4 : getColour(0.1f, 0.2f);
        private static readonly Color4 mintBackground5 = Color4Extensions.FromHex(EditorTheme.Input);
        public Color4 Background5 => IsMint ? mintBackground5 : getColour(0.1f, 0.15f);
        private static readonly Color4 mintBackground6 = Color4Extensions.FromHex(EditorTheme.Canvas);
        public Color4 Background6 => IsMint ? mintBackground6 : getColour(0.1f, 0.1f);

        /// <summary>
        /// Changes the <see cref="Hue"/> to a different degree.
        /// Note that this does not trigger any kind of signal to any drawable that received colours from here, all drawables need to be updated manually.
        /// </summary>
        /// <param name="colourScheme">The proposed colour scheme.</param>
        public void ChangeColourScheme(OverlayColourScheme colourScheme) => ChangeColourScheme(colourScheme.GetHue());

        /// <summary>
        /// Changes the <see cref="Hue"/> to a different degree.
        /// Note that this does not trigger any kind of signal to any drawable that received colours from here, all drawables need to be updated manually.
        /// </summary>
        /// <param name="hue">The proposed hue degree.</param>
        public void ChangeColourScheme(int hue) => Hue = hue;

        private Color4 getColour(float saturation, float lightness) => Framework.Graphics.Colour4.FromHSL(Hue / 360f, saturation, lightness);
    }
}
