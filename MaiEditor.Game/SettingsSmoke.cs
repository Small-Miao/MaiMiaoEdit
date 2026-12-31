#if !ANDROID
using osu.Framework.Input.Handlers.Mouse;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    void SettingsSmoke()
    {
        var w = new WindowChecks(this, "settings");
        var mice = Host.AvailableInputHandlers.OfType<MouseHandler>().ToArray();
        bool Absolute() => mice.Length > 0 && mice.All(m => !m.UseRelativeMode.Value);
        bool TipAligned() => menuPointer != null &&
            (menuPointer.ToScreenSpace(Vector2.Zero) - GetContainingInputManager()!.CurrentState.Mouse.Position).Length < .1f;
        w.Do(() =>
        {
            var inputs = Host.AvailableInputHandlers.Select(h => h.GetType()).ToArray();
            w.Check(inputs.All(t => t.Namespace != "osu.Framework.Input.Handlers.Tablet") &&
                !typeof(osu.Framework.Platform.GameHost).Assembly.GetReferencedAssemblies()
                    .Any(a => a.Name?.StartsWith("OpenTabletDriver", StringComparison.OrdinalIgnoreCase) == true),
                "框架未注册数位板驱动，也未引用其程序集");
            w.Check(inputs.Any(t => t.Name == "KeyboardHandler") && inputs.Any(t => t.Name == "TouchHandler") &&
                mice.Length > 0, "Windows 键盘、鼠标和触摸输入仍可用");
        });
        w.Do(() => w.Check(Absolute(), "启动时沿用 Windows 指针位置，覆盖旧配置的相对模式"));
        cfg.Master = cfg.Sfx = 0;
        cfg.Ticks = true;
        cfg.Speed = 7.5f;
        cfg.Wave = .25f;
        w.Do(() => StartDocument(new Document(Document.Demo), null, 1));
        w.Do(() => w.Click(new(314, 21)), 450);
        w.Until("设置侧栏打开", () => settingsDrawer is { IsLoaded: true, X: >= -.1f });
        w.Do(() => w.Move(new(129, 433)));
        w.Until("osu! 光标尖端对齐鼠标", () => menuPointer is { Alpha: 1 } &&
            (menuPointer.Position - new Vector2(129, 433)).Length < .1 && Host.Window!.CursorState.HasFlag(osu.Framework.Platform.CursorState.Hidden));
        w.Until("隐藏系统指针后仍沿用绝对坐标", () => Absolute() && TipAligned());
        w.Shot("general");
        w.Do(() => w.MouseState(MouseButton.Left, true));
        w.Until("按下光标高亮", () => menuPointer!.Pressing && menuPointer.Highlight.Alpha > .4f);
        w.Until("按下动画没有改变指针落点", TipAligned);
        w.Shot("cursor");
        w.Do(() => w.MouseState(MouseButton.Left, false));
        w.Until("松开光标高亮消退", () => !menuPointer!.Pressing && menuPointer.Highlight.Alpha < .05f);
        string skinDocument = "";
        Texture? classic = null;
        double scrolled = 0;
        w.Do(() =>
        {
            w.Check(settingsDrawer!.Scroll.ScrollableExtent > 1500, "第一次打开前已计算滚动范围");
            w.Click(new(70, 204));
        });
        w.Do(() =>
        {
            scrolled = settingsDrawer!.Scroll.Current;
            w.Check(scrolled > 880 && settingsDrawer.ShowSpeed, $"直接点击物件与流速，当前偏移 {scrolled:0}");
            skinDocument = doc.Text;
            classic = Skin("tap");
            w.Check(!cfg.DxSkin, "经典皮肤为默认值");
            w.Click(new(507, 163));
        }, 760);
        w.Until("切换到 maimai DX 并刷新预览", () => cfg.DxSkin && settings?.Preview.VisibleObjects > 0 &&
            Skin("tap") != classic && Skin("tap").Width == classic!.Width);
        w.Shot("skin-dx");
        w.Do(() =>
        {
            string json = System.Text.Json.JsonSerializer.Serialize(cfg);
            w.Check(System.Text.Json.JsonSerializer.Deserialize<Settings>(json)?.DxSkin == true &&
                System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")?.DxSkin == false, "重启保留 DX，旧配置仍为经典");
            w.Click(new(338, 163));
        });
        w.Until("回切经典", () => !cfg.DxSkin);
        w.Do(() =>
        {
            w.Check(Skin("tap") == classic, "经典复用原图");
            w.Check(doc.Text == skinDocument, "切换皮肤不修改当前谱面");
        });
        w.Shot("skin-classic");
        w.Do(() => w.Wheel(new(365, 516), -3));
        w.Do(() =>
        {
            double pos = settingsDrawer!.Scroll.Current;
            w.Check(pos > scrolled + 10, $"滚动设置内容区 {scrolled:0} → {pos:0}");
            scrolled = pos;
            w.Wheel(new(51, 265), -3);
        }, 600);
        w.Do(() =>
        {
            w.Check(settingsDrawer!.Scroll.Current > scrolled + 10, $"左侧滚轮继续滚动 {scrolled:0} → {settingsDrawer.Scroll.Current:0}");
            w.Click(new(42, 101));
        }, 600);
        w.Until("点击编辑器分类返回顶部", () => settingsDrawer!.Scroll.Current < 1);
        w.Do(() =>
        {
            w.Drag(new(614, 162), new(614, 339));
        });
        w.Until("拖动滚动条能浏览内容", () => settingsDrawer!.Scroll.Current > 390);
        w.Do(() => w.Click(new(83, 304)));
        w.Until("分轨音量分类定位", () => settingsDrawer!.CurrentSection == 4);
        w.Do(() => { w.Click(new(52, 100)); w.Click(new(83, 355)); });
        w.Until("连续点选以最后一项为准", () => settingsDrawer!.CurrentSection == 5);
        w.Shot("shortcuts");
        w.Until("快捷键标题对齐顶部", () => Math.Abs(settingsDrawer!.Scroll.Current - settingsDrawer.SectionOffset(5)) < 1);
        w.Do(() => w.Drag(new(310, 231), new(523, 231)));
        w.Until("拖动滑杆放大光标", () => cfg.CursorSize > 1.20f);
        w.Until("放大光标只改变图像尺寸", () => Absolute() && TipAligned());
        w.Do(() => w.Click(new(471, 200)));
        w.Until("恢复光标默认大小", () => Math.Abs(cfg.CursorSize - .8f) < .001);
        w.Do(() => w.Click(new(244, 160)));
        w.Until("切回系统光标", () => menuPointer!.Alpha == 0 && !hidSystemCursor && Absolute());
        w.Do(() => w.Click(new(560, 160)));
        w.Until("重新启用 osu! 光标", () => menuPointer!.Alpha == 1 && hidSystemCursor && Absolute() && TipAligned());
        w.Do(() => w.Click(new(65, 152)));
        w.Until("圆盘与背景定位", () => settingsDrawer!.CurrentSection == 1 &&
            Math.Abs(settingsDrawer.Scroll.Current - settingsDrawer.SectionOffset(1)) < 1);
        w.Do(() => w.Click(new(70, 101)));
        w.Until("再次返回顶部", () => settingsDrawer!.Scroll.Current < 1);
        w.Do(() => w.Click(new(283, settingsDrawer!.SectionOffset(1) + 72 - 15 - 43 - 21)));
        w.Until("拖动提示切换为时间码", () => cfg.DragTimecode && DragDuration(750, 500) == "00:00.750");
        w.Do(() => w.Click(new(283, settingsDrawer!.SectionOffset(1) + 72 - 15 - 43 - 21)));
        w.Until("拖动提示切回拍数", () => !cfg.DragTimecode && DragDuration(750, 500) == "1.5 拍");
        w.Do(() => w.Click(new(566, 317)));
        w.Until("关闭点击 Simai 文字自动定位，保留放置定位设置", () => !cfg.FollowSimai && cfg.AutoSeek);
        w.Do(() =>
        {
            var json = System.Text.Json.JsonSerializer.Serialize(cfg);
            w.Check(System.Text.Json.JsonSerializer.Deserialize<Settings>(json)?.FollowSimai == false,
                "文字跟随开关可保存和恢复");
            w.Click(new(231, 317));
        });
        w.Until("重新启用点击 Simai 文字自动定位", () => cfg.FollowSimai);
        w.Do(() => w.Click(new(566, 161)));
        w.Do(() =>
        {
            w.Check(!cfg.Ticks, "右侧开关写回设置");
            w.Click(new(231, 161));
        });
        w.Do(() =>
        {
            w.Check(cfg.Ticks, "点击整行可切换");
            w.Click(new(320, 35));
        });
        w.Do(() =>
        {
            w.Check(settingsDrawer!.Search.HasFocus, "搜索框接收输入");
            settingsDrawer.Search.Text = "FPS";
        });
        w.Do(() => w.Click(new(438, 166)));
        w.Until("设置开启简洁帧统计", () => cfg.PerformanceMonitor == 1 &&
            FrameStatistics.Value == osu.Framework.Graphics.Performance.FrameStatisticsMode.Minimal);
        w.Do(() => w.Move(new(310, 225)));
        w.Shot("monitor-mini");
        w.Do(() => w.Click(new(534, 166)));
        w.Until("设置开启详细线程统计", () => cfg.PerformanceMonitor == 2 &&
            FrameStatistics.Value == osu.Framework.Graphics.Performance.FrameStatisticsMode.Full);
        w.Do(() => w.Move(new(310, 225)));
        w.Do(() => w.Check(cfg.PerformanceMonitor == 2, "持续采集详细帧统计"), 2200);
        w.Shot("monitor-full");
        w.Do(() =>
        {
            var json = System.Text.Json.JsonSerializer.Serialize(cfg);
            w.Check(System.Text.Json.JsonSerializer.Deserialize<Settings>(json)?.PerformanceMonitor == 2,
                "性能档位可保存和恢复");
            w.Click(new(342, 166));
        });
        w.Until("关闭帧统计后不再显示", () => cfg.PerformanceMonitor == 0 &&
            FrameStatistics.Value == osu.Framework.Graphics.Performance.FrameStatisticsMode.None);
        w.Do(() =>
        {
            w.Click(new(320, 35));
            settingsDrawer!.Search.Text = "流速";
            if (Playing) Toggle();
        });
        w.Until("搜索框获得焦点且主音轨暂停", () => settingsDrawer!.Search.HasFocus && !Playing);
        w.Do(() => w.Press(Key.Space));
        w.Do(() =>
        {
            w.Check(!Playing, "搜索期间按空格不触发播放");
            settingsDrawer!.Search.Text = "Tap / Slide 流速";
        });
        w.Until("右侧独立示例播放", () => settings?.Preview.VisibleObjects > 0);
        w.Shot("search");
        w.Do(() => w.Drag(new(354, 188), new(496, 188)));
        w.Do(() =>
        {
            w.Check(cfg.Speed > 9 && cfg.Speed * 4 == MathF.Round(cfg.Speed * 4), $"滑杆拖动按步长取值 {cfg.Speed}");
            w.Click(new(471, 160));
        });
        w.Do(() =>
        {
            w.Check(cfg.Speed == 7.5f, "按项还原默认流速");
            w.Click(new(540, 160));
        });
        w.Do(() =>
        {
            w.Check(modal, "点击数值可精确输入");
            ((DialogField)dialogs.Peek().InitialFocus!).Text = "8.25";
            dialogs.Peek().Submit!();
            w.Check(!modal && cfg.Speed == 8.25f, "精确值写回");
        });
        w.Do(() => w.Click(new(94, 255)), 260);
        w.Until("分类导航滚动到音频", () => settingsDrawer!.CurrentSection == 3 && settingsDrawer.Search.Text == "");
        w.Shot("sound");
        w.Do(() => w.Click(new(81, 409)));
        w.Until("预览判定定位", () => settingsDrawer!.CurrentSection == 6 &&
            Math.Abs(settingsDrawer.Scroll.Current - settingsDrawer.SectionOffset(6)) < 1);
        void ToggleJudgements()
        {
            // 依次切换编排效果、演出统计、判定信息、连击信息和判定文字。
            for (int i = 0; i < 5; i++) w.Click(new(260, 161 + 39 * i));
        }
        w.Do(ToggleJudgements);
        w.Until("独立开关编排效果、演出统计、判定信息、连击信息和文字", () =>
            !cfg.ComposeEffects && cfg.DesignStats && !cfg.ShowJudgeInfo && !cfg.ShowComboInfo && !cfg.ShowJudgeText);
        w.Do(() => { ToggleJudgements(); w.Click(new(460, 398)); });
        w.Until("选择预览圆心连击", () => cfg.ComposeEffects && !cfg.DesignStats && cfg.ShowJudgeInfo && cfg.ShowComboInfo &&
            cfg.ShowJudgeText && cfg.ComboDisplay == MajdataEdit.EditorComboIndicator.Combo);
        w.Shot("judgements");
        void ToggleEffects()
        {
            for (int i = 0; i < 3; i++) w.Click(new(256, 602 + 39 * i));
        }
        w.Do(ToggleEffects);
        w.Until("独立关闭引导线、Hit 与烟花", () => !cfg.NoteGuides && !cfg.Markers && !cfg.Effects && cfg.ShowJudgeText);
        w.Do(ToggleEffects);
        w.Until("恢复引导线、Hit 与烟花", () => cfg.NoteGuides && cfg.Markers && cfg.Effects);
        w.Do(() => w.Click(new(255, 398)));
        w.Until("关闭预览圆心读数", () => cfg.ComboDisplay == MajdataEdit.EditorComboIndicator.None);
        w.Do(() => w.Click(new(81, 459)));
        w.Until("无理检测分类独立预览", () => settingsDrawer!.ShowMuri && settings!.Detection.Shown == cfg.Muri &&
            settings.Preview.VisibleObjects == 0 && Math.Abs(settingsDrawer.Scroll.Current - settingsDrawer.SectionOffset(7)) < 1);
        w.Shot("muri-ranges");
        w.Do(() => w.Click(new(530, 160)));
        w.Do(() =>
        {
            ((DialogField)dialogs.Peek().InitialFocus!).Text = "157";
            dialogs.Peek().Submit!();
        });
        w.Until("手部半径按百分之十取整", () => settings!.Detection.Shown is { HandRadiusPercent: 160 } value && value.HandRadiusPx() == 48);
        w.Do(() => w.Click(new(530, 228)));
        w.Do(() =>
        {
            ((DialogField)dialogs.Peek().InitialFocus!).Text = "249";
            dialogs.Peek().Submit!();
        });
        w.Until("撞尾阈值按五毫秒取整", () => settings!.Detection.Shown is { TapOnSlideMs: 250 } value && value.EarlyMs() == 100);
        w.Shot("muri-custom");
        w.Do(() => w.Click(new(257, 299)));
        w.Until("一键恢复所有检测窗口", () => cfg.Muri == MuriOptions.Default && settings!.Detection.Shown == cfg.Muri);
        w.Do(() => w.Press(Key.Escape));
        w.Until("退出回到原编辑页", () => page == 1 && settingsDrawer == null);
        w.Do(() => { page = 3; OpenSettings(); });
        w.Do(() => w.Click(new(W - 140, 35)), 610);
        w.Until("从 Design 进入设置后原路返回", () => page == 3 && settingsDrawer == null);
        w.Shot("design");
        w.Do(() =>
        {
            w.Check(designShelf != null && !modal && panelSliders.Values.All(b => b.Alpha == 0) &&
                panelSwitches.All(b => b.Alpha == 0), "Design 只显示事件工具，预览开关统一留在设置");
            page = 2;
        });
        w.Shot("timing");
        w.Do(() =>
        {
            w.Check(MetronomeEnabled, "Timing 自动开启节拍器");
            Seek(1500);
            if (!Playing) Toggle();
        });
        w.Until("节拍器根据音轨时钟触发", () => metronomeTicks > 0);
        int count = 0;
        w.Do(() =>
        {
            page = 1;
            count = metronomeTicks;
        });
        w.Do(() =>
        {
            w.Check(!MetronomeEnabled && metronomeTicks == count, "离开 Timing 自动停止节拍器");
            if (Playing) Toggle();
            OffsetDialog(false);
        }, 950);
        w.Shot("offset");
        w.Do(() =>
        {
            w.InDialog(155, 332);
            w.Check(dialogs.Peek().Card.Children.OfType<SettingSwitch>().Single().Current.Value == false, "弹窗内可切换应用范围");
            dialogs.Peek().Close();
            w.Check(!doc.Dirty, "设置与取消弹窗不写入谱面");
        });
        w.Do(() => ShowHome(false, true));
        w.Do(() => w.Click(new(W - 248, H - 32)), 550);
        w.Until("起始页可查看 ViewX 来源和作者署名", () => dialogs.TryPeek(out var credits) &&
            credits.Card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>().Any(s => s.Text.ToString().Contains("minepig")) &&
            credits.Card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>().Any(s => s.Text.ToString().Contains("re-poem/MajdataViewX")));
        w.Until("致谢包含 Minimoon 与字体作者", () => dialogs.Peek().Card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>()
            .Any(s => s.Text.ToString().Contains("Minimoon  ·  Blazej Gradziel")));
        w.Shot("credits");
        w.Do(() => w.InDialog(566, 640));
        w.Until("完整声明来自随包文件", () => dialogs.Count == 2 && dialogs.Peek().Card.Children
            .OfType<osu.Game.Graphics.Containers.OsuScrollContainer>().Any(s => s.IsLoaded));
        w.Shot("notices-top");
        w.Do(() => w.Press(Key.End));
        w.Until("声明滚动至末尾", () => dialogs.Peek().Card.Children
            .OfType<osu.Game.Graphics.Containers.OsuScrollContainer>().Single().Current > 500);
        w.Shot("notices");
        w.Do(() => w.Press(Key.Escape));
        w.Until("从完整声明返回致谢", () => dialogs.Count == 1);
        w.Do(() => w.Press(Key.Escape));
        w.Until("关闭致谢保留起始页", () => !modal && welcome != null);
        w.Do(ShortcutDialog);
        DialogField FindCommand() => (DialogField)dialogs.Peek().InitialFocus!;
        osu.Game.Graphics.Containers.OsuScrollContainer Commands() => dialogs.Peek().Card.Children
            .OfType<osu.Game.Graphics.Containers.OsuScrollContainer>().Single();
        w.Until("快捷键搜索框获得焦点", () => modal && FindCommand().HasFocus);
        w.Do(() => FindCommand().Text = "ALT + B");
        w.Until("快捷键可按组合键过滤", () => Commands().ScrollableExtent == 0);
        w.Do(() => w.InDialog(512, 219));
        w.Until("点击组合键开始录入", () => dialogs.Peek().Status.Text.ToString().Contains("新的快捷键"));
        w.Do(() => w.Press(Key.B));
        w.Until("冲突提示保留原按键", () => dialogs.Peek().Status.Text.ToString().Contains("已用于"));
        w.Shot("key-conflict");
        w.Do(() => w.Press(Key.Escape));
        w.Until("Esc 仅取消录入", () => modal && dialogs.Peek().Status.Text.ToString() == "");
        w.Do(() => { FindCommand().Text = "滑轨"; });
        w.Until("按名称搜索快捷键", () => Commands().ScrollableExtent == 0);
        w.Do(() => FindCommand().Text = "");
        w.Until("清除搜索后可连续滚动", () => Commands().ScrollableExtent > 1200);
        w.Do(() => w.Wheel(new(W / 2, H / 2), -4));
        w.Until("快捷键列表滚动", () => Commands().Current > 50);
        w.Shot("key-list");
        w.Do(() => w.Press(Key.Escape));
        w.Until("退出不保存改动", () => !modal && Shortcut(Cmd.PathBreak) == "Alt+B");
        const string boundary = "&inote_5=(120){8}2-6[4:1],,,2,,E";
        w.Do(() => StartDocument(new Document(boundary), null, 4));
        w.Until("默认窗口不包含晚 250 ms 的按键", () => page == 4 && health?.Muri.Count == 0);
        w.Do(() =>
        {
            FilterFindings(FindingKind.Muri);
            cfg.Muri = cfg.Muri with { TapOnSlideMs = 250 };
        });
        w.Until("放宽阈值立即重算并保留无理筛选", () => findingFilter == FindingKind.Muri &&
            VisibleWarnings is [{ Kind: ChartWarning.SlideHeadTap }] && doc.Text == boundary && !doc.Dirty);
        w.Do(() => cfg.Muri = MuriOptions.Default);
        w.Until("恢复默认后清除过期警告", () => findingFilter == FindingKind.Muri && FindingCount == 0 && doc.Text == boundary);
        w.Run();
    }
}
#endif
