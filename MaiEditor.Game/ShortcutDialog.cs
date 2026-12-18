using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    void ShortcutDialog()
    {
        var d = Popup("操作与快捷键", 832, 768);
        var working = new Dictionary<string, string>(cfg.Shortcuts);
        int hover = cfg.HoverDelay;
        bool invert = cfg.InvertWheel;
        const int visible = 11;
        int offset = 0;
        Binding? capture = null;
        var rows = new List<(osu.Game.Graphics.Sprites.OsuSpriteText Label, StudioButton Key)>();
        var pageLabel = d.Caption("", 32, 642);
        d.Caption("点击按键并输入组合。Esc 取消，滚轮翻页。", 32, 101, 15);
        StudioButton hoverButton = null!, wheelButton = null!;
        string DelayText() => hover == 0 ? "悬停列表已关" : $"悬停   {hover} ms";
        hoverButton = d.Button(DelayText(), 458, 84, 168, 34, () =>
            NumberDialog("重叠列表延时（0 关闭，最大 2000 ms）", hover, value =>
            {
                hover = (int)Math.Round(Math.Clamp(value, 0, 2000));
                hoverButton.Set(DelayText(), 16, 168, false);
            }));
        string WheelText() => invert ? "滚轮移轴   反向" : "滚轮移轴   正向";
        wheelButton = d.Button(WheelText(), 636, 84, 162, 34, () =>
        {
            invert = !invert;
            wheelButton.Set(WheelText(), 16, 162, false);
        });
        string[] names = ["文件", "编辑", "物件工具", "Note 修饰符", "播放与视图"];
        Cmd[] first = [Cmd.New, Cmd.Undo, Cmd.Select, Cmd.Break, Cmd.Play];
        var tabs = new List<StudioButton>();
        void Refresh()
        {
            int tab = Array.FindLastIndex(first, id => (int)id <= offset);
            for (int i = 0; i < tabs.Count; i++)
            {
                tabs[i].Set(names[i], 16, 146, i == tab);
                tabs[i].BackgroundColour = Col(i == tab ? cyan : line);
            }
            for (int i = 0; i < visible; i++)
            {
                var b = commands[offset + i];
                var (label, key) = rows[i];
                string shortcut = KeyName(KeyFor(b, working));
                label.Text = b.Name;
                label.Colour = Col(b == capture ? cyan : bright);
                key.Set(b == capture ? "按下组合键…" : shortcut == "" ? "未绑定" : shortcut, 16, 224, b == capture);
                key.BackgroundColour = Col(b == capture ? cyan : shortcut == KeyName(b.Default) ? "394942" : "39635A");
            }
            pageLabel.Text = $"{offset + 1} – {offset + visible}   /   {commands.Length}";
        }
        void Page(int to)
        {
            capture = null;
            offset = Math.Clamp(to, 0, commands.Length - visible);
            d.Status.Text = "";
            Refresh();
        }
        void Assign(Binding b, string chord)
        {
            if (Conflict(working, b.Id, chord) is { } other)
            {
                d.Status.Text = $"{KeyName(chord)} 已用于「{other.Name}」，请先解除绑定";
                return;
            }
            if (chord == b.Default)
                working.Remove(b.Id.ToString());
            else
                working[b.Id.ToString()] = chord;
            capture = null;
            d.Status.Text = "已修改，点击保存后生效";
            Refresh();
        }
        for (int i = 0; i < names.Length; i++)
        {
            int index = (int)first[i];
            tabs.Add(d.Button(names[i], 32 + i * 155, 126, 146, 36, () => Page(index)));
        }
        for (int i = 0; i < visible; i++)
        {
            int row = i, y = 181 + i * 40;
            var label = d.Caption("", 36, y + 18, 17, bright);
            var key = d.Button("", 304, y, 224, 36, () =>
            {
                capture = commands[offset + row];
                d.Status.Text = "请按下新的快捷键";
                Refresh();
            });
            rows.Add((label, key));
            d.Button("解除", 540, y, 115, 36, () => Assign(commands[offset + row], ""));
            d.Button("恢复默认", 666, y, 132, 36, () =>
            {
                var b = commands[offset + row];
                Assign(b, b.Default);
            });
        }
        d.Button("上一页", 304, 626, 106, 35, () => Page(offset - visible));
        d.Button("下一页", 422, 626, 106, 35, () => Page(offset + visible));
        d.Button("全部恢复默认", 540, 626, 258, 35, () =>
        {
            working.Clear();
            hover = 300;
            invert = false;
            wheelButton.Set(WheelText(), 16, 162, false);
            hoverButton.Set(DelayText(), 16, 168, false);
            Page(offset);
            d.Status.Text = "已恢复默认，点击保存后生效";
        });
        d.Scroll = by => Page(offset + by * 3);
        d.Back = () => { if (capture == null) d.Close(); else Page(offset); };
        d.Shortcut = e =>
        {
            if (e.Repeat || capture == null || e.Key is Key.ControlLeft or Key.ControlRight or Key.AltLeft or Key.AltRight
                or Key.ShiftLeft or Key.ShiftRight or Key.WinLeft or Key.WinRight or Key.Unknown)
                return;
            if (e.Key is Key.BackSpace or Key.Enter or Key.KeypadEnter || e.AltPressed && e.Key == Key.F4)
            {
                d.Status.Text = "此键保留给绘制、确认或系统操作";
                return;
            }
            Assign(capture, Chord(e));
        };
        d.Button("取消", 516, 698, 126, 44, d.Close);
        d.Button("保存", 654, 698, 144, 44, () =>
        {
            if (capture != null)
            {
                d.Status.Text = "请完成按键录入，或按 Esc 取消录入";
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
}
