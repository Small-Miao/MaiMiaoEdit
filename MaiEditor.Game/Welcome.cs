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
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = ColourInfo.GradientHorizontal(Col("334D44"), Col(EditorTheme.Input)) });
            Add(home);
            var canvas = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(1216, 622) };
            home.Add(canvas);
            var pivot = new Vector2(225, 170);
            foreach (int radius in new[] { 395, 500, 610, 730, 880, 1040 })
                canvas.Add(Ring(radius * 2, 1.6f, cyan, .06f, pivot));
            var header = new Container { RelativeSizeAxes = Axes.X, Height = 86 };
            home.Add(header);
            header.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Menu) });
            header.Add(new Sprite { Position = new(38, 43), Origin = Anchor.CentreLeft, Size = new(45), Texture = studio.Logo });
            header.Add(Text("MaiEditor", 94, 42, 27, bright, true));
            header.Add(Text("v" + typeof(Studio).Assembly.GetName().Version!.ToString(3), 228, 45, 16, muted));
            void Link(string caption, int x, int width, IconUsage icon, Action open)
            {
                header.Add(new QuietAction(caption, x, 21, width, 44, () =>
                {
                    if (app.welcome == this && !app.modal && opening == null) app.Safe(open);
                }, icon, muted, 17));
            }
            Link("更新日志", 305, 119, FontAwesome.Solid.History, app.ShowChangelog);
            Link("快捷键", 428, 108, FontAwesome.Solid.Keyboard, app.ShortcutDialog);
#if !ANDROID
            Link("加入协作", 540, 119, FontAwesome.Solid.Users, app.JoinDialog);
            Link("打开审阅", 663, 119, FontAwesome.Solid.Comments, app.BrowseReview);
#endif
            Link("设置", 785, 90, FontAwesome.Solid.Cog, app.OpenSettings);
            var actions = new Container { Anchor = Anchor.CentreRight, Origin = Anchor.CentreRight, Size = new(540, 46) };
            header.Add(actions);
            audio = new MasterBar(app) { Position = new(101, 0) };
            actions.Add(audio);
#if !ANDROID
            actions.Add(new QuietAction("全屏", 332, 2, 98, 42, () => app.Safe(studio.WindowModeToggle), FontAwesome.Solid.Expand, muted));
#endif
            actions.Add(new QuietAction("退出", 430, 2, 94, 42, () => { if (!app.OnExiting()) app.Exit(); }, FontAwesome.Solid.SignOutAlt, muted));
            if (resume)
                actions.Add(ActionButton("继续编辑", -22, 2, 114, 42, studio.EnterEditor, true));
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
            footer.Add(new Fill { RelativeSizeAxes = Axes.X, Height = 1, Colour = Col(EditorTheme.Border) });
            void Tip(string label, Cmd cmd, int x, int width)
            {
                var text = Text("", x, 37, 17, muted, max: width);
                footer.Add(text);
                keyLabels.Add(() => text.Text = app.Caption(label, cmd));
            }
            footer.Add(Glyph(FontAwesome.Solid.FolderOpen, 45, 37, 19, muted));
            Tip(OperatingSystem.IsAndroid() ? "打开 maidata.txt" : "打开项目或拖入 .maiz", Cmd.Open, 68, 288);
            footer.Add(Glyph(FontAwesome.Solid.VolumeMute, 383, 37, 18, muted));
            Tip("静音", Cmd.Mute, 405, 175);
            if (OperatingSystem.IsAndroid())
                footer.Add(Text("Android  ·  横屏", 590, 37, 17, muted));
            else
            {
                footer.Add(Glyph(FontAwesome.Solid.Expand, 591, 37, 18, muted));
                Tip("切换全屏", Cmd.Window, 614, 214);
            }
#if !ANDROID
            footer.Add(new QuietAction("第三方致谢", 846, 15, 162, 44, () =>
            {
                if (app.welcome == this && opening == null) app.Safe(app.ShowCredits);
            }, FontAwesome.Solid.Heart, muted, 17));
            footer.Add(new QuietAction("检查更新", 1014, 15, 160, 44, () =>
            {
                if (app.welcome == this && !app.modal && opening == null) app.Safe(app.OpenUpdates);
            }, FontAwesome.Solid.Download, muted, 17));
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
        public void RefreshList()
        {
            recent.Clear();
            var entries = app.history.Entries;
            first = Math.Min(first, entries.Count <= 4 ? 0 : 4);
            recent.Add(new Container { Masking = true, CornerRadius = 19, RelativeSizeAxes = Axes.Both, Child = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Base) } });
            recent.Add(new SpriteIcon { Icon = FontAwesome.Solid.History, Position = new(35, 49), Origin = Anchor.CentreLeft, Size = new(23), Colour = Col(cyan) });
            recent.Add(Text("最近项目", 76, 49, 27, bright, true));
            recent.Add(new Fill { X = 34, Y = 91, Size = new(607, 1), Colour = Col(EditorTheme.Border) });
            if (entries.Count == 0)
            {
                recent.Add(Text("从示例开始，打开或保存的项目会出现在这里", 34, 126, 17, muted));
                ExampleCard(false, 29);
                ExampleCard(true, 347);
            }
            else
            {
                recent.Add(Text($"{first + 1} – {Math.Min(entries.Count, first + 4)}    /    {entries.Count}", 530, 50, 18, muted, true));
                for (int i = first; i < Math.Min(entries.Count, first + 4); i++)
                {
                    var item = entries[i];
                    float y = 109 + (i - first) * 102;
                    var bg = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Elevated) };
                    var row = new ProjectRow(bg)
                    {
                        Position = new(26, y),
                        Size = new(623, 92),
                        Masking = true,
                        CornerRadius = 10,
                        Action = () => { if (app.welcome == this && !app.modal) app.Safe(() => app.OpenRecent(item)); }
                    };
                    row.Add(bg);
                    var cover = new Container { Position = new(16, 15), Size = new(62), Masking = true, CornerRadius = 9 };
                    cover.Add(Block(0, 0, 62, 62, ink));
                    if (item.Thumbnail is { Length: coverSize * coverSize * 4 } pixels) cover.Add(app.CoverSprite(pixels));
                    else cover.Add(Glyph(FontAwesome.Solid.Music, 31, 31, 24, cyan));
                    row.Add(cover);
                    for (int k = 1; k <= 7; k++)
                        if ((item.Levels & (1 << k)) != 0)
                            row.Add(new Circle { Position = new(446 + (k - 1) * 16, 56), Size = new(11), Colour = Col(colours[k]) });
                    row.Add(Text(item.Title, 95, 29, 22, bright, true, false, 346));
                    var path = Path.GetFileName(Path.GetDirectoryName(item.FileName)) ?? item.FileName;
                    if (path.Length > 40)
                        path = "…" + path[^39..];
                    row.Add(Text((item.Artist.Length > 0 ? item.Artist + "   ·   " : "") + path, 95, 62, 16, muted, false, false, 330));
                    row.Add(Text(item.Opened.ToLocalTime().ToString("MM/dd  HH:mm"), 449, 29, 15, muted));
                    recent.Add(row);
                    recent.Add(ActionButton("×", 597, y + 25, 40, 40, () => app.RemoveRecent(item)));
                }
            }
            if (entries.Count > 0)
            {
                recent.Add(ActionButton("标准示例", 29, 549, 182, 46, app.OpenExample));
                recent.Add(ActionButton("Alpha 示例", 223, 549, 160, 46, () => app.OpenExample(true)));
            }
            if (entries.Count > 4)
                recent.Add(ActionButton(first == 0 ? "下一页" : "上一页", 498, 549, 143, 46, () => { first = first == 0 ? 4 : 0; RefreshList(); }));
        }
        void ExampleCard(bool alpha, float x)
        {
            string tint = alpha ? violet : cyan;
            var bg = Block(0, 0, 299, 435, EditorTheme.Elevated);
            var card = new ProjectRow(bg)
            {
                Position = new(x, 160), Size = new(299, 435), Masking = true, CornerRadius = 14,
                Action = () => { if (app.welcome == this && !app.modal) app.Safe(() => app.OpenExample(alpha)); }
            };
            card.Add(bg);
            card.Add(Block(0, 0, 299, 202, tint, .07f));
            var pivot = new Vector2(149, 101);
            for (int i = 0; i < 3; i++)
                card.Add(Ring(102 + i * 36, 1.5f, tint, .45f - i * .14f, pivot));
            for (int i = 0; i < 8; i++)
            {
                var v = Geometry.Polar((i + (alpha ? .5 : 0)) * Math.Tau / 8);
                card.Add(new Circle { Origin = Anchor.Centre, Position = pivot + new Vector2(v.X, v.Y) * (i % 2 == 0 ? 87 : 69),
                    Size = new(i % 2 == 0 ? 10 : 6), Colour = Col(tint) });
            }
            card.Add(Glyph(alpha ? FontAwesome.Solid.Magic : FontAwesome.Solid.Music, 149, 101, 40, tint));
            card.Add(Text(alpha ? "Alpha 演出示例" : "标准谱面示例", 23, 238, 17, tint, true));
            card.Add(Text(alpha ? "Orbit" : "Starlight", 23, 280, 32, bright, true));
            card.Add(Text(alpha ? "字幕、镜头与滤镜" : "音符、滑轨与节奏", 23, 321, 17, muted));
            card.Add(Block(23, 351, 253, 1, line));
            card.Add(Text(alpha ? "打开演出" : "打开编排", 23, 392, 19, tint, true));
            card.Add(Glyph(FontAwesome.Solid.ArrowRight, 264, 392, 19, tint));
            recent.Add(card);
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
