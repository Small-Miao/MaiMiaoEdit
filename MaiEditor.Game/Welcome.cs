using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;
using Circle = osu.Framework.Graphics.Shapes.Circle;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class Welcome : OverlayContainer
    {
        readonly Studio app;
        readonly bool resume;
        readonly Container home = new() { RelativeSizeAxes = Axes.Both };
        readonly Container recent = new() { Position = new(HomeLayout.PanelX, 0), Size = new(HomeLayout.PanelWidth, HomeLayout.Height) };
        readonly Container list = new() { RelativeSizeAxes = Axes.Both };
        readonly RowScrollbar rail;
        readonly OsuSpriteText notice;
        readonly MasterBar audio;
        readonly List<Action> keyLabels = [];
        public void RefreshKeys() => keyLabels.ForEach(update => update());
        Container? opening;
        int first;
        public int FirstVisible => first;
        public bool CanResume => resume;
        protected override bool BlockPositionalInput => true;
        protected override bool BlockScrollInput => true;
        protected override bool BlockNonPositionalInput => true;
        public Welcome(Studio studio, bool intro, bool resume, int start = 0)
        {
            first = start;
            app = studio;
            this.resume = resume;
            RelativeSizeAxes = Axes.Both;
            Depth = -50;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientHorizontal(Col(HomeLayout.Light), Col(HomeLayout.Shade)) });
            Add(home);
            var canvas = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(HomeLayout.Width, HomeLayout.Height) };
            home.Add(canvas);
            var pivot = new Vector2(HomeLayout.CenterX, HomeLayout.CenterY);
            canvas.Add(Ring(822, 2, cyan, .065f, pivot));
            canvas.Add(Ring(1088, 1.5f, cyan, .05f, pivot));
            var header = new Container { RelativeSizeAxes = Axes.X, Height = 64 };
            home.Add(header);
            header.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Menu) });
            header.Add(new Sprite { Position = new(30, 32), Origin = Anchor.CentreLeft, Size = new(36), Texture = studio.Logo });
            header.Add(Text("MaiEditor", 78, 31, 25, bright, true));
            header.Add(Text("v" + typeof(Studio).Assembly.GetName().Version!.ToString(3), 203, 34, 16, muted));
            header.Add(Block(282, 20, 1, 24, line));
            void Link(string caption, int x, int width, IconUsage icon, Action open)
            {
                header.Add(new QuietAction(caption, x, 10, width, 44, () =>
                {
                    if (app.welcome == this && !app.modal && opening == null) app.Safe(open);
                }, icon, HomeLayout.Link, 17));
            }
            Link(Ui.Tr("更新日志"), 300, 119, FontAwesome.Solid.History, app.ShowChangelog);
            Link(Ui.Tr("快捷键"), 423, 108, FontAwesome.Solid.Keyboard, app.ShortcutDialog);
#if !ANDROID
            Link(Ui.Tr("加入协作"), 535, 119, FontAwesome.Solid.Users, app.JoinDialog);
            Link(Ui.Tr("打开审阅"), 658, 119, FontAwesome.Solid.Comments, app.BrowseReview);
            Link(Ui.Tr("设置"), 781, 90, FontAwesome.Solid.Cog, app.OpenSettings);
#else
            Link(Ui.Tr("设置"), 535, 90, FontAwesome.Solid.Cog, app.OpenSettings);
#endif
            var actions = new Container { Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, Size = new(540, 46) };
            header.Add(actions);
            audio = new MasterBar(app) { Position = new(101, 0) };
            actions.Add(audio);
#if !ANDROID
            actions.Add(new QuietAction(Ui.Tr("全屏"), 332, 2, 98, 42, () => app.Safe(studio.WindowModeToggle), FontAwesome.Solid.Expand, HomeLayout.Link));
#endif
            actions.Add(new QuietAction(Ui.Tr("退出"), 430, 2, 94, 42, () => { if (!app.OnExiting()) app.Exit(); }, FontAwesome.Solid.SignOutAlt, HomeLayout.Link));
            if (resume)
                actions.Add(ActionButton(Ui.Tr("继续编辑"), -22, 2, 114, 42, studio.EnterEditor, true));

            var badge = Emblem(HomeLayout.Mark);
            badge.Position = pivot;
            canvas.Add(badge);
            canvas.Add(Text("MaiEditor", HomeLayout.CenterX, 326, 68, bright, true, true));
            canvas.Add(Text(Ui.Tr("S I M A I    /    谱 面 编 辑 器"), HomeLayout.CenterX, 378, 18, muted, true, true));
            canvas.Add(ActionButton(Ui.Tr("新建项目"), HomeLayout.ActionsX, HomeLayout.NewY, HomeLayout.ActionsWidth, 64, studio.NewDoc, true, FontAwesome.Solid.Plus, Cmd.New));
            canvas.Add(ActionButton(Ui.Tr("打开项目"), HomeLayout.ActionsX, HomeLayout.OpenY, HomeLayout.ActionsWidth, 64, () => studio.OpenDialog(), false, FontAwesome.Solid.FolderOpen, Cmd.Open));
            canvas.Add(recent);
            recent.Add(new Container { Masking = true, CornerRadius = 20, RelativeSizeAxes = Axes.Both, Child = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Base) } });
            recent.Add(Glyph(FontAwesome.Solid.History, 46, 46, 23, cyan));
            recent.Add(Text(Ui.Tr("最近项目"), 74, 46, 27, bright, true));
            recent.Add(list);
            recent.Add(rail = new RowScrollbar(HomeLayout.Rail, HomeLayout.ListTop, HomeLayout.ListHeight, ScrollTo));
            RefreshList();
            notice = Text("", 0, -96, 19, gold, false, true);
            notice.Anchor = Anchor.BottomCentre;
            home.Add(notice);
            var footer = new Container { Anchor = Anchor.BottomCentre, Origin = Anchor.BottomCentre, RelativeSizeAxes = Axes.X, Height = 64 };
            home.Add(footer);
            footer.Add(new Fill { RelativeSizeAxes = Axes.X, Height = 1, Colour = Col(line), Alpha = .7f });
            footer.Add(Glyph(FontAwesome.Solid.FileAudio, 45, 32, 19, muted));
            footer.Add(Text(OperatingSystem.IsAndroid() ? Ui.Tr("打开 maidata.txt   ·   Android 横屏") : Ui.Tr("maidata.txt 谱面    /    .maiz 谱面包    /    .maireview 审阅包"), 68, 32, 17, muted));
            bool recover = !studio.smoke && File.Exists(recovery);
#if !ANDROID
            var links = new Container { Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, Size = new(recover ? 525 : 323, 44) };
            footer.Add(links);
            links.Add(new QuietAction(Ui.Tr("第三方致谢"), 0, 0, 151, 44, () =>
            {
                if (app.welcome == this && !app.modal && opening == null) app.Safe(app.ShowCredits);
            }, FontAwesome.Solid.Heart, HomeLayout.Link, 17));
            links.Add(new QuietAction(Ui.Tr("检查更新"), 155, 0, 142, 44, () =>
            {
                if (app.welcome == this && !app.modal && opening == null) app.Safe(app.OpenUpdates);
            }, FontAwesome.Solid.Download, HomeLayout.Link, 17));
#endif
            RefreshKeys();
            if (recover)
                footer.Add(new Container { Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, Size = new(230, 44), Child = ActionButton(Ui.Tr("恢复上次编辑"), 0, 0, 192, 44, studio.Recover) });
            if (intro)
            {
                home.Alpha = 0;
                opening = new Container { RelativeSizeAxes = Axes.Both, Depth = -1 };
                Add(opening);
            }
        }

        static OsuSpriteText Text(string value, float x, float y, int size, string colour = bright, bool strong = false, bool centered = false, float max = 0)
        {
            var t = new OsuSpriteText
            {
                Position = new(x, y),
                Origin = centered ? Anchor.Centre : Anchor.CentreLeft,
                Text = value,
                Colour = Col(colour),
                Shadow = false,
                Font = OsuFont.GetFont(size: size, weight: strong ? FontWeight.Bold : FontWeight.Medium)
            };
            if (max > 0)
            {
                t.MaxWidth = max;
                ((SpriteText)t).Truncate = true;
            }
            return t;
        }
        static CircularProgress Ring(float size, float width, string colour, float opacity, Vector2 pos)
            => new()
            {
                Position = pos,
                Origin = Anchor.Centre,
                Size = new(size),
                InnerRadius = width * 2 / size,
                Progress = 1,
                Colour = Col(colour),
                Alpha = opacity
            };
        Container Emblem(float size)
        {
            var group = new Container { Origin = Anchor.Centre, Size = new(size) };
            Vector2 cp = new(size / 2);
            group.Add(Ring(size * 1.16f, 2, cyan, .34f, cp));
            group.Add(Ring(size * 1.35f, 1, cyan, .22f, cp));
            for (int i = 0; i < 64; i++)
            {
                float angle = (i + 4) * 360f / 64;
                var dir = Geometry.Polar(angle * Math.PI / 180, size * .631f);
                group.Add(new Fill { Position = cp + new Vector2(dir.X, dir.Y), Origin = Anchor.Centre, Rotation = angle, Size = i % 8 == 0 ? new(4, 17) : new(2, 6), Colour = Col(i % 8 == 0 ? cyan : muted), Alpha = i % 8 == 0 ? .95f : .4f });
            }

            group.Add(new Sprite { Texture = app.Logo, Size = new(size), Anchor = Anchor.Centre, Origin = Anchor.Centre });
            return group;
        }
        StudioButton ActionButton(string label, float x, float y, float w, float h, Action invoke, bool active = false, IconUsage? icon = null, Cmd? shortcut = null)
        {
            var button = new StudioButton
            {
                Position = new(x, y),
                Size = new(w, h),
                BackgroundColour = Col(active ? cyan : EditorTheme.Button),
                Action = () => { if (app.welcome == this && !app.modal && opening == null) app.Safe(invoke); }
            };
            button.Set(icon == null ? label : "", 16, w, active);
            if (icon != null)
            {
                var fg = active ? EditorTheme.Canvas : bright;
                button.Add(new SpriteIcon { Position = new(25, h / 2), Origin = Anchor.CentreLeft, Size = new(23), Icon = icon.Value, Colour = Col(fg) });
                button.Add(Text(label, 70, h / 2, 23, fg, true));
                if (shortcut is { } id)
                {
                    var hint = Text("", w - 24, h / 2, 17, active ? EditorTheme.Canvas : muted, true, max: w - 218);
                    hint.Origin = Anchor.CentreRight;
                    button.Add(hint);
                    keyLabels.Add(() => hint.Text = app.Shortcut(id));
                }
            }
            return button;
        }
        void ScrollTo(int index)
        {
            int next = HomeLayout.Offset(index, app.history.Entries.Count);
            if (next == first) return;
            first = next;
            RefreshList();
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (!rail.Held && opening == null && !app.modal && recent.Contains(e.ScreenSpaceMousePosition))
                ScrollTo(first - Math.Sign(e.ScrollDelta.Y));
            return true;
        }

        public void RefreshList()
        {
            // 仅替换行，拖动中的轨道不能随行一起清空。
            list.Clear();
            var entries = app.history.Entries;
            first = HomeLayout.Offset(first, entries.Count);
            rail.Sync(entries.Count, HomeLayout.Rows, first);
            if (entries.Count > 0)
            {
                var count = Text(HomeLayout.Count(first, entries.Count), HomeLayout.PanelWidth - 36, 46, 17, muted, true);
                count.Origin = Anchor.CentreRight;
                list.Add(count);
            }
            for (int i = first; i < Math.Min(entries.Count, first + HomeLayout.Rows); i++)
            {
                var item = entries[i];
                float y = HomeLayout.ListTop + (i - first) * HomeLayout.Stride;
                var bg = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(panel) };
                var row = new ProjectRow(bg)
                {
                    Position = new(HomeLayout.Inset, y),
                    Size = new(HomeLayout.ContentWidth, HomeLayout.RowHeight),
                    Masking = true,
                    CornerRadius = 10,
                    Action = () => { if (app.welcome == this && !app.modal && opening == null) app.Safe(() => app.OpenRecent(item)); }
                };
                row.Add(bg);
                if (i == 0) row.Add(Block(0, 14, 4, 58, cyan));
                var cover = new Container { Position = new(16, 12), Size = new(62), Masking = true, CornerRadius = 9 };
                cover.Add(Block(0, 0, 62, 62, ink));
                if (item.Thumbnail is { Length: coverSize * coverSize * 4 } pixels) cover.Add(app.CoverSprite(pixels));
                else cover.Add(Glyph(FontAwesome.Solid.Music, 31, 31, 24, cyan));
                row.Add(cover);
                row.Add(Text(item.Title, 96, 27, 23, bright, true, max: 424));
                var path = Path.GetFileName(Path.GetDirectoryName(item.FileName)) ?? item.FileName;
                row.Add(Text((item.Artist.Length > 0 ? item.Artist + "   ·   " : "") + path, 96, 59, 17, muted, max: 424));
                row.Add(Text(item.Opened.ToLocalTime().ToString("MM/dd  HH:mm"), 540, 27, 16, muted));
                for (int k = 1; k <= 7; k++)
                    if ((item.Levels & (1 << k)) != 0)
                        row.Add(new Circle { Position = new(540 + (k - 1) * 16, 53), Size = new(11), Colour = Col(colours[k]) });
                list.Add(row);
                list.Add(ActionButton("×", HomeLayout.PanelWidth - 80, y + 23, 40, 40, () => app.RemoveRecent(item)));
            }
            if (entries.Count < 3) AddDropZone(entries.Count);
        }

        void AddDropZone(int count)
        {
            float top = count * HomeLayout.Stride, height = HomeLayout.ListHeight - top;
            var bg = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(HomeLayout.Drop) };
            var zone = new ProjectRow(bg, HomeLayout.Drop)
            {
                Position = new(HomeLayout.Inset, HomeLayout.ListTop + top),
                Size = new(HomeLayout.ContentWidth, height),
                Masking = true,
                CornerRadius = 14,
                Action = () => { if (app.welcome == this && !app.modal && opening == null) app.Safe(() => app.OpenDialog()); }
            };
            zone.Add(bg);
            const int x = HomeLayout.ContentWidth / 2;
            float y = height / 2 - 43;
            foreach (var bar in HomeLayout.Wave)
                zone.Add(Block(x + bar.X - 2, y - bar.Height / 2, 4, bar.Height, cyan, bar.Opacity));
            zone.Add(new Circle { Position = new(x, y), Origin = Anchor.Centre, Size = new(110), Colour = Col(cyan), Alpha = .10f });
            zone.Add(Ring(110, 2, cyan, .48f, new(x, y)));
            zone.Add(Glyph(FontAwesome.Solid.FolderOpen, x + 2, y, 46, cyan));
            zone.Add(Text(OperatingSystem.IsAndroid() ? Ui.Tr("点击打开谱面") : Ui.Tr("拖入谱面包，或点击打开"), x, y + 96, 26, bright, true, true));
            zone.Add(Text(count == 0 ? Ui.Tr("打开过的项目会出现在这里") : Ui.Tr("打开其他项目"), x, y + 137, 18, muted, centered: true));
            list.Add(zone);
        }

        sealed partial class ProjectRow(Fill background, string normal = EditorTheme.Elevated) : ClickableContainer
        {
            protected override bool OnHover(HoverEvent e)
            {
                background.FadeColour(Col(EditorTheme.Hover), 110);
                return true;
            }
            protected override void OnHoverLost(HoverLostEvent e) => background.FadeColour(Col(normal), 150);
        }

        protected override void PopIn()
        {
            this.FadeIn();
            if (opening == null)
            {
                home.FadeInFromZero(200);
                return;
            }
            var center = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(600) };
            opening.Add(center);
            for (int i = 0; i < 3; i++)
            {
                var wave = Ring(360, 3, cyan, 0, new(300, 256));
                center.Add(wave);
                wave.ScaleTo(.6f).Delay(150 + i * 255).ScaleTo(2.8f, 1000, Easing.OutCubic);
                wave.Delay(150 + i * 255).FadeTo(.65f, 90).Then().FadeOut(865, Easing.OutQuad);
            }
            var mark = Emblem(256);
            mark.Position = new(300, 256);
            center.Add(mark);
            mark.ScaleTo(.48f).ScaleTo(1, 620, Easing.OutElastic);
            mark.FadeInFromZero(200);
            mark.RotateTo(-9).RotateTo(5, 420, Easing.OutQuint).Then().RotateTo(0, 460, Easing.OutElastic);
            mark.Delay(675).ScaleTo(1.055f, 95, Easing.OutQuint).Then().ScaleTo(1, 300, Easing.OutCubic);
            var title = Text("MaiEditor", 300, 485, 51, bright, true, true);
            center.Add(title);
            title.FadeOut().Delay(260).FadeIn(380);
            title.MoveToY(517).Delay(260).MoveToY(485, 430, Easing.OutQuint);
            var skip = Text(Ui.Tr("按任意键跳过"), 0, -54, 16, muted, false, true);
            skip.Anchor = Anchor.BottomCentre;
            opening.Add(skip);
            Scheduler.AddDelayed(Skip, 1550);
        }
        public void Skip()
        {
            if (opening == null)
                return;
            opening.FadeOut(210, Easing.OutQuad).Expire();
            opening = null;
            home.FadeIn(330, Easing.OutQuint);
            recent.MoveToX(HomeLayout.PanelX + 18).MoveToX(HomeLayout.PanelX, 280, Easing.OutQuint);
        }
        protected override void PopOut() => this.FadeOut(160, Easing.OutQuint);
        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (opening != null)
                Skip();
            return true;
        }
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (app.welcome != this || app.modal || e.Repeat)
                return true;
            if (opening != null)
            {
                Skip();
                return true;
            }
            app.Safe(() =>
            {
                if (e.Key == Key.Escape && resume)
                    app.EnterEditor();
                if (!rail.Held && !e.ControlPressed && !e.ShiftPressed && !e.AltPressed)
                {
                    if (e.Key == Key.PageDown) ScrollTo(first + HomeLayout.Rows);
                    if (e.Key == Key.PageUp) ScrollTo(first - HomeLayout.Rows);
                }
                var action = app.MatchKey(Chord(e));
                if (action is Cmd.Mute or Cmd.Window or Cmd.New or Cmd.Open or Cmd.Recover or Cmd.Keys)
                    app.RunCommand(action.Value, e);
            });
            return true;
        }
        protected override void Update()
        {
            base.Update();
            notice.Text = app.messageUntil > Clock.CurrentTime ? app.message : "";
            audio.Refresh();
        }

        sealed partial class MasterBar : Container
        {
            readonly Studio app;
            readonly SpriteIcon icon;
            readonly OsuSpriteText caption;
            readonly SettingBar level;
            public MasterBar(Studio studio)
            {
                app = studio;
                Size = new(225, 46);
                Add(icon = new SpriteIcon { Position = new(0, 23), Origin = Anchor.CentreLeft, Size = new(24) });
                Add(level = new SettingBar(0, 100, 1, app.cfg.Master * 100, 100, value => app.SetMaster(value / 100))
                {
                    Position = new(36, 16), Width = 128
                });
                Add(caption = Text("", 173, 23, 17, bright, true));
                Refresh();
            }
            public void Refresh()
            {
                float v = app.cfg.Muted ? 0 : app.cfg.Master;
                icon.Icon = v == 0 ? FontAwesome.Solid.VolumeMute : FontAwesome.Solid.VolumeUp;
                icon.Colour = Col(app.cfg.Muted ? gold : bright);
                level.Sync(v * 100);
                caption.Text = app.cfg.Muted ? Ui.Tr("静音") : $"{v:0%}";
            }
            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (ToLocalSpace(e.ScreenSpaceMousePosition).X < 35)
                {
                    app.ToggleMute();
                    return true;
                }
                return false;
            }
            protected override bool OnScroll(ScrollEvent e)
            {
                app.SetMaster(app.cfg.Master + .02f * Math.Sign(e.ScrollDelta.Y));
                return true;
            }
        }
    }
}
