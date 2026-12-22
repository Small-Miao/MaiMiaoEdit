// 共用 osu!lazer 的字体、调色板、音效、输入和圆角控件。控件只在用户操作时写回状态。
using osu.Framework.Bindables;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    static string PaletteHex(Color4 c) => $"{(int)Math.Round(c.R * 255):X2}{(int)Math.Round(c.G * 255):X2}{(int)Math.Round(c.B * 255):X2}";

    static Fill Block(float x, float y, float width, float height, string colour, float alpha = 1) => new()
    {
        Position = new(x, y), Size = new(width, height), Colour = Col(colour), Alpha = alpha
    };

    static OsuSpriteText UiText(string text, float x, float y, float size = 17, string colour = bright,
        bool bold = false, float max = 10000)
    {
        var label = new OsuSpriteText
        {
            Text = text, Position = new(x, y), Origin = Anchor.CentreLeft, Colour = Col(colour),
            Font = OsuFont.GetFont(size: size, weight: bold ? FontWeight.Bold : FontWeight.Medium), MaxWidth = max
        };
        ((SpriteText)label).Truncate = true;
        return label;
    }

    static SpriteIcon Glyph(IconUsage icon, float x, float y, float size, string colour = bright) => new()
    {
        Icon = icon, Origin = Anchor.Centre, Position = new(x, y), Size = new(size), Colour = Col(colour)
    };

    // 图标按钮与列表项用明暗变化反馈焦点，刻意将大面积主色留给页面的主要操作。
    sealed partial class QuietAction : OsuClickableContainer
    {
        readonly Fill highlight;
        public readonly SpriteIcon? Symbol;
        public readonly OsuSpriteText Title;
        Fill? surface;
        EditorTheme.Tone tone;
        bool active;
        public bool Active
        {
            get => active;
            set
            {
                if (active == value) return;
                active = value;
                Emphasise(IsHovered);
            }
        }

        public QuietAction(string title, float x, float y, float w, float h, Action action,
            IconUsage? icon = null, string colour = bright, float size = 16, bool centred = false)
        {
            Position = new(x, y);
            Size = new(w, h);
            Action = action;
            Masking = true;
            CornerRadius = 6;
            Add(highlight = new Fill { RelativeSizeAxes = Axes.Both, Alpha = 0, Colour = Col(colour) });
            if (icon != null)
                Add(Symbol = Glyph(icon.Value, title == "" ? w / 2 : 21, h / 2, Math.Min(h * .47f, 19), colour));
            float offset = icon == null ? 11 : 42;
            Add(Title = UiText(title, centred ? w / 2 : offset, h / 2, size, colour, true, centred ? w - 8 : Math.Max(1, w - offset - 6)));
            if (centred) Title.Origin = Anchor.Centre;
        }

        public QuietAction Framed(EditorTheme.Tone style)
        {
            tone = style;
            BorderThickness = 1;
            BorderColour = Col(style.Edge);
            if (surface == null)
                Add(surface = new Fill { Depth = 1, RelativeSizeAxes = Axes.Both });
            Emphasise(IsHovered);
            return this;
        }

        // 滚动列表复用同一行。内容改变无需重新播放鼠标移入和激活动画。
        public void SetRow(string label, string colour, bool selected, Action action)
        {
            Action = action;
            Title.Text = label;
            Title.Colour = highlight.Colour = Col(colour);
            active = selected;
            highlight.ClearTransforms();
            highlight.Alpha = Emphasis(IsHovered);
        }

        float Emphasis(bool over) => active ? over ? .21f : .14f : over ? .1f : 0;
        void Emphasise(bool over)
        {
            if (surface == null)
            {
                highlight.FadeTo(Emphasis(over), over ? 70 : 240, Easing.OutQuint);
                return;
            }
            highlight.ClearTransforms();
            highlight.Alpha = 0;
            surface.Colour = Col(over ? tone.Hover : tone.Fill);
            Title.Colour = Col(over ? tone.OverText : tone.Text);
        }
        protected override bool OnHover(HoverEvent e) { Emphasise(true); return base.OnHover(e); }
        protected override void OnHoverLost(HoverLostEvent e) { Emphasise(false); base.OnHoverLost(e); }
    }

    sealed partial class SettingSwitch : OsuCheckbox
    {
        public Func<bool>? Read;
        public Action<bool>? Write;

        public SettingSwitch(float nubWidth = Nub.DEFAULT_EXPANDED_SIZE) : base(true, nubWidth) { }
        public void Set(string label, bool value, float x, float y, float w, float h, Action<bool> write, bool enabled = true)
        {
            Position = new(x, y);
            Size = new(w, h);
            LabelText = label;
            LabelTextFlowContainer.Font = OsuFont.GetFont(size: w < 160 ? 15 : 17);
            Write = write;
            Sync(value, enabled);
        }

        public void Sync(bool value, bool enabled = true)
        {
            if (Current.Value != value)
            {
                Current.Disabled = false;
                Current.Value = value;
            }
            Current.Disabled = !enabled;
        }

        protected override void OnUserChange(bool value)
        {
            base.OnUserChange(value);
            Write?.Invoke(value);
        }

        protected override void Update()
        {
            if (Read != null) Sync(Read(), !Current.Disabled);
            base.Update();
        }
    }

    sealed partial class SettingBar : RoundedSliderBar<float>
    {
        public Action<float> Write;
        public Func<float>? Read;
        bool external;
        public SettingBar(float min, float max, float step, float value, float initial, Action<float> write)
        {
            Write = write;
            KeyboardStep = step;
            float Clamp(float n) => Math.Clamp(float.IsFinite(n) ? n : initial, min, max);
            var number = new BindableFloat(Clamp(initial)) { MinValue = min, MaxValue = max, Precision = step, Value = Clamp(value) };
            Current = number;
            Current.ValueChanged += change =>
            {
                if (!external && !Current.Disabled) Write(change.NewValue);
            };
        }
        public void Sync(float value)
        {
            if (!float.IsFinite(value) || IsDragged || Current.Disabled || Math.Abs(Current.Value - value) < .00001f) return;
            external = true;
            try { Current.Value = value; }
            finally { external = false; }
        }
        protected override void Update()
        {
            if (Read != null) Sync(Read());
            base.Update();
        }
    }

    readonly List<SettingSwitch> panelSwitches = [];
    readonly Dictionary<string, SettingBar> panelSliders = [];
    int switchIndex;
    void CheckSetting(string label, float x, float y, float w, Action change, bool value, float h = 34)
    {
        if (switchIndex == panelSwitches.Count)
        {
            var control = new SettingSwitch(w < 160 ? 36 : 50);
            native.Add(control);
            panelSwitches.Add(control);
        }
        var item = panelSwitches[switchIndex++];
        item.Set(label, value, x + shiftX, y + shiftY, w, h, _ =>
        {
            if (modal) return;
            Safe(change);
            saveAt = Clock.CurrentTime + 500;
        });
        item.Alpha = 1;
    }

    void Slider(string label, float y, float width, float value, float min, float max, float step,
        Action<float> apply, float initial, string suffix = "", float start = 20)
    {
        if (!panelSliders.TryGetValue(label, out var slider))
        {
            slider = new SettingBar(min, max, step, value, initial, apply);
            panelSliders[label] = slider;
            native.Add(slider);
        }
        float number = Math.Max(62, width * .17f);
        Label(label, start, y - 10, 15, bright, false, false, width - number - 12);
        slider.Position = new(shiftX + start, shiftY + y + 6);
        slider.Width = width - number - 13;
        slider.Alpha = 1;
        slider.Write = n =>
        {
            if (modal) return;
            apply(n);
            saveAt = Clock.CurrentTime + 500;
        };
        slider.Sync(value);
        Btn(Number(Math.Round(value, 2)) + suffix, start + width - number, y - 13, number, () => NumberDialog(label, value, v =>
        {
            apply(Math.Clamp((float)v, min, max));
            Store();
        }), false, 29, cyan, 13);
    }
}
