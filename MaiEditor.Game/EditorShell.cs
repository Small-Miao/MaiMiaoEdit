// 对齐本地 Editor、TimelineArea 与 BottomBar 的布局尺寸。
#if !WEB
using osu.Framework.Graphics.UserInterface;
using osu.Game.Screens.Edit.Components;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.Components.Timelines.Summary;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Framework.Graphics.Shapes;
#endif
namespace MaiEditor;

public partial class Studio
{
    int timelineW => MotionMode ? W-12 : W - 155;
    int trackWidth => timelineW - trackGutter;
    float playheadX => trackGutter + trackWidth / 2f;
    int summaryW => W - 490
#if !ANDROID && !WEB
        - (InRoom ? chatWidth : 0)
#endif
        ;
#if !WEB
    readonly Container chrome = new() { RelativeSizeAxes = Axes.Both, Depth = -5 };
    readonly OsuSpriteText clockLabel = new() { Font = OsuFont.Torus.With(size: 23, fixedWidth: true), Position = new(15, 854) };
    readonly OsuSpriteText bpmLabel = new() { Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold, fixedWidth: true), Colour = Col(gold), Origin = Anchor.TopRight, Position = new(135, 879) };
    readonly OsuSpriteText percent = new() { Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold, fixedWidth: true), Colour = Col(cyan), Position = new(15, 879) };
    EditorMenuBar mainMenu = null!;
    readonly Dictionary<MenuItem, (string Name, Cmd Id)> menuKeys = [];
    void RefreshMenuKeys()
    {
        foreach (var (item, binding) in menuKeys)
            item.Text.Value = Caption(binding.Name, binding.Id);
    }
    readonly Container top = new() { Width = 416, Height = 40, Depth = -6 };
    void Shell()
    {
        stage.Add(chrome);
        stage.Add(top);
        Add(menuSamples);
        MenuItem Item(string label, Action act) => new(label, () => { if (!modal) Safe(act); });
        MenuItem Bound(string name, Cmd id)
        {
            var item = Item(Caption(name, id), () => RunCommand(id));
            menuKeys[item] = (name, id);
            return item;
        }
        mainMenu = new EditorMenuBar
        {
            RelativeSizeAxes = Axes.Both,
            MaxHeight = 600,
            Items = [
            new MenuItem(T("文件","File","ファイル")){Items=[
                Item("返回起始页",ReturnHome),Bound("新建项目",Cmd.New),Item("编辑模式向导", () => ModeWizard()),Bound("打开谱面",Cmd.Open),Bound("保存",Cmd.Save),
                Bound(OperatingSystem.IsAndroid() ? "导出 maidata.txt" : "另存为",Cmd.SaveAs),
                Bound("导出谱面包",Cmd.ExportPackage),
#if !ANDROID
                Item("检查更新", OpenUpdates),
#endif
                Item("打开标准示例", OpenExample), Item("打开 Alpha 示例", () => OpenExample(true)),
            ]},
            new MenuItem(T("编辑","Edit","編集")){Items=[
                Bound("撤销",Cmd.Undo),Bound("重做",Cmd.Redo),Bound("剪切",Cmd.Cut),Bound("复制",Cmd.Copy),
                Bound("粘贴",Cmd.Paste),Bound("原位复制",Cmd.Duplicate),Bound("全部选中",Cmd.All)]},
            new MenuItem(T("播放","Playback","再生")){Items=[
                Bound("循环起点",Cmd.LoopStart), Bound("循环终点",Cmd.LoopEnd), Bound("取消循环",Cmd.LoopClear),
#if !ANDROID
                Bound("窗口 / 全屏",Cmd.Window),
#endif
            ]},
            Item(T("设置","Settings","設定"),OpenSettings),
#if !ANDROID
            Item("协作", RoomPanel),
#endif
        ]
        };
        top.Add(mainMenu);
#if !ANDROID
        stage.Add(chatLauncher = new QuietAction("聊天", 0, 0, chatWidth, 50, () => Safe(ToggleChat),
            FontAwesome.Solid.Comments, roomPink, 17) { Alpha = 0, Depth = -8 });
#endif
        chrome.AddRange([
            new TimelineButton{Position=new(timelineW,40),Size=new(25,NoteTracks.Height/2),Icon=FontAwesome.Solid.SearchPlus,Action=()=>SetZoom(targetZoom/1.3)},
            new TimelineButton{Position=new(timelineW,40+NoteTracks.Height/2),Size=new(25,NoteTracks.Height/2),Icon=FontAwesome.Solid.SearchMinus,Action=()=>SetZoom(targetZoom*1.3)},
            new PlaybackControl{Position=new(1100,850),Size=new(220,50)},
            new TestGameplayButton{Position=new(1324,856),Size=new(108,38),Action=Preview},
            clockLabel,bpmLabel,percent
        ]);
    }
    void LayoutShell()
    {
        chrome[0].X = chrome[1].X = timelineW;
        chrome[0].Alpha = chrome[1].Alpha = MotionMode ? 0 : 1;
        chrome[2].Position = new(W - 340, H - 50);
        chrome[3].Position = new(W - 116, H - 44);
        clockLabel.Y = H - 46;
        percent.Y = bpmLabel.Y = H - 21;
        top.Width = menuEnd;
        waveClip.X = trackGutter;
        waveClip.Width = trackWidth;
    }
#endif
    void CustomSnap() => NumberDialog("吸附", divisor, v => divisor = Math.Clamp((int)v, 1, 192));
    void ShellFrame()
    {
#if !WEB
        chrome.Alpha = top.Alpha = full || session != null ? 0 : 1;
#endif
        if (full)
            return;
        if (session == null)
            Navigation();
        else
        {
            Box(0, 0, W, 40, EditorTheme.Menu);
            Label("MaiEditor    /    Slide", 16, 20, 16, cyan, true);
            Label(title + "    /    " + levels[doc.Level] + "   " + level + StreamSuffix, W / 2f, 20, 15, bright, false, true, 440);
            Label(session.Changed ? "●   草稿已修改" : "轨迹编辑模式", W - 154, 20, 15, session.Changed ? gold : muted, true);
        }
        if (!MotionMode)
        {
            Box(0, 40, timelineW, NoteTracks.Height, ink, .18f);
            Box(0, 40, timelineW, NoteTracks.RulerHeight, panel);
            Box(0, 40, trackGutter, NoteTracks.Height, EditorTheme.Base);
            // Web 画布按顺序绘制，先铺底再画轨道翻页控件。
            Box(timelineW, 40, 25, NoteTracks.Height, EditorTheme.Button);
            Box(timelineW + 25, 40, 130, NoteTracks.Height, EditorTheme.Heading);
            if (page == 3) DesignGrid();
            else for (int lane = 1; lane <= NoteTracks.Count; lane++)
            {
                float y = NoteTracks.Centre(lane);
                bool destination = drag == "track" && dropLane == lane && grabbed?.Zone != "C";
                bool hover = drag != "track" && NoteTracks.At(mouse.Y) == lane && mouse.X < timelineW;
                if (destination)
                {
                    Box(0, y - NoteTracks.LaneHeight / 2, timelineW, NoteTracks.LaneHeight, cyan, .18f);
                    Box(0, y - NoteTracks.LaneHeight / 2, trackGutter, NoteTracks.LaneHeight, cyan);
                }
                else if (hover || lane % 2 == 0)
                    Box(0, y - NoteTracks.LaneHeight / 2, timelineW, NoteTracks.LaneHeight, hover ? cyan : bright, hover ? .087f : .025f);
                Box(0, y - NoteTracks.LaneHeight / 2, timelineW, 1, muted, lane == 5 ? .36f : .14f);
                Label(lane.ToString(), 14, y, 12, destination ? ink : hover ? cyan : muted, true, true);
            }
            Box(trackGutter - 1, 40, 1, NoteTracks.Height, muted, .26f);
            if (session == null)
                Btn("1 / " + divisor, W - 112, 86, 99, () => divisor = snaps[(Array.IndexOf(snaps, divisor) + 1) % snaps.Length], false, 32, cyan, 18);
            else
                Label("1 / " + session.Divisor, W - 63, 103, 18, cyan, true, true);
            Label(T("节拍细分", "Beat snap", "拍子"), W - 63, 140, 13, muted, true, true);
            if (session is { } edit)
            {
                Box(0, H - 50, W, 50, EditorTheme.Base);
                Label(Stamp(edit.Current.Time), 16, H - 25, 21, bright, true);
                Label($"{60000 / edit.Beat:0.##} BPM", 171, H - 25, 16, gold, true);
                Label($"分支 {edit.Branch + 1}    /    第 {edit.Part + 1} 段     {edit.Section.From}{SlideDraft.Token(edit.Section)}", 316, H - 25, 16, cyan, true);
                Label($"等待 {edit.Path.Delay:0.##} ms    ·    滑动 {edit.Path.Duration:0.##} ms", W / 2f, H - 25, 16, bright, false, true, 352);
                Label(pending.Active ? "Enter 采用绘制    ·    Esc 放弃绘制" : splitting || connection != null ? "Esc 返回段落" :
                    "Enter 确认    ·    Esc 取消", W - 318, H - 25, 15, muted, true);
                return;
            }
            Hit(W - 115, 126, 110, 26, CustomSnap);
        }
#if !WEB
        clockLabel.Text = Stamp(Time);
        percent.Text = $"{Time / Duration:0.00%}";
        bpmLabel.Text = $"{EditMap.At(Time).Bpm:0.##} BPM";
#endif
        Box(0, H - 50, 150, 50, panel);
        Box(150, H - 50, summaryW, 50, ink);
        Box(150, H - 26, summaryW, 1, line);
        AlphaSummary();
        Box(W - 120, H - 50, 120, 50, ink);
        if (loopA >= 0 || loopB >= 0)
        {
            bool valid = loopA >= 0 && loopB > loopA;
            float At(double ms) => 150 + summaryW * (float)Math.Clamp(ms / Duration, 0, 1);
            void Flag(double ms, string name, float y)
            {
                if (ms < 0) return;
                float x = At(ms);
                float tag = Math.Clamp(x, 150, 150 + summaryW - 18);
                Box(Math.Min(x, 148 + summaryW), H - 50, 2, 50, valid ? cyan : gold);
                Box(tag, y, 18, 17, valid ? cyan : gold, 1, 4);
                Label(name, tag + 9, y + 8, 12, ink, true, true);
            }
            if (valid) Box(At(loopA), H - 50, At(loopB) - At(loopA), 50, cyan, .14f);
            Flag(loopA, "A", H - 50);
            Flag(loopB, "B", H - 17);
        }
        double duration = Duration;
        float tickWidth = 1 / stage.Scale.X;
        foreach (double t in timingChanges)
            if (t >= 0 && t <= duration)
                Box(150 + Math.Min(summaryW - tickWidth, (float)(summaryW * t / duration)), H - 48, tickWidth, 21, cyan);
        Box(150 + (float)(summaryW * Time / duration), H - 50, 2, 50, bright);
    }
}
