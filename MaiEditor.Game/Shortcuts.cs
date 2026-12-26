#if !WEB
using osu.Framework.Input.Events;
#endif
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    enum Cmd
    {
        New, Open, Save, SaveAs, Recover, Text, Undo, Redo, RedoAlt, All, Cut, Copy, Paste, Duplicate, Delete,
        Mirror, Flip, Left45, Right45, MoveHere, EditSlide, Append, Split, NewBranch,
        Select, Tap, Hold, Slide, Touch, TouchHold, Break, Ex, Star, Firework, Mine, Hidden, HeadTap, Ghost, SpinStar, PathBreak, PathMine,
        Play, Previous, Next, Home, End, TapBpm, Mute, Preview, Window, Panels, Setup, Compose, Design, Timing,
        Lines, LoopStart, LoopEnd, LoopClear, Keys, Simai,
#if !ANDROID
        Chat, Annotate, PreviousChange, NextChange, ExportPackage,
#endif
    }
    static readonly string[] shortcutGroups = ["全部", "文件", "编辑", "物件工具", "物件修饰", "播放与视图"];

    sealed record Binding(Cmd Id, string NameKey, string Default)
    {
        public string Name => Ui.Tr(NameKey);
        public int Group => Id switch
        {
#if !ANDROID
            Cmd.ExportPackage => 1,
#endif
            _ when (int)Id < (int)Cmd.Undo => 1,
            _ when (int)Id < (int)Cmd.Select => 2,
            _ when (int)Id < (int)Cmd.Break => 3,
            _ when (int)Id < (int)Cmd.Play => 4,
            _ => 5
        };
    }
    static readonly Binding[] commands =
    [
        new(Cmd.New, "新建项目", "Ctrl+N"), new(Cmd.Open, "打开谱面", "Ctrl+O"),
        new(Cmd.Save, "保存", "Ctrl+S"), new(Cmd.SaveAs, "另存为", "Ctrl+Shift+S"),
        new(Cmd.Recover, "恢复副本", "Ctrl+R"), new(Cmd.Text, "Simai 文本", "Ctrl+T"),
        new(Cmd.Undo, "撤销", "Ctrl+Z"), new(Cmd.Redo, "重做", "Ctrl+Y"),
        new(Cmd.RedoAlt, "重做（备用）", "Ctrl+Shift+Z"), new(Cmd.All, "全选", "Ctrl+A"),
        new(Cmd.Cut, "剪切", "Ctrl+X"), new(Cmd.Copy, "复制", "Ctrl+C"),
        new(Cmd.Paste, "粘贴", "Ctrl+V"), new(Cmd.Duplicate, "原位复制", "Ctrl+D"),
        new(Cmd.Delete, "删除", "Delete"), new(Cmd.Mirror, "左右翻转", "Ctrl+M"),
        new(Cmd.Flip, "上下翻转", "Ctrl+Shift+M"), new(Cmd.Left45, "逆时针 45°", "Ctrl+Left"),
        new(Cmd.Right45, "顺时针 45°", "Ctrl+Right"), new(Cmd.MoveHere, "移动到当前时间", ""),
        new(Cmd.EditSlide, "编辑 Slide", "Ctrl+E"), new(Cmd.Append, "追加轨迹段", "Shift+A"),
        new(Cmd.Split, "拆分轨迹段", "Shift+S"), new(Cmd.NewBranch, "添加分支", "Shift+B"),
        new(Cmd.Select, "选择工具", "Number1"), new(Cmd.Tap, "Tap 工具", "Number2"),
        new(Cmd.Hold, "Hold 工具", "Number3"), new(Cmd.Slide, "Slide 工具", "Number4"),
        new(Cmd.Touch, "Touch 工具", "Number5"), new(Cmd.TouchHold, "Touch Hold 工具", "Number6"),
        new(Cmd.Break, "Break", "B"), new(Cmd.Ex, "EX", "X"), new(Cmd.Star, "Star", "S"),
        new(Cmd.Firework, "Firework", "F"), new(Cmd.Mine, "Mine", "M"),
        new(Cmd.Hidden, "隐藏 / 显示星头", "H"), new(Cmd.HeadTap, "星头改 Tap", "A"),
        new(Cmd.Ghost, "隐藏星头并显示引导星", "Shift+H"), new(Cmd.SpinStar, "旋转星头", "Shift+R"),
        new(Cmd.PathBreak, "滑轨 Break", "Alt+B"), new(Cmd.PathMine, "滑轨 Mine", "Alt+M"),
        new(Cmd.Play, "播放 / 暂停", "Space"), new(Cmd.Previous, "上一格", "Left"),
        new(Cmd.Next, "下一格", "Right"), new(Cmd.Home, "跳至开头", "Home"),
        new(Cmd.End, "跳至结尾", "End"), new(Cmd.TapBpm, "打拍", "T"),
        new(Cmd.Mute, "静音", "F10"), new(Cmd.Preview, "全屏试玩", "F5"),
        new(Cmd.Window, "窗口 / 全屏", "F11"), new(Cmd.Panels, "收起面板", "Tab"),
        new(Cmd.Setup, "项目信息", "F1"), new(Cmd.Compose, "编排", "F2"),
        new(Cmd.Design, "演出 Design", "F3"), new(Cmd.Timing, "对拍 Timing", "F4"),
        new(Cmd.Lines, "节奏线模式", ""),
        new(Cmd.LoopStart, "设置循环起点", ""), new(Cmd.LoopEnd, "设置循环终点", ""),
        new(Cmd.LoopClear, "清除循环", ""), new(Cmd.Keys, "快捷键设置", "Ctrl+K"),
        new(Cmd.Simai, "切换编辑模式", "F6"),
#if !ANDROID
        new(Cmd.Chat, "房间聊天（正文外）", "F8"), new(Cmd.Annotate, "添加批注", "Ctrl+Alt+M"),
        new(Cmd.PreviousChange, "上一处审阅", "PageUp"), new(Cmd.NextChange, "下一处审阅", "PageDown"),
        new(Cmd.ExportPackage, "导出谱面包", "Ctrl+Shift+E"),
#endif
    ];
    static readonly Dictionary<Cmd, char> flagCommands = new()
    {
        [Cmd.Break] = 'b', [Cmd.Ex] = 'x', [Cmd.Star] = '$', [Cmd.Firework] = 'f',
        [Cmd.Mine] = 'm', [Cmd.Hidden] = '!', [Cmd.HeadTap] = '@', [Cmd.Ghost] = '?'
    };
    static string KeyName(string chord) => chord.Replace("Number", "").Replace("Delete", "Del");
    static string KeyFor(Binding b, Dictionary<string, string> keys) => keys.GetValueOrDefault(b.Id.ToString()) ?? b.Default;
    string Shortcut(Cmd id) => KeyName(KeyFor(commands[(int)id], cfg.Shortcuts));
    string Caption(string titleText, Cmd id) => Shortcut(id) is { Length: > 0 } key ? titleText + "    " + key : titleText;
    static string Chord(KeyDownEvent e) => (e.ControlPressed ? "Ctrl+" : "") + (e.AltPressed ? "Alt+" : "") +
        (e.ShiftPressed ? "Shift+" : "") + e.Key;
    Cmd? MatchKey(string chord) => commands.FirstOrDefault(b => KeyFor(b, cfg.Shortcuts) == chord)?.Id;
    Key pressedTap;
#if !ANDROID
    Key compareKey;
#endif
    static Binding? Conflict(Dictionary<string, string> keys, Cmd id, string chord) =>
        chord == "" ? null : commands.FirstOrDefault(b => b.Id != id && KeyFor(b, keys) == chord);

    sealed class PlacementModifiers
    {
        public string Head = "";
        public string Path = "";
    }
    // 转换物件时沿用原件的标记，取消或完成后恢复用户原有的放置选项。
    readonly PlacementModifiers placementModifiers = new();
    PlacementModifiers conversionModifiers = new();
    PlacementModifiers ModifiersForPlacement => converting == null ? placementModifiers : conversionModifiers;
    static bool ToolSupports(int kind, char flag) => kind == 0 || Codec.SupportsFlag(kind >= 4, kind is 2 or 5, kind == 3, flag);
    string HeadFlagsFor(int kind) => new(ModifiersForPlacement.Head.Where(c => ToolSupports(kind, c)).ToArray());

    void ToggleModifier(char flag)
    {
        if (session != null)
        {
            if (Codec.SupportsFlag(session.Current, flag))
            {
                if (flag == '!') ToggleHead(session);
                else session.SetFlag(flag, !session.Current.Flags.Contains(flag));
            }
            else
                Msg(Ui.Tr("当前 Slide 不适用该修饰符"));
            return;
        }
        if (selected.Count == 0)
        {
            if (!ToolSupports(tool, flag))
            {
                Msg(Ui.Tr("请先选用适用的物件工具"));
                return;
            }
            string flags = ModifiersForPlacement.Head;
            if (flag == '!' && flags.Contains('?'))
                flags = flags.Replace("?", "");
            else if (flags.Contains(flag))
                flags = flags.Replace(flag.ToString(), "");
            else
            {
                if (flag is '$' or '@')
                    flags = flags.Replace("$", "").Replace("@", "");
                if (flag is '!' or '?')
                    flags = flags.Replace("?", "").Replace("!", "");
                flags += flag;
            }
            ModifiersForPlacement.Head = flags;
            return;
        }
        var valid = selected.Where(n => Codec.SupportsFlag(n, flag)).ToArray();
        if (valid.Length == 0)
        {
            Msg(Ui.Tr("选中物件不适用该修饰符"));
            return;
        }
        bool enable = valid.Any(n => flag == '!' ? !n.Hidden : !n.Flags.Contains(flag));
        int skipped = selected.Count - valid.Length;
        Transform(n => Codec.SetFlag(n, flag == '!' && n.Flags.Contains('?') ? '?' : flag, enable));
        if (skipped > 0)
            Msg(Ui.F($"已保留 {skipped} 个不适用的物件"));
    }

    void TogglePathFlag(bool mine)
    {
        if (session != null)
        {
            if (mine) session.SetMine(!session.Path.Mine);
            else session.SetBreak(!session.Path.Break);
            return;
        }
        if (selected.Count == 0 && tool is 0 or 3)
        {
            string mark = mine ? "m" : "b";
            var mods = ModifiersForPlacement;
            mods.Path = mods.Path.Contains(mark) ? mods.Path.Replace(mark, "") : mods.Path + mark;
            Msg(Ui.F($"新滑轨 {(mine ? "Mine" : "Break")} 已{(mods.Path.Contains(mark) ? Ui.Tr("开启") : Ui.Tr("关"))}"));
            return;
        }
        if (!selected.Any(n => n.Slides.Count > 0))
        {
            Msg(Ui.Tr("请先选择 Slide 物件或工具，进入编辑模式可单独修改分支"));
            return;
        }
        bool enable = selected.SelectMany(n => n.Slides).Any(s => !(mine ? s.Mine : s.Break));
        Transform(n =>
        {
            for (int b = 0; b < n.Slides.Count; b++)
                n = n with { Raw = Codec.SetPathFlag(n, b, mine ? 'm' : 'b', enable) };
            return n.Raw;
        });
    }
    void ToggleSpinningStar()
    {
        static string Switch(string value, bool enable)
        {
            string plain = value.Replace("$", "").Replace("@", "");
            return enable ? plain + "$$" : plain;
        }
        if (session is { } edit)
        {
            var n = edit.Current;
            edit.SetHeadFlags(Switch(n.Flags, !n.Flags.Contains("$$")));
        }
        else if (selected.Count > 0)
        {
            bool enable = selected.Any(n => Codec.SupportsFlag(n, '$') && !n.Flags.Contains("$$"));
            Transform(n => Codec.SupportsFlag(n, '$') ? AlphaNodes.HeadFlags(n.Raw, Switch(n.Flags, enable)) : n.Raw);
        }
        else if (ToolSupports(tool, '$'))
        {
            var mods = ModifiersForPlacement;
            mods.Head = Switch(mods.Head, !mods.Head.Contains("$$"));
        }
        else
            Msg(Ui.Tr("请先选用适用的物件工具"));
    }

    void RunCommand(Cmd cmd, KeyDownEvent? e = null)
    {
#if !WEB
        scriptFlush?.Invoke();
#endif
#if !ANDROID
        if (cmd == Cmd.ExportPackage && !full) { ExportPackageDialog(); return; }
#if !WEB
        if (cmd == Cmd.Chat && InRoom && !full) { ToggleChat(); return; }
#endif
        if (cmd == Cmd.Annotate && !full && session == null) { MarkSelection(); return; }
        if (Reviewing)
        {
            if (cmd == Cmd.Panels && e != null && !EditingGesture && !e.Repeat)
            {
                compareKey = e.Key;
                heldOriginal = true;
                return;
            }
            if (!full)
            {
#if WEB
                if (toy && cmd == Cmd.SaveAs) { ExportPackageDialog(); return; }
#endif
                if (cmd is Cmd.Save or Cmd.SaveAs) { SaveReviewDialog(); return; }
                if (cmd is Cmd.PreviousChange or Cmd.NextChange) { ReviewStep(cmd == Cmd.NextChange ? 1 : -1); return; }
                if (cmd == Cmd.Panels) return;
                if (!ReviewEditing && (cmd is >= Cmd.Select and <= Cmd.PathMine ||
                    cmd is Cmd.Cut or Cmd.Paste or Cmd.Duplicate or Cmd.MoveHere or Cmd.Delete or Cmd.Mirror or Cmd.Flip or
                    Cmd.Left45 or Cmd.Right45 or Cmd.EditSlide or Cmd.Undo or Cmd.Redo or Cmd.RedoAlt or Cmd.Text))
                {
                    Msg(ReviewReadOnly ? Ui.Tr("旁观者只能查看") : Ui.Tr("原稿为只读，切回新版后可编辑"));
                    return;
                }
            }
        }
#endif
        if (DesignCommand(cmd)) return;
        if (cmd is Cmd.PathBreak or Cmd.PathMine or Cmd.SpinStar)
        {
            if (!full && ComposeSurface)
            {
                if (cmd == Cmd.SpinStar) ToggleSpinningStar();
                else TogglePathFlag(cmd == Cmd.PathMine);
            }
            return;
        }
        if (flagCommands.TryGetValue(cmd, out char flag))
        {
            if (!full && ComposeSurface)
                ToggleModifier(flag);
            return;
        }
        if (session != null)
        {
            RunSlideCommand(cmd);
            return;
        }
        if (full && cmd is not (Cmd.Play or Cmd.Mute or Cmd.Preview or Cmd.Window or Cmd.Previous or Cmd.Next or Cmd.Home or Cmd.End))
            return;
        switch (cmd)
        {
            case Cmd.New: NewDoc(); break;
            case Cmd.Open: OpenDialog(); break;
            case Cmd.Save: case Cmd.SaveAs: SaveDialog(cmd == Cmd.SaveAs); break;
            case Cmd.Recover: Recover(); break;
            case Cmd.Undo: case Cmd.Redo: case Cmd.RedoAlt: UndoEdit(cmd != Cmd.Undo); break;
            case Cmd.All: selected.UnionWith(EditMap.Notes); break;
            case Cmd.Cut: case Cmd.Copy:
                if (selected.Count == 0) return;
                copied = selected.OrderBy(n => n.Position).ToList();
                if (cmd == Cmd.Cut) Transform(_ => "");
                else Msg(Ui.F($"已复制 {copied.Count} 个物件"));
                break;
            case Cmd.Paste: Paste(Snap(Time), copied); break;
            case Cmd.Duplicate: Duplicate(); break;
            case Cmd.MoveHere: Paste(Snap(Time), selected, true); break;
            case Cmd.Text: ShowEditor(); break;
            case Cmd.Mirror: case Cmd.Flip: case Cmd.Left45: case Cmd.Right45:
                int steps = cmd switch { Cmd.Left45 => -1, Cmd.Right45 => 1, Cmd.Flip => 4, _ => 0 };
                Transform(n => Edits.Transform(n.Raw, steps, cmd is Cmd.Mirror or Cmd.Flip));
                break;
            case Cmd.Delete: Transform(_ => ""); break;
            case Cmd.Play: activeNode = null; Toggle(); break;
            case Cmd.Home: Seek(0); break;
            case Cmd.End: Seek(Duration); break;
            case Cmd.Previous: Step(-1); break;
            case Cmd.Next: Step(1); break;
            case Cmd.Window: WindowModeToggle(); break;
            case Cmd.Mute: ToggleMute(); break;
            case Cmd.Preview: Preview(); break;
            case Cmd.Panels:
                if (leaving?.Kind == SwitchKind.Collapse) BeginEntry(UiTime, hiddenFraction);
                else if (page == 1 && !compact) SwitchDrawers(page, SwitchKind.Collapse);
                else compact = !compact;
                break;
            case Cmd.TapBpm:
                if (page == 2 && e != null)
                {
                    pressedTap = e.Key;
                    tapButton.Press(e);
                }
                else Tap();
                break;
            case Cmd.Setup: SwitchDrawers(0, SwitchKind.Shortcut); break;
            case Cmd.Compose: SwitchDrawers(1, SwitchKind.Shortcut); break;
            case Cmd.Design: SwitchDrawers(3, SwitchKind.Shortcut); break;
            case Cmd.Timing: SwitchDrawers(2, SwitchKind.Shortcut); break;
            case Cmd.Simai:
                SwitchEditorMode(TargetPage != simaiPage);
                break;
            case Cmd.Lines: CycleBeatMode(); break;
            case Cmd.LoopStart: loopA = Time; break;
            case Cmd.LoopEnd: loopB = Time; break;
            case Cmd.LoopClear: loopA = loopB = -1; break;
            case Cmd.Keys: ShortcutDialog(); break;
            case Cmd.EditSlide: case Cmd.Append: case Cmd.Split: case Cmd.NewBranch:
                if (focus is { Slides.Count: > 0 } slide && selected.Count == 1 && ComposeSurface)
                {
                    StartSlideEdit(slide, picked is { Branch: >= 0 } p && p.Note == slide ? p.Branch : 0);
                    if (cmd != Cmd.EditSlide && session != null) RunSlideCommand(cmd);
                }
                break;
            case >= Cmd.Select and <= Cmd.TouchHold:
                CloseExtensions();
                tool = (int)cmd - (int)Cmd.Select;
                selected.Clear();
                pending.Clear();
                ResetDrawing();
                break;
        }
    }
}
