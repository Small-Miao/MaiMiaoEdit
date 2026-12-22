// 在独立进程中为原版编辑器控件注册依赖与资源。
using osu.Framework.Allocation;
using osu.Framework.IO.Stores;
using osu.Game.Resources;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;
using osu.Game.Screens.Edit.Components.Menus;
namespace MaiEditor;

public partial class Studio
{
    internal static double CaretBeat = 500;
    readonly OsuMenuSamples menuSamples = new();
    internal void BindPlayback(osu.Framework.Bindables.BindableNumber<double> tempo, osu.Framework.Bindables.Bindable<EditorScreenMode> mode)
    {
        tempo.BindTo(rate);
        mode.BindTo(tabs.Current);
    }
    readonly OverlayColourProvider palette = new(OverlayColourScheme.Aquamarine);
    readonly Container panels = new() { RelativeSizeAxes = Axes.Both };
    readonly Container native = new() { RelativeSizeAxes = Axes.Both };
    readonly List<OsuSpriteText> labels = [];
    readonly List<StudioButton> buttons = [];
    readonly List<Container> sidebars = [];
    readonly List<EditorToolButton> toolsUI = [];
    readonly EditorScreenSwitcherControl tabs = new();
    int labelCount, buttonCount, panelCount;

    protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
    {
        var deps = new DependencyContainer(base.CreateChildDependencies(parent));
        deps.Cache(new OsuColour());
        deps.Cache(palette);
        deps.Cache(this);
        deps.Cache(menuSamples);
        return deps;
    }
    [BackgroundDependencyLoader]
    private void LoadSkin()
    {
        Resources.AddStore(new DllResourceStore(OsuResources.ResourceAssembly));
        Resources.AddStore(new DllResourceStore(typeof(Studio).Assembly));
        foreach (string family in new[] { "Torus", "Torus-Alternate", "Inter" })
            foreach (string weight in new[] { "Regular", "Light", "SemiBold", "Bold" })
                AddFont(Resources, $"Fonts/{family}/{family}-{weight}");
        foreach (string name in new[] { "Basic", "Bopomofo", "CJK-Basic", "CJK-Compatibility", "Hangul", "Thai" })
            AddFont(Resources, "Fonts/Noto/Noto-" + name);
        foreach (string name in new[] { "Light", "Bold", "Black" })
            AddFont(Resources, "Fonts/Venera/Venera-" + name);
        Fonts.AddStore(new OsuIcon.OsuIconStore(Textures));
    }
    void PrepareControls()
    {
        Shell();
        native.Add(metronome);
        native.Add(comparison);
        native.Add(tapButton);
        tapButton.ApplyBpm = v => Safe(() => SetTempo(v, 0));
        tabs.Current.Value = EditorScreenMode.Compose;
        tabs.Current.BindValueChanged(e =>
        {
#if !ANDROID
            if (e.NewValue == EditorScreenMode.Review)
            {
                if (!Reviewing) EnterReview();
                return;
            }
#endif
            page = Array.IndexOf(pages, e.NewValue.ToString());
            pending.Clear();
            ResetDrawing();
            timingIndex = -1;
        });
        for (int i = 0; i < 6; i++)
        {
            int k = i;
            var b = new EditorToolButton("", () => k == 0 ? new SpriteIcon { Icon = FontAwesome.Solid.MousePointer } : NoteToolIcon(k), () => null)
            {
                RelativeSizeAxes = Axes.None,
                Size = new(208, 42),
                Position = new(16, 263 + 48 * k),
                Action = () => { if (!modal) { tool = k; selected.Clear(); pending.Clear(); ResetDrawing(); } }
            };
            toolsUI.Add(b);
            native.Add(b);
        }
    }
    sealed partial class StudioButton : RoundedButton
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (Triangles != null)
                Triangles.Alpha = .14f;
        }
        public void Set(string text, int size, float width, bool active)
        {
            Text = text;
            SpriteText.Font = OsuFont.GetFont(size: Math.Min(size + 2, (width - 8) / Math.Max(1, text.Sum(c => c > 127 ? 1f : .55f))), weight: FontWeight.Bold);
            SpriteText.Colour = active ? Col(ink) : Color4.White;
            SpriteText.Shadow = !active;
        }
    }
    void Btn(string text, float x, float y, float w, Action action, bool active = false, float h = 34, string accent = pink, int size = 15)
    {
        if (buttonCount == buttons.Count)
        {
            var item = new StudioButton();
            buttons.Add(item);
            native.Add(item);
        }
        var b = buttons[buttonCount++];
        b.Position = new(x + shiftX, y + shiftY);
        b.Size = new(w, h);
        var bg = active ? Col(accent) : Col("394942");
        if (b.BackgroundColour != bg)
            b.BackgroundColour = bg;
        b.Set(text, size, w, active);
        b.Action = () => { if (!modal) Safe(action); };
        b.Alpha = 1;
    }
    void Label(string s, float x, float y, int size = 16, string colour = bright, bool bold = false, bool center = false, float max = 9999)
    {
        if (string.IsNullOrEmpty(s))
            return;
        if (labelCount == labels.Count)
        {
            var t = new OsuSpriteText();
            labels.Add(t);
            native.Add(t);
        }
        var label = labels[labelCount++];
        if (s.Length > 160)
            s = s[..159] + "…";
        label.Text = s;
        label.Font = OsuFont.GetFont(size: size + 2, weight: bold ? FontWeight.Bold : FontWeight.Medium);
        label.Colour = Col(colour);
        label.Origin = center ? Anchor.Centre : Anchor.CentreLeft;
        label.Position = new(x + shiftX, y + shiftY);
        label.Alpha = 1;
        label.Scale = new Vector2(Math.Min(1, max / Math.Max(1, label.Width)), 1);
    }
    // 这里的原生侧栏只绘制底色和标题。列表与按钮在上层，空的内部滚动区不能吃掉滚轮。
    sealed partial class PanelBackdrop : EditorSidebar
    {
        public override bool PropagatePositionalInputSubTree => false;
    }

    void Panel(float x, float w, string heading)
    {
        if (panelCount == sidebars.Count)
        {
            var p = new Container();
            sidebars.Add(p);
            panels.Add(p);
        }
        shiftX = x;
        shiftY = extraY / 2;
        var host = sidebars[panelCount++];
        host.Alpha = 1;
        host.Position = new(x, NoteTracks.Bottom);
        host.Size = new(w, workHeight);
        if (host.Name == heading)
        {
            host[0].Width = w;
            return;
        }
        host.Name = heading;
        host.Clear();
        host.Add(new PanelBackdrop { Width = w, Child = new EditorSidebarSection(heading) });
    }
    void BeginControls()
    {
        labelCount = buttonCount = panelCount = switchIndex = 0;
        foreach (var bar in panelSliders.Values) bar.Alpha = 0;
        CaretBeat = Math.Max(300, chart.At(Time).Beat);
        tabs.Alpha = full || page == simaiPage ? 0 : 1;
#if !ANDROID
        if (Reviewing) tabs.Current.Value = EditorScreenMode.Review;
        else
#endif
        if (page >= 0 && page < pages.Length)
            tabs.Current.Value = Enum.Parse<EditorScreenMode>(pages[page]);
        for (int i = 0; i < toolsUI.Count; i++)
        {
            toolsUI[i].Y = 263 + i * 48 + extraY / 2;
            toolsUI[i].Alpha = page == 1 && session == null && alphaDesk == null && extensionShelf == null && !compact && !full ? 1 : 0;
        }
    }
    void EndControls()
    {
        for (int i = switchIndex; i < panelSwitches.Count; i++)
            panelSwitches[i].Alpha = 0;
        for (int i = labelCount; i < labels.Count; i++)
            labels[i].Alpha = 0;
        for (int i = buttonCount; i < buttons.Count; i++)
            buttons[i].Alpha = 0;
        for (int i = panelCount; i < sidebars.Count; i++)
            sidebars[i].Alpha = 0;
    }
}
