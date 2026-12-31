// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 参考 osu!lazer 的 SettingsPanel、SettingsSection 与 SettingsSidebar。许可见 MaiEditor.Resources/OSU-LICENCE.txt。
using osu.Framework.Input.Events;
using osu.Framework.Allocation;
using osu.Game.Overlays;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    SettingsOverlay? settings;
    SettingsDrawer? settingsDrawer => settings?.Drawer;
    const int drawerWidth = 622;
    static readonly OverlayColourProvider preferencesPalette = new(OverlayColourScheme.Aquamarine);

    void OpenSettings()
    {
        if (settings != null) return;
#if !ANDROID
        CloseChat();
#endif
        if (drag.Length > 0) { Msg(Ui.Tr("请先完成当前拖动")); return; }
        ClosePopup();
        GetContainingFocusManager()?.ChangeFocus(null);
        stage.Add(settings = new SettingsOverlay(this));
        settings.Show();
    }

    void CloseSettings()
    {
        if (settings == null) return;
        GetContainingFocusManager()?.ChangeFocus(null);
        settings.Hide();
        settings.Expire();
        settings = null;
        Safe(Store);
    }

    void CycleLanguage()
    {
        Ui.Language = cfg.Language = (cfg.Language + 1) % 3;
        messageUntil = 0;
        Schedule(() =>
        {
            BuildMenu();
            playbackControl.RefreshLanguage();
            gameplayButton.RefreshLanguage();
            tapButton.RefreshLanguage();
            if (welcome is { } previous)
            {
                previous.Expire();
                stage.Add(welcome = new Welcome(this, false, previous.CanResume, previous.FirstVisible));
                welcome.Show();
            }
            settings?.ReloadLanguage();
            designReady = false;
            designShelf?.SelectEffect(false);
            refreshScriptLanguage?.Invoke();
        });
    }

    sealed partial class SettingsOverlay : OverlayContainer
    {
        readonly Studio owner;
        public SettingsDrawer Drawer { get; private set; }
        public readonly SpeedPreview Preview;
        public readonly MuriPreview Detection;

        public SettingsOverlay(Studio app)
        {
            owner = app;
            RelativeSizeAxes = Axes.Both;
            Depth = -75;
            Children =
            [
                new Fill { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = .68f },
                Preview = new SpeedPreview(app),
                Detection = new MuriPreview(),
                Drawer = new SettingsDrawer(app)
            ];
        }

        public void ReloadLanguage()
        {
            // 切换语言时只替换抽屉内容，保持背景、试听状态和当前滚动位置。
            double position = Drawer.Scroll.Current;
            Drawer.Expire();
            Add(Drawer = new SettingsDrawer(owner) { RestoreScroll = position });
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var deps = new DependencyContainer(base.CreateChildDependencies(parent));
            deps.Cache(preferencesPalette);
            return deps;
        }
        protected override bool BlockPositionalInput => true;
        protected override bool BlockNonPositionalInput => true;
        protected override bool BlockScrollInput => true;
        protected override void PopIn()
        {
            this.FadeInFromZero(260, Easing.OutQuint);
            Drawer.MoveToX(-drawerWidth).MoveToX(0, 600, Easing.OutQuint);
        }
        protected override void PopOut()
        {
            this.FadeOut(210, Easing.OutQuint);
            Drawer.MoveToX(-drawerWidth, 400, Easing.OutQuint);
        }
        protected override void Update()
        {
            base.Update();
            Preview.ShowExample(Drawer.ShowSpeed && !Drawer.ShowMuri, DrawSize);
            Detection.ShowExample(Drawer.ShowMuri, DrawSize, owner.cfg.Muri, owner.cfg.Language);
        }
        protected override bool OnClick(ClickEvent e)
        {
            if (ToLocalSpace(e.ScreenSpaceMousePosition).X > drawerWidth && !Preview.IsHovered && !Detection.IsHovered)
                owner.CloseSettings();
            return true;
        }
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.Escape && !e.Repeat) owner.CloseSettings();
            return true;
        }
    }

    sealed partial class SettingsDrawer : Container
    {
        static readonly string accent = PaletteHex(preferencesPalette.Highlight1);
        static readonly string secondary = PaletteHex(preferencesPalette.Light1);
        public bool ShowMuri => highlighted == muriSection;
        int muriSection;
        public bool ShowSpeed => highlighted == 2 || Search.Text.Contains(Ui.Tr("流速"), StringComparison.OrdinalIgnoreCase) ||
            Search.Text.Trim() is { Length: > 0 } query && Ui.Tr("物件皮肤 经典 maimai DX").Contains(query, StringComparison.OrdinalIgnoreCase);
        const int side = 170, bodyWidth = drawerWidth - side, inner = bodyWidth - 52;
        readonly Studio app;
        public double? RestoreScroll { get; init; }
        bool scrollRestored;
        public readonly DialogField Search;
        public readonly OsuScrollContainer Scroll = new() { RelativeSizeAxes = Axes.Both, Masking = true };
        readonly Container list = new() { RelativeSizeAxes = Axes.X };
        readonly List<Section> groups = [];
        readonly List<Action> updates = [];
        readonly OsuSpriteText empty;
        readonly Fill stripe;
        int highlighted = -1, pendingSection = -1;
        float contentHeight;
        public float SectionOffset(int index) => groups[index].Heading.Y;
        string? layoutQuery;
        public int CurrentSection => highlighted;

        sealed class Section(string name, QuietAction item, Container heading)
        {
            public readonly string Name = name;
            public readonly QuietAction Item = item;
            public readonly Container Heading = heading;
            public readonly List<(string Name, Drawable Row)> Entries = [];
        }

        public SettingsDrawer(Studio studio)
        {
            app = studio;
            var p = preferencesPalette;
            Width = drawerWidth;
            RelativeSizeAxes = Axes.Y;
            Masking = true;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = p.Background4 });
            Add(new Fill { Width = side, RelativeSizeAxes = Axes.Y, Colour = p.Background5 });
            Add(Glyph(FontAwesome.Solid.Cog, 29, 35, 21, accent));
            Add(UiText(app.T("设置", "Settings", "設定"), 52, 35, 23, bright, true));
            Add(stripe = Block(0, 82, 4, 36, accent));
            Add(new QuietAction(Ui.Tr("返回"), 7, -58, 156, 43, app.CloseSettings, FontAwesome.Solid.ArrowLeft, accent, 17)
            {
                Anchor = Anchor.BottomLeft
            });

            Add(new Fill { Position = new(side, 0), Width = bodyWidth, Height = 72, Colour = p.Background3 });
            Add(Glyph(FontAwesome.Solid.Search, side + 30, 36, 18, secondary));
            Add(Search = new DialogField
            {
                Position = new(side + 53, 14), Size = new(bodyWidth - 116, 44), PlaceholderText = Ui.Tr("搜索设置"),
                SelectAllOnFocus = false, CommitOnFocusLost = false, LengthLimit = 60,
                Cancel = () =>
                {
                    if (Search!.Text.Length > 0) Search.Text = "";
                    GetContainingFocusManager()?.ChangeFocus(null);
                }
            });
            Add(new QuietAction("", drawerWidth - 55, 15, 42, 42, app.CloseSettings, FontAwesome.Solid.Times, secondary));
            Add(new Container
            {
                RelativeSizeAxes = Axes.Both, Padding = new MarginPadding { Left = side, Top = 72 }, Child = Scroll
            });
            Scroll.Add(list);
            list.Add(empty = UiText(Ui.Tr("没有匹配的设置"), 25, 48, 18, secondary));
            Populate();
        }

        void SectionHeader(string title, IconUsage icon)
        {
            int index = groups.Count;
            var item = new QuietAction(title, 6, 80 + 51 * index, side - 12, 45, () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                Search.Text = "";
                pendingSection = index;
            }, icon, secondary, 17);
            Add(item);
            var heading = new Container { Width = bodyWidth, Height = 62 };
            heading.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = preferencesPalette.Background5 });
            heading.Add(new Fill { Width = bodyWidth, Height = 4, Colour = preferencesPalette.Background6 });
            heading.Add(Glyph(icon, 31, 33, 20, accent));
            heading.Add(UiText(title, 55, 33, 22, bright, true));
            list.Add(heading);
            groups.Add(new Section(title, item, heading));
        }

        void Entry(string label, Drawable child)
        {
            child.X = 20;
            list.Add(child);
            groups[^1].Entries.Add((label, child));
        }

        // osu.Framework 在滚动区完成第一次布局后订阅内容尺寸。构造阶段设置最终高度会丢失第一次通知。
        // 先排版，再等滚动范围与内容高度一致。连续点击只执行最后一次跳转。
        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            if (!Scroll.IsLoaded || Scroll.DrawHeight <= 0) return;
            string query = Search.Text.Trim();
            if (layoutQuery != query)
            {
                layoutQuery = query;
                Arrange(query);
                return;
            }
            // 末组比视口短时仍允许标题对齐顶部，窗口缩放后保留当前位置。
            float extent = query.Length == 0 ? Math.Max(contentHeight, groups[^1].Heading.Y + Scroll.DrawHeight) : contentHeight;
            if (list.Height != extent) list.Height = extent;
            if (!scrollRestored && RestoreScroll is { } position && Scroll.ScrollableExtent + Scroll.DrawHeight + 1 >= list.DrawHeight)
            {
                scrollRestored = true;
                Scroll.ScrollTo(Math.Min(Scroll.ScrollableExtent, position), false);
            }
            if (pendingSection < 0 || query.Length > 0 ||
                Scroll.ScrollableExtent + Scroll.DrawHeight + 1 < list.DrawHeight) return;
            Scroll.ScrollTo(Math.Min(Scroll.ScrollableExtent, SectionOffset(pendingSection)));
            pendingSection = -1;
        }

        void Arrange(string query)
        {
            float y = 0;
            foreach (var section in groups)
            {
                bool show = section.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                bool any = show || section.Entries.Any(row => row.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
                section.Heading.Alpha = any ? 1 : 0;
                section.Heading.Y = y;
                if (any) y += section.Heading.Height + 8;
                foreach (var (name, row) in section.Entries)
                {
                    bool visible = show || name.Contains(query, StringComparison.OrdinalIgnoreCase);
                    row.Alpha = visible ? 1 : 0;
                    row.Y = y;
                    if (visible) y += row.Height;
                }
                if (any) y += 15;
            }
            empty.Alpha = y == 0 ? 1 : 0;
            contentHeight = y + 12;
            Scroll.ScrollTo(0, false);
        }

        protected override void Update()
        {
            base.Update();
            foreach (var refresh in updates) refresh();
            int current = groups.FindLastIndex(g => g.Heading.Alpha > 0 && g.Heading.Y <= Scroll.Current + 25);
            if (Search.Text == "" && Scroll.Current > 0 && Scroll.Current + Scroll.DrawHeight >= list.Height - 4)
                current = groups.FindLastIndex(g => g.Heading.Alpha > 0);
            if (current == highlighted) return;
            highlighted = current;
            for (int i = 0; i < groups.Count; i++)
            {
                var item = groups[i].Item;
                item.Active = i == current;
                item.Title.FadeColour(i == current ? preferencesPalette.Highlight1 : preferencesPalette.Light3, 170, Easing.OutQuint);
                item.Symbol?.FadeColour(i == current ? preferencesPalette.Highlight1 : preferencesPalette.Light3, 170, Easing.OutQuint);
            }
            stripe.FadeTo(current < 0 ? 0 : 1, 120).MoveToY(84 + 51 * Math.Max(0, current), 270, Easing.OutQuint);
        }

        void Apply(Action work)
        {
            app.Safe(work);
            app.saveAt = app.Clock.CurrentTime + 500;
        }

        void Check(string name, Func<bool> read, Action toggle)
        {
            var item = new SettingSwitch { Read = read };
            item.Set(name, read(), 0, 0, inner, 39, _ => Apply(toggle));
            Entry(name, item);
        }

        void Adjust(string name, Func<float> read, Action<float> write, float min = 0, float max = 100, float step = 1,
            float initial = 100, string suffix = "%", Func<bool>? enabled = null, Action? preview = null)
        {
            var row = new Container { Width = inner, Height = 68 };
            void Set(float n) => Apply(() => write(Math.Clamp(n, min, max)));
            if (preview != null)
                row.Add(new QuietAction(name, 0, 0, 226, 34, () => app.Safe(preview), FontAwesome.Solid.Play, bright, 16));
            else
                row.Add(UiText(name, 0, 18, 17, bright, false, inner - 144));
            var reset = new QuietAction("", inner - 135, 2, 31, 31, () => Set(initial), FontAwesome.Solid.Undo, secondary);
            var value = new QuietAction("", inner - 98, 2, 98, 31,
                () => app.NumberDialog(name, read(), n => Set((float)n)), null, accent, 16, true) { Active = true };
            var bar = new SettingBar(min, max, step, read(), initial, Set) { Read = read, Width = inner, Y = 39 };
            row.AddRange([reset, value, bar]);
            float previous = float.NaN;
            void Sync()
            {
                bool canChange = enabled?.Invoke() ?? true;
                bar.Current.Disabled = !canChange;
                value.Enabled.Value = reset.Enabled.Value = canChange;
                value.Alpha = canChange ? 1 : .35f;
                float next = read();
                if (next == previous) return;
                previous = next;
                value.Title.Text = Number(Math.Round(next, 2)) + suffix;
                reset.Alpha = Math.Abs(next - initial) < .0001 ? 0 : 1;
            }
            updates.Add(Sync);
            Sync();
            Entry(name, row);
        }

        void Command(string title, IconUsage icon, Action action, Func<string>? state = null)
        {
            var row = new QuietAction(title, 0, 0, inner, 43, () => Apply(action), icon, bright);
            if (state != null)
            {
                var value = UiText(state(), inner - 15, 21, 16, accent, false, 182);
                value.Origin = Anchor.CentreRight;
                row.Add(value);
                updates.Add(() => value.Text = state());
            }
            else row.Add(Glyph(FontAwesome.Solid.ChevronRight, inner - 20, 21, 13, secondary));
            Entry(title, row);
        }

        void Populate()
        {
            var c = app.cfg;
            SectionHeader(app.T("编辑器", "Editor", "エディター"), FontAwesome.Solid.PencilAlt);
            Check(Ui.Tr("时间轴刻度"), () => c.Ticks, () => c.Ticks = !c.Ticks);
            Check(Ui.Tr("时间控制点"), () => c.Timing, () => c.Timing = !c.Timing);
            Check(Ui.Tr("休息区间"), () => c.Breaks, () => c.Breaks = !c.Breaks);
            Check(Ui.Tr("放置时自动定位"), () => c.AutoSeek, () => c.AutoSeek = !c.AutoSeek);
            Check(Ui.Tr("时间轴跟随 Simai 文字"), () => c.FollowSimai, () => c.FollowSimai = !c.FollowSimai);
            Check(Ui.Tr("调整 BPM 时移动已有物件"), () => c.Adjust, () => c.Adjust = !c.Adjust);
            Adjust(Ui.Tr("波形透明度"), () => c.Wave * 100, v => c.Wave = v / 100, initial: 25);
            var monitor = new Container { Width = inner, Height = 51 };
            int labelWidth = c.Language == 1 ? 155 : c.Language == 2 ? 122 : 106;
            monitor.Add(UiText(Ui.Tr("性能监视器"), 0, 25, c.Language == 0 ? 17 : 15, secondary, true, labelWidth - 5));
            string[] levels = [Ui.Tr("关"), Ui.Tr("简洁"), Ui.Tr("详细")];
            for (int i = 0; i < levels.Length; i++)
            {
                int mode = i;
                float width = (inner - labelWidth - 4) / 3f;
                var option = new QuietAction(levels[i], labelWidth + i * (width + 2), 5, width, 40,
                    () => Apply(() => app.FrameStatistics.Value = (osu.Framework.Graphics.Performance.FrameStatisticsMode)mode),
                    colour: secondary, size: c.Language == 1 ? 14 : 16, centred: true);
                monitor.Add(option);
                updates.Add(() =>
                {
                    option.Active = c.PerformanceMonitor == mode;
                    option.Title.Colour = option.Active ? preferencesPalette.Highlight1 : preferencesPalette.Light1;
                });
            }
            Entry(Ui.Tr("性能监视器 帧率 帧时间 FPS 调试"), monitor);
            Command(Ui.Tr("全局播放 Offset"), FontAwesome.Solid.Clock, () => app.OffsetDialog(true), () => $"{c.GlobalOffset:+0;-0;0} ms");
            Command(Ui.Tr("拖动提示"), FontAwesome.Solid.Clock, () => c.DragTimecode = !c.DragTimecode,
                () => c.DragTimecode ? Ui.Tr("时间码") : Ui.Tr("拍数"));
            Command(Ui.Tr("语言"), FontAwesome.Solid.Globe, app.CycleLanguage,
                () => app.T("简体中文", "English", "日本語"));

            SectionHeader(Ui.Tr("圆盘与背景"), FontAwesome.Solid.Image);
            Check(Ui.Tr("显示背景图 BG"), () => app.PreviewEnabled(false), () => app.SetPreview(false, !app.PreviewEnabled(false)));
            Check(Ui.Tr("显示背景视频 PV"), () => app.PreviewEnabled(true), () => app.SetPreview(true, !app.PreviewEnabled(true)));
            Check(Ui.Tr("PV 铺满画面"), () => c.FillVideo, () => c.FillVideo = !c.FillVideo);
            Adjust(Ui.Tr("背景暗度"), () => c.Dim * 100, v => c.Dim = v / 100, initial: 25);
            Check(Ui.Tr("触摸区域"), () => c.Sensors, () => c.Sensors = !c.Sensors);
            Check(Ui.Tr("按键编号"), () => c.Numbers, () => c.Numbers = !c.Numbers);
            Adjust(Ui.Tr("圆盘大小"), () => c.Scale, v => c.Scale = v, .6f, 1.05f, .01f, 1, "×");
            Command(Ui.Tr("圆盘节奏线"), FontAwesome.Solid.Circle, app.CycleBeatMode, () => app.BeatModeName);
            Adjust(Ui.Tr("节拍线亮度"), () => c.RingBrightness * 100, v => c.RingBrightness = v / 100, initial: 75);
            Adjust(Ui.Tr("节拍线粗细"), () => c.RingThickness, v => c.RingThickness = v, .5f, 6, .25f, 1.5f, " px");

            SectionHeader(Ui.Tr("物件与流速"), FontAwesome.Solid.Star);
            var skins = new Container { Width = inner, Height = 51 };
            skins.Add(UiText(Ui.Tr("物件皮肤"), 0, 25, 17, secondary, true));
            for (int i = 0; i < 2; i++)
            {
                bool dx = i == 1;
                float width = (inner - 96) / 2;
                var option = new QuietAction(dx ? "maimai DX" : Ui.Tr("经典"), 92 + i * (width + 4), 5, width, 40,
                    () => Apply(() => c.DxSkin = dx), colour: secondary, centred: true);
                skins.Add(option);
                updates.Add(() =>
                {
                    option.Active = c.DxSkin == dx;
                    option.Title.Colour = option.Active ? preferencesPalette.Highlight1 : preferencesPalette.Light1;
                });
            }
            Entry(Ui.Tr("物件皮肤 经典 maimai DX"), skins);
            Adjust(Ui.Tr("Tap / Slide 流速"), () => c.Speed, v => c.Speed = v, 1, 20, .25f, 7.5f, "");
            Adjust(Ui.Tr("Touch 流速"), () => c.TouchSpeed, v => c.TouchSpeed = v, 1, 20, .25f, 7.5f, "");
            Check(Ui.Tr("Hold 流速跟随 Tap"), () => c.HoldSpeed == 0, () => c.HoldSpeed = c.HoldSpeed == 0 ? c.Speed : 0);
            Adjust(Ui.Tr("Hold 流速"), () => c.HoldSpeed > 0 ? c.HoldSpeed : c.Speed, v => c.HoldSpeed = v, 1, 20, .25f, 7.5f, "", () => c.HoldSpeed > 0);
            Adjust(Ui.Tr("仅画面提前"), () => c.Offset, v => c.Offset = (int)v, -1000, 1000, 1, 0, " ms");
            Adjust(Ui.Tr("星星大小"), () => c.StarScale, v => c.StarScale = v, .5f, 2, .05f, 1, "×");
            Command(Ui.Tr("星星后置"), FontAwesome.Solid.Star, app.StarPreviewDialog);
            Check(Ui.Tr("星星旋转"), () => c.Spin, () => c.Spin = !c.Spin);
            Check(Ui.Tr("Slide 轨迹"), () => c.Paths, () => c.Paths = !c.Paths);
            Check(Ui.Tr("EACH 连线"), () => c.Each, () => c.Each = !c.Each);
            Command(Ui.Tr("恢复默认流速"), FontAwesome.Solid.Undo, () => { c.Speed = c.TouchSpeed = 7.5f; c.HoldSpeed = 0; });

            SectionHeader(app.T("音频", "Audio", "オーディオ"), FontAwesome.Solid.VolumeUp);
            Check(app.Caption(Ui.Tr("静音"), Cmd.Mute), () => c.Muted, app.ToggleMute);
            Adjust(Ui.Tr("总音量"), () => c.Master * 100, v => app.SetMaster(v / 100));
            Adjust(Ui.Tr("音乐"), () => (float)app.music.Value * 100, v => app.music.Value = v / 100, initial: 70);
            Adjust(Ui.Tr("音效总音量"), () => c.Sfx * 100, v => c.Sfx = v / 100, initial: 65);

            SectionHeader(Ui.Tr("分轨音量"), FontAwesome.Solid.SlidersH);
            Command(Ui.Tr("停止试听"), FontAwesome.Solid.Stop, app.StopSounds);
            Command(Ui.Tr("重置分轨"), FontAwesome.Solid.Undo, c.Volumes.Clear);
            foreach (var name in app.sounds.Keys)
                Adjust(name, () => c.Volumes.GetValueOrDefault(name, 1) * 100, v => c.Volumes[name] = v / 100, preview: () => app.Audition(name));

            SectionHeader(Ui.Tr("操作与快捷键"), FontAwesome.Solid.Keyboard);
#if !ANDROID
            Check(Ui.Tr("使用 osu! 光标"), () => c.OsuCursor, () => c.OsuCursor = !c.OsuCursor);
            Adjust(Ui.Tr("光标大小"), () => c.CursorSize * 100, v => c.CursorSize = v / 100, 40, 160, 5, 80, "%", () => c.OsuCursor);
#endif
            Check(Ui.Tr("滚轮反向移轴"), () => c.InvertWheel, () => c.InvertWheel = !c.InvertWheel);
            Adjust(Ui.Tr("重叠物件悬停延迟"), () => c.HoverDelay, v => c.HoverDelay = (int)v, 0, 2000, 10, 300, " ms");
            Command(Ui.Tr("编辑快捷键"), FontAwesome.Solid.Keyboard, app.ShortcutDialog, () => app.Shortcut(Cmd.Keys));

            SectionHeader(Ui.Tr("预览判定"), FontAwesome.Solid.Play);
            Check(Ui.Tr("编排中显示渲染特效（含 SV）"), () => c.ComposeEffects, () => c.ComposeEffects = !c.ComposeEffects);
            Check(Ui.Tr("演出页显示两侧统计"), () => c.DesignStats, () => c.DesignStats = !c.DesignStats);
            Check(Ui.Tr("判定信息"), () => c.ShowJudgeInfo, () => c.ShowJudgeInfo = !c.ShowJudgeInfo);
            Check(Ui.Tr("连击信息"), () => c.ShowComboInfo, () => c.ShowComboInfo = !c.ShowComboInfo);
            Check(Ui.Tr("判定文字"), () => c.ShowJudgeText, () => c.ShowJudgeText = !c.ShowJudgeText);
            var modes = new Container { Width = inner, Height = 246 };
            modes.Add(UiText(Ui.Tr("圆心显示"), 0, 21, 17, secondary, true));
            for (int i = 0; i < AlphaArgument.ComboChoices.Count; i++)
            {
                var choice = AlphaArgument.ComboChoices[i];
                var mode = ComboMode(choice.Key);
                var button = new QuietAction(Ui.Tr(choice.Label), i % 2 * (inner / 2), 43 + i / 2 * 40, inner / 2 - 4, 37,
                    () => Apply(() => c.ComboDisplay = mode), colour: secondary, centred: true);
                modes.Add(button);
                updates.Add(() =>
                {
                    button.Active = c.ComboDisplay == mode;
                    button.Title.Colour = button.Active ? preferencesPalette.Highlight1 : preferencesPalette.Light1;
                });
            }
            Entry(Ui.Tr("圆心显示 连击 分数 经典 DX 达成率 倒扣"), modes);
            Check(Ui.Tr("物件引导线"), () => c.NoteGuides, () => c.NoteGuides = !c.NoteGuides);
            Check(Ui.Tr("Hit 打击特效"), () => c.Markers, () => c.Markers = !c.Markers);
            Check(Ui.Tr("烟花"), () => c.Effects, () => c.Effects = !c.Effects);

            muriSection = groups.Count;
            SectionHeader(Ui.Tr("无理检测"), FontAwesome.Solid.ExclamationTriangle);
            var defaults = MuriOptions.Default;
            Adjust(Ui.Tr("手部半径"), () => c.Muri.HandRadiusPercent,
                v => c.Muri = c.Muri with { HandRadiusPercent = (int)MathF.Round(v) },
                MuriOptions.RadiusMin, MuriOptions.RadiusMax, MuriOptions.RadiusStep, defaults.HandRadiusPercent);
            Adjust(Ui.Tr("撞尾阈值"), () => c.Muri.TapOnSlideMs,
                v => c.Muri = c.Muri with { TapOnSlideMs = (int)MathF.Round(v) },
                MuriOptions.ThresholdMin, MuriOptions.ThresholdMax, MuriOptions.ThresholdStep, defaults.TapOnSlideMs, " ms");
            Command(Ui.Tr("恢复默认检测范围"), FontAwesome.Solid.Undo, () => c.Muri = defaults);
        }

        protected override bool OnMouseDown(MouseDownEvent e) => true;
        protected override bool OnScroll(ScrollEvent e)
        {
            // 内容区由 OsuScrollContainer 自己处理，分类栏和搜索栏上的滚轮也应滚动同一列表。
            pendingSection = -1;
            Scroll.ScrollBy(-e.ScrollDelta.Y * (e.IsPrecise ? 16 : 80));
            return true;
        }
    }
}
