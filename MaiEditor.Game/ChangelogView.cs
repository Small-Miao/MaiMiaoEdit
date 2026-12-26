using osu.Framework.Allocation;
using osu.Game.Graphics.Containers;
using osu.Game.Resources;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    Texture? changelogBanner;
    void ShowChangelog()
    {
        if (modal || welcome == null)
            return;
        var builds = ReleaseNotes.All.Value;
        if (builds.Count == 0)
        {
            Msg(Ui.Tr("暂无更新记录"));
            return;
        }
        if (changelogBanner == null)
        {
            using var image = OsuResources.ResourceAssembly.GetManifestResourceStream("osu.Game.Resources.Textures.Headers.changelog.jpg");
            if (image != null)
                changelogBanner = Load(image);
        }
        var popup = Popup(null, 1152, 824);
        var view = new ChangelogView(popup, builds, changelogBanner);
        popup.Card.Add(view);
        popup.Back = view.Back;
        popup.Shortcut = e => view.Navigate(e.Key);
    }

    // 与 osu! ChangelogOverlay 一样，列表和单版本详情共用页头与分级返回。
    sealed partial class ChangelogView : Container
    {
        static readonly OverlayColourProvider theme = new(OverlayColourScheme.Aquamarine);
        readonly EditorDialog popup;
        readonly IReadOnlyList<ReleaseNotes> builds;
        readonly Container navigation = new() { Y = 104, Size = new(1152, 62) };
        readonly Container details = new() { Y = 166, Size = new(1152, 658) };
        public readonly OsuScrollContainer Listing = Scroll();
        public int Index { get; private set; } = -1;
        OsuScrollContainer? detail;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            dependencies.Cache(theme);
            return dependencies;
        }

        public ChangelogView(EditorDialog popup, IReadOnlyList<ReleaseNotes> builds, Texture? banner)
        {
            this.popup = popup;
            this.builds = builds;
            RelativeSizeAxes = Axes.Both;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = theme.Background4 });
            var header = new Container { Size = new(1152, 104), Masking = true };
            Add(header);
            header.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = theme.Colour4 });
            if (banner != null)
                header.Add(new Sprite
                {
                    Texture = banner,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(banner.Width, banner.Height) * Math.Max(1152f / banner.Width, 104f / banner.Height)
                });
            header.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = theme.Dark6, Alpha = .25f });
            header.Add(Icon(OsuIcon.ChangelogB, 68, 52, 44, Color4.White));
            header.Add(Text(Ui.Tr("更新日志"), 109, 51, 34, Color4.White, true));
            header.Add(Text("MaiEditor", 238, 55, 22, theme.Content2));
            var close = Button(1059, 27, 52, 50, popup.Close);
            close.Add(Icon(FontAwesome.Solid.Times, 26, 25, 23, Color4.White));
            header.Add(close);
            Add(navigation);
            Listing.Y = 166;
            Add(Listing);
            Add(details);
            var contents = Flow(0);
            Listing.Add(contents);
            DateOnly? last = null;
            for (int i = 0; i < builds.Count; i++)
            {
                var release = builds[i];
                if (last != release.Date)
                {
                    var date = new Container { Size = new(1140, 71) };
                    date.Add(Text(release.Date.ToString(Ui.Tr("yyyy 年 M 月 d 日")), 575, 37, 24, theme.Content1, false, true));
                    contents.Add(date);
                    last = release.Date;
                }
                contents.Add(Build(i, false));
            }
            RefreshHeader();
        }
        static OsuScrollContainer Scroll() => new() { Size = new(1152, 658), ScrollbarOverlapsContent = true };
        static FillFlowContainer Flow(float gap) => new()
        {
            Direction = FillDirection.Vertical,
            AutoSizeAxes = Axes.Y,
            RelativeSizeAxes = Axes.X,
            Spacing = new(0, gap)
        };
        static SpriteIcon Icon(IconUsage icon, float x, float y, float width, Color4 colour)
            => new()
            {
                Icon = icon,
                Size = new(width),
                Origin = Anchor.Centre,
                Position = new(x, y),
                Colour = colour
            };
        static OsuSpriteText Text(string label, float x, float y, float size, Color4 colour, bool bold = false, bool centre = false)
            => new()
            {
                Text = label,
                Position = new(x, y),
                Origin = centre ? Anchor.Centre : Anchor.CentreLeft,
                Font = OsuFont.GetFont(size: size, weight: bold ? FontWeight.Bold : FontWeight.Medium),
                Shadow = false,
                Colour = colour
            };
        sealed partial class Link : ClickableContainer
        {
            readonly Fill background = new() { RelativeSizeAxes = Axes.Both, Colour = theme.Colour2, Alpha = 0 };
            public Link()
            {
                Masking = true;
                CornerRadius = 8;
                Add(background);
            }
            protected override bool OnHover(HoverEvent e)
            {
                background.FadeTo(.28f, 100, Easing.OutQuint);
                return true;
            }
            protected override void OnHoverLost(HoverLostEvent e) => background.FadeOut(150);
        }
        Link Button(float x, float y, float width, float height, Action action) =>
            new()
            {
                Position = new(x, y),
                Size = new(width, height),
                Action = () => popup.Run(action)
            };

        void RefreshHeader()
        {
            navigation.Clear();
            navigation.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = theme.Background5 });
            var all = Button(32, 6, 135, 50, () => Select(-1));
            all.Add(Icon(FontAwesome.Solid.List, 25, 25, 17, theme.Light1));
            all.Add(Text(Ui.Tr("全部版本"), 46, 25, 21, Index < 0 ? Color4.White : theme.Light1, true));
            navigation.Add(all);
            if (Index >= 0)
            {
                navigation.Add(Icon(FontAwesome.Solid.ChevronRight, 181, 31, 12, theme.Light4));
                navigation.Add(Text("v" + builds[Index].Version, 210, 30, 21, Color4.White, true));
                if (Index + 1 < builds.Count)
                    VersionLink(810, Index + 1, true);
                if (Index > 0)
                    VersionLink(964, Index - 1, false);
            }
            else
            {
                var current = Button(883, 6, 235, 50, () => Select(0));
                current.Add(Text(Ui.Tr("当前版本"), 16, 25, 20, theme.Light1));
                current.Add(Text("v" + builds[0].Version, 108, 24, 21, Col(cyan), true));
                current.Add(Icon(FontAwesome.Solid.ChevronRight, 211, 25, 15, theme.Light1));
                navigation.Add(current);
            }
            navigation.Add(new Fill { Position = new(Index < 0 ? 42 : 207, 59), Size = new(Index < 0 ? 116 : 75, 3), Colour = theme.Colour1 });
        }
        void VersionLink(int x, int index, bool older)
        {
            var link = Button(x, 6, 147, 50, () => Select(index));
            link.Add(Icon(older ? FontAwesome.Solid.ChevronLeft : FontAwesome.Solid.ChevronRight,
                older ? 18 : 129, 25, 16, theme.Light1));
            link.Add(Text("v" + builds[index].Version, 73, 24, 19, theme.Content2, true, true));
            navigation.Add(link);
        }

        Drawable Build(int index, bool single)
        {
            var release = builds[index];
            var block = new Container { RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y };
            var content = Flow(14);
            content.Padding = new MarginPadding { Left = 52, Right = 52, Top = 20, Bottom = 34 };
            block.Add(new Fill { X = 50, Size = new(1052, 1.5f), Colour = theme.Background6 });
            block.Add(content);
            var title = new Container { Size = new(1048, 42) };
            content.Add(title);
            if (single)
                title.Add(Text(release.Date.ToString(Ui.Tr("yyyy 年 M 月 d 日")), 1040, 22, 20, theme.Light1).With(t => t.Origin = Anchor.CentreRight));
            Container version = single ? new Container { Size = new(246, 42) } : Button(0, 0, 246, 42, () => Select(index));
            version.Add(Text("MaiEditor", 10, 20, 23, theme.Content1, true));
            version.Add(Text("v" + release.Version, 121, 20, 23, theme.Colour0, true));
            if (!single)
                version.Add(Icon(FontAwesome.Solid.ChevronRight, 222, 21, 15, theme.Light2));
            title.Add(version);
            if (index == 0)
            {
                var tag = new Container { Position = new(256, 6), Size = new(89, 30), Masking = true, CornerRadius = 15 };
                tag.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(cyan), Alpha = .13f });
                tag.Add(Text(Ui.Tr("当前版本"), 44, 15, 18, Col(cyan), true, true));
                title.Add(tag);
            }
            foreach (var category in release.Entries.GroupBy(e => e.Category))
            {
                var heading = new Container { Size = new(1040, 25) };
                heading.Add(Text(Ui.Tr(category.Key), 10, 13, 22, theme.Light1, true));
                content.Add(heading);
                foreach (var entry in category)
                {
                    bool major = entry == release.Entries[0];
                    var colour = major ? Col("FFE699") : theme.Content1;
                    var icon = entry.Text.StartsWith("修复") ? FontAwesome.Solid.Check :
                        entry.Text.Contains("新增") || entry.Text.StartsWith("增加") || entry.Text.StartsWith("支持") ?
                        FontAwesome.Solid.Plus : FontAwesome.Regular.Circle;
                    var row = new Container { RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y };
                    row.Add(Icon(icon, 24, 12, 14, colour).With(i => i.Alpha = .64f));
                    var text = Text(Ui.Tr(entry.Text), 47, 0, 22, colour);
                    text.Origin = Anchor.TopLeft;
                    text.Width = 980;
                    text.AllowMultiline = true;
                    row.Add(text);
                    content.Add(row);
                }
            }
            return block;
        }

        public void Select(int index)
        {
            if (index == Index || index < -1 || index >= builds.Count)
                return;
            Index = index;
            details.Clear();
            detail = null;
            Listing.ClearTransforms();
            Listing.Alpha = index < 0 ? 1 : 0;
            if (index < 0)
                Listing.FadeInFromZero(150);
            else
            {
                detail = Scroll();
                details.Add(detail);
                detail.Add(Build(index, true));
                detail.FadeInFromZero(190);
                detail.MoveToX(26).MoveToX(0, 235, Easing.OutQuint);
            }
            RefreshHeader();
        }
        public void Back()
        {
            if (Index >= 0)
                Select(-1);
            else
                popup.Close();
        }
        public void Navigate(Key key)
        {
            var scroll = detail ?? Listing;
            switch (key)
            {
                case Key.Left when Index >= 0:
                    Select(Index + 1);
                    break;
                case Key.Right when Index > 0:
                    Select(Index - 1);
                    break;
                case Key.Enter when Index == -1:
                    Select(0);
                    break;
                case Key.Home:
                    scroll.ScrollToStart();
                    break;
                case Key.End:
                    scroll.ScrollToEnd();
                    break;
                case Key.PageDown:
                    scroll.ScrollBy(525);
                    break;
                case Key.PageUp:
                    scroll.ScrollBy(-525);
                    break;
                case Key.Down:
                    scroll.ScrollBy(72);
                    break;
                case Key.Up:
                    scroll.ScrollBy(-72);
                    break;
            }
        }
    }
}
