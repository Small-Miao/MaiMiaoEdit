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
            w.Wheel(new(365, 516), -3);
        }, 760);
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
        w.Until("圆盘与背景定位", () => settingsDrawer!.CurrentSection == 1 && settingsDrawer.Scroll.Current < 460);
        w.Do(() => w.Click(new(70, 101)));
        w.Until("再次返回顶部", () => settingsDrawer!.Scroll.Current < 1);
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
            settingsDrawer.Search.Text = "流速";
            w.Press(Key.Space);
            w.Check(!Playing, "搜索期间按空格不触发播放");
            settingsDrawer.Search.Text = "流速";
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
        w.Do(() => w.Press(Key.Escape));
        w.Until("退出回到原编辑页", () => page == 1 && settingsDrawer == null);
        w.Do(() => { page = 3; OpenSettings(); });
        w.Do(() => w.Click(new(W - 140, 35)), 610);
        w.Until("从 Design 进入设置后原路返回", () => page == 3 && settingsDrawer == null);
        w.Shot("design");
        w.Do(() =>
        {
            bool start = cfg.Sensors;
            w.Click(new(W - 212, 491 + extraY / 2));
            w.Check(cfg.Sensors != start, "预览面板使用同一个开关");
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
        w.Run();
    }
}
#endif
