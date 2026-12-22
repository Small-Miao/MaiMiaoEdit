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
        readonly Container recent = new() { Position = new(541, 0), Size = new(675, 622) };
        readonly OsuSpriteText notice;
        readonly MasterBar audio;
        readonly List<Action> keyLabels = [];
        public void RefreshKeys() => keyLabels.ForEach(update => update());
        Container? opening;
        int first;
        protected override bool BlockPositionalInput => true;
        protected override bool BlockScrollInput => true;
        protected override bool BlockNonPositionalInput => true;
        public Welcome(Studio studio, bool intro, bool resume)
        {
            app = studio;
            this.resume = resume;
            RelativeSizeAxes = Axes.Both;
            Depth = -50;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientHorizontal(Col("16352E"), Col("101B19")) });
            Add(home);
            var canvas = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(1216, 622) };
            home.Add(canvas);
            var pivot = new Vector2(225, 170);
            foreach (int radius in new[] { 395, 500, 610, 730, 880, 1040 })
                canvas.Add(Ring(radius * 2, 1.6f, cyan, .06f, pivot));
            var header = new Container { RelativeSizeAxes = Axes.X, Height = 86 };
            home.Add(header);
            header.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col("0B1614"), Alpha = .43f });
            header.Add(new Sprite { Position = new(38, 43), Origin = Anchor.CentreLeft, Size = new(45), Texture = studio.Logo });
            header.Add(Text("MaiEditor", 94, 42, 27, bright, true));
            header.Add(Text("v" + typeof(Studio).Assembly.GetName().Version!.ToString(3), 228, 45, 16, muted));
            void Link(string caption, int x, int width, IconUsage icon, Action open, string tint = muted)
            {
                header.Add(new QuietAction(caption, x, 21, width, 44, () =>
                {
                    if (app.welcome == this && !app.modal && opening == null) app.Safe(open);
                }, icon, tint, 17));
            }
            Link("更新日志", 305, 119, FontAwesome.Solid.History, app.ShowChangelog);
            Link("快捷键", 428, 108, FontAwesome.Solid.Keyboard, app.ShortcutDialog);
#if !ANDROID
            Link("加入协作", 540, 119, FontAwesome.Solid.Users, app.JoinDialog, roomPink);
            Link("打开审阅", 663, 119, FontAwesome.Solid.Comments, app.BrowseReview, cyan);
#endif
            Link("", 792, 44, FontAwesome.Solid.Cog, app.OpenSettings);
            var actions = new Container { Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, Size = new(540, 46) };
            header.Add(actions);
            audio = new MasterBar(app) { Position = new(101, 0) };
            actions.Add(audio);
#if !ANDROID
            actions.Add(ActionButton("全屏", 345, 2, 86, 42, studio.WindowModeToggle));
#endif
            actions.Add(ActionButton("退出", 443, 2, 72, 42, () => { if (!app.OnExiting()) app.Exit(); }));
            if (resume)
                actions.Add(ActionButton("继续编辑", -47, 2, 132, 42, studio.EnterEditor, true));
            var badge = Emblem(238);
            badge.Position = pivot;
            canvas.Add(badge);
            canvas.Add(Text("MaiEditor", 225, 361, 66, bright, true, true));
            canvas.Add(Text("S I M A I    /    谱 面 编 辑 器", 225, 414, 17, muted, true, true));
            canvas.Add(ActionButton("新建项目", 21, 462, 408, 66, studio.NewDoc, true, FontAwesome.Solid.Plus, Cmd.New));
            canvas.Add(ActionButton("打开项目", 21, 541, 408, 66, () => studio.OpenDialog(), false, FontAwesome.Solid.FolderOpen, Cmd.Open));
            canvas.Add(recent);
            RefreshList();
            notice = Text("", 0, -106, 19, gold, false, true);
            notice.Anchor = Anchor.BottomCentre;
            home.Add(notice);
            var footer = new Container { Anchor = Anchor.BottomCentre, Origin = Anchor.BottomCentre, RelativeSizeAxes = Axes.X, Height = 75 };
            home.Add(footer);
            footer.Add(new Fill { RelativeSizeAxes = Axes.X, Height = 1, Colour = Col("35514A") });
            void Tip(string label, Cmd cmd, int x, int width)
            {
                var text = Text("", x, 37, 17, muted, max: width);
                footer.Add(text);
                keyLabels.Add(() => text.Text = app.Caption(label, cmd));
            }
            Tip(OperatingSystem.IsAndroid() ? "打开 maidata.txt" : "打开项目或拖入 .maiz", Cmd.Open, 42, 298);
            Tip("静音", Cmd.Mute, 362, 206);
            if (OperatingSystem.IsAndroid())
                footer.Add(Text("Android  ·  横屏", 590, 37, 17, muted));
            else
                Tip("切换全屏", Cmd.Window, 590, 240);
#if !ANDROID
            footer.Add(new QuietAction("第三方致谢", 846, 15, 162, 44, () =>
            {
                if (app.welcome == this && opening == null) app.Safe(app.ShowCredits);
            }, FontAwesome.Solid.Heart, muted, 17));
            footer.Add(new QuietAction("检查更新", 1014, 15, 160, 44, () =>
            {
                if (app.welcome == this && !app.modal && opening == null) app.Safe(app.OpenUpdates);
            }, FontAwesome.Solid.Download, cyan, 17));
#endif
            RefreshKeys();
            if (!studio.smoke && File.Exists(recovery))
                footer.Add(new Container { Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, Size = new(230, 44), Child = ActionButton("恢复上次编辑", 0, 0, 192, 44, studio.Recover) });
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
                BackgroundColour = Col(active ? cyan : "334A43"),
                Action = () => { if (app.welcome == this && !app.modal && opening == null) app.Safe(invoke); }
            };
            button.Set(icon == null ? label : "", 16, w, active);
            if (icon != null)
            {
                var fg = active ? ink : bright;
                button.Add(new SpriteIcon { Position = new(25, h / 2), Origin = Anchor.CentreLeft, Size = new(23), Icon = icon.Value, Colour = Col(fg) });
                button.Add(Text(label, 70, h / 2, 23, fg, true));
                if (shortcut is { } id)
                {
                    var hint = Text("", w - 24, h / 2, 17, active ? "22574B" : muted, true, max: w - 218);
                    hint.Origin = Anchor.CentreRight;
                    button.Add(hint);
                    keyLabels.Add(() => hint.Text = app.Shortcut(id));
                }
            }
            return button;
        }
        public void RefreshList()
        {
            recent.Clear();
            var entries = app.history.Entries;
            first = Math.Min(first, entries.Count <= 4 ? 0 : 4);
            recent.Add(new Container { Masking = true, CornerRadius = 19, RelativeSizeAxes = Axes.Both, Child = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col("20312D") } });
            recent.Add(new SpriteIcon { Icon = FontAwesome.Solid.History, Position = new(35, 49), Origin = Anchor.CentreLeft, Size = new(23), Colour = Col(cyan) });
            recent.Add(Text("最近项目", 76, 49, 27, bright, true));
            recent.Add(new Fill { X = 34, Y = 91, Size = new(607, 1), Colour = Col("395049") });
            if (entries.Count == 0)
            {
                var empty = new Container { Position = new(337, 268), Origin = Anchor.Centre, Size = new(120) };
                empty.Add(Ring(118, 2, cyan, .2f, new(60)));
                empty.Add(new SpriteIcon { Anchor = Anchor.Centre, Origin = Anchor.Centre, Icon = FontAwesome.Solid.Music, Size = new(47), Colour = Col(cyan) });
                recent.Add(empty);
                recent.Add(Text("还没有最近项目", 337, 375, 25, bright, true, true));
                recent.Add(Text("打开或保存谱面后，就能在这里继续编辑。", 337, 422, 17, muted, false, true));
            }
            else
            {
                recent.Add(Text($"{first + 1} – {Math.Min(entries.Count, first + 4)}    /    {entries.Count}", 530, 50, 18, muted, true));
                for (int i = first; i < Math.Min(entries.Count, first + 4); i++)
                {
                    var item = entries[i];
                    float y = 109 + (i - first) * 102;
                    var bg = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col("293E38") };
                    var row = new ProjectRow(bg)
                    {
                        Position = new(26, y),
                        Size = new(623, 92),
                        Masking = true,
                        CornerRadius = 10,
                        Action = () => { if (app.welcome == this && !app.modal) app.Safe(() => app.OpenRecent(item)); }
                    };
                    row.Add(bg);
                    row.Add(new Container
                    {
                        Position = new(17, 16),
                        Size = new(60),
                        Masking = true,
                        CornerRadius = 9,
                        Children = [
                        new Fill{RelativeSizeAxes=Axes.Both,Colour=Col("182C27")},
                        new SpriteIcon{Icon=FontAwesome.Solid.Music,Anchor=Anchor.Centre,Origin=Anchor.Centre,Size=new(24),Colour=Col(cyan)}]
                    });
                    row.Add(Text(item.Title, 95, 29, 22, bright, true, false, 346));
                    var path = Path.GetDirectoryName(item.FileName) ?? item.FileName;
                    if (path.Length > 40)
                        path = "…" + path[^39..];
                    row.Add(Text((item.Artist.Length > 0 ? item.Artist + "   ·   " : "") + path, 95, 62, 16, muted, false, false, 412));
                    row.Add(Text(item.Opened.ToLocalTime().ToString("MM/dd  HH:mm"), 449, 29, 15, muted));
                    recent.Add(row);
                    recent.Add(ActionButton("×", 597, y + 25, 40, 40, () => app.RemoveRecent(item)));
                }
            }
            recent.Add(ActionButton("打开示例谱面", 29, 549, 182, 46, app.OpenExample));
            if (entries.Count > 4)
                recent.Add(ActionButton(first == 0 ? "下一页" : "上一页", 498, 549, 143, 46, () => { first = first == 0 ? 4 : 0; RefreshList(); }));
        }
        sealed partial class ProjectRow(Fill background) : ClickableContainer
        {
            protected override bool OnHover(HoverEvent e)
            {
                background.FadeColour(Col("38594F"), 110);
                return true;
            }
            protected override void OnHoverLost(HoverLostEvent e) => background.FadeColour(Col("293E38"), 150);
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
            var skip = Text("按任意键跳过", 0, -54, 16, muted, false, true);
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
            recent.MoveToX(592).MoveToX(541, 420, Easing.OutQuint);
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
                caption.Text = app.cfg.Muted ? "静音" : $"{v:0%}";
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
