using osu.Framework.Input.Events;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void ShortcutDialog()
    {
        var d = Popup(Ui.Tr("操作与快捷键"), 832, 768);
        var working = new Dictionary<string, string>(cfg.Shortcuts);
        int hover = cfg.HoverDelay;
        bool invert = cfg.InvertWheel;
        Binding? capture = null;
        var rows = new List<BindingRow>();
        var count = d.Caption("", 472, 107, 15);
        var find = d.Field("", 32, 86, 400, () => { }, Ui.Tr("搜索命令或组合键，如 Alt+B"));
        d.InitialFocus = find;
        var scroll = new OsuScrollContainer { Position = new(32, 197), Size = new(768, 416), Masking = true };
        var content = new Container { Width = 746 };
        scroll.Add(content);
        d.Card.Add(scroll);
        StudioButton hoverButton = null!;
        string DelayText() => hover == 0 ? Ui.Tr("悬停列表已关") : Ui.F($"悬停   {hover} ms");
        hoverButton = d.Button(DelayText(), 458, 628, 168, 34, () =>
            NumberDialog(Ui.Tr("重叠列表延时（0 关闭，最大 2000 ms）"), hover, value =>
            {
                hover = (int)Math.Round(Math.Clamp(value, 0, 2000));
                hoverButton.Set(DelayText(), 16, 168, false);
            }));
        d.Check(Ui.Tr("反向移轴"), 651, 624, 144, () => invert, next => invert = next);
        var tabs = new QuietAction[shortcutGroups.Length];
        int group = 0;
        static string Normalize(string text) => text.Replace(" ", "");
        void Refresh()
        {
            string query = Normalize(find.Text);
            int visible = 0;
            foreach (var row in rows)
            {
                var b = row.Command;
                string chord = KeyFor(b, working);
                string label = KeyName(chord);
                if (group != 0 && b.Group != group || !(Normalize(b.Name) + " " + label + " " + chord).Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    row.Alpha = 0;
                    continue;
                }
                row.Alpha = 1;
                row.Y = visible++ * BindingRow.Spacing;
                row.Display(label, chord != b.Default, capture == b);
            }
            content.Height = visible * BindingRow.Spacing;
            foreach (var tab in tabs) tab.Framed(tab == tabs[group] ? EditorTheme.Current : EditorTheme.Subtle);
            count.Text = visible == 0 ? Ui.Tr("没有匹配的命令") : Ui.F($"显示 {visible} 项    ·    点击按键录入，Esc 取消");
        }
        void StopCapture()
        {
            capture = null;
            d.Status.Text = "";
            Refresh();
        }
        void Assign(Binding b, string chord)
        {
            if (Conflict(working, b.Id, chord) is { } other)
            {
                d.Status.Text = Ui.F($"{KeyName(chord)} 已用于「{other.Name}」，请先解除绑定");
                return;
            }
            if (chord == b.Default)
                working.Remove(b.Id.ToString());
            else
                working[b.Id.ToString()] = chord;
            capture = null;
            d.Status.Text = Ui.Tr("已修改，点击保存后生效");
            Refresh();
        }
        void Begin(Binding b)
        {
            GetContainingFocusManager()?.ChangeFocus(null);
            capture = b;
            d.Status.Text = Ui.Tr("请按下新的快捷键");
            Refresh();
        }
        foreach (var b in commands)
        {
            var row = new BindingRow(b, () => d.Run(() => Begin(b)), value => d.Run(() => Assign(b, value)));
            rows.Add(row);
            content.Add(row);
        }
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            string name = i == 0 ? Ui.F($"全部  {commands.Length}") : Ui.Tr(shortcutGroups[i]);
            tabs[i] = new QuietAction(name, 32 + i * 129, 145, 121, 36, () => d.Run(() =>
            {
                group = index;
                StopCapture();
                scroll.ScrollToStart(false);
            }), centred: true);
            d.Card.Add(tabs[i]);
        }
        find.Current.BindValueChanged(_ => { StopCapture(); scroll.ScrollToStart(false); });
        find.Focused = () => { if (capture != null) StopCapture(); };
        void ResetAll()
        {
            working.Clear();
            hover = 300;
            invert = false;
            hoverButton.Set(DelayText(), 16, 168, false);
            StopCapture();
            d.Status.Text = Ui.Tr("已恢复默认，点击保存后生效");
        }
        d.Card.Add(Block(32, 618, 766, 1, line));
        d.Caption(Ui.Tr("操作偏好"), 344, 645, 15);
        d.Card.Add(new QuietAction(Ui.Tr("全部恢复默认"), 32, 626, 186, 38, () => d.Run(() =>
        {
            StopCapture();
            Confirm(Ui.Tr("恢复全部快捷键和操作偏好？"), Ui.Tr("重置按键、悬停延迟和移轴方向。点击保存后生效。"), Ui.Tr("恢复默认"), ResetAll);
        }), centred: true).Framed(EditorTheme.Delete));
        d.Scroll = by => scroll.ScrollBy(by * 108);
        d.Back = () => { if (capture == null) d.Close(); else StopCapture(); };
        d.Shortcut = e =>
        {
            if (capture == null)
            {
                if (e.Key == Key.PageDown) scroll.ScrollBy(368);
                if (e.Key == Key.PageUp) scroll.ScrollBy(-368);
                if (e.ControlPressed && e.Key == Key.F) d.Focus(find);
                return;
            }
            if (e.Repeat || e.Key is Key.ControlLeft or Key.ControlRight or Key.AltLeft or Key.AltRight
                or Key.ShiftLeft or Key.ShiftRight or Key.WinLeft or Key.WinRight or Key.Unknown)
                return;
            if (e.Key is Key.BackSpace or Key.Enter or Key.KeypadEnter || e.AltPressed && e.Key == Key.F4)
            {
                d.Status.Text = Ui.Tr("此键保留给绘制、确认或系统操作");
                return;
            }
            Assign(capture, Chord(e));
        };
        d.Button(Ui.Tr("取消"), 516, 698, 126, 44, d.Close);
        d.Button(Ui.Tr("保存"), 654, 698, 144, 44, () =>
        {
            if (capture != null)
            {
                d.Status.Text = Ui.Tr("请完成按键录入，或按 Esc 取消录入");
                return;
            }
            cfg.Shortcuts = working;
            cfg.HoverDelay = hover;
            cfg.InvertWheel = invert;
            RefreshMenuKeys();
            welcome?.RefreshKeys();
            Store();
            d.Close();
        }, true);
        Refresh();
    }

    sealed partial class BindingRow : Container
    {
        public const int Spacing = 46;
        public readonly Binding Command;
        readonly StudioButton key;
        readonly OsuSpriteText label;
        readonly Container actions;
        bool modified;

        public BindingRow(Binding command, Action capture, Action<string> assign)
        {
            Command = command;
            Size = new(746, Spacing);
            Add(label = UiText(command.Name, 6, 22, 18, max: 350));
            Add(key = new StudioButton { Position = new(375, 3), Size = new(252, 38), Action = capture });
            Add(actions = new Container
            {
                Position = new(639, 0), Size = new(107, 44),
                Children = [
                    new QuietAction("", 0, 1, 48, 42, () => assign(""), FontAwesome.Solid.Unlink, EditorTheme.Danger) { TooltipText = Ui.Tr("解除绑定") },
                    new QuietAction("", 56, 1, 48, 42, () => assign(command.Default), FontAwesome.Solid.Undo, cyan) { TooltipText = Ui.Tr("恢复默认") }
                ]
            });
        }

        public void Display(string text, bool changed, bool capture)
        {
            modified = changed || capture;
            label.Colour = Col(modified ? cyan : bright);
            key.Set(capture ? Ui.Tr("按下组合键…") : text == "" ? Ui.Tr("未绑定") : text, 16, 252, capture);
            key.BackgroundColour = Col(capture ? cyan : changed ? EditorTheme.Hover : EditorTheme.Button);
        }

        protected override bool OnHover(HoverEvent e) => false;

        protected override void Update()
        {
            base.Update();
            actions.Alpha = modified || IsHovered || key.IsHovered || actions.Children.Any(a => a.IsHovered) ? 1 : 0;
        }
    }
}
