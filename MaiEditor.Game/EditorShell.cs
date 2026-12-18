// 对齐本地 Editor、TimelineArea 与 BottomBar 的布局尺寸。
using osu.Framework.Graphics.UserInterface;
using osu.Game.Screens.Edit.Components;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.Components.Timelines.Summary;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Framework.Graphics.Shapes;
namespace MaiEditor;

public partial class Studio
{
    int timelineW => W - 155;
    int trackWidth => timelineW - NoteTracks.Gutter;
    float playheadX => NoteTracks.Gutter + trackWidth / 2f;
    int summaryW => W - 490;
    readonly Container chrome = new() { RelativeSizeAxes = Axes.Both, Depth = -5 };
    readonly OsuSpriteText clockLabel = new() { Font = OsuFont.Torus.With(size: 23, fixedWidth: true), Position = new(15, 854) };
    readonly OsuSpriteText bpmLabel = new() { Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold, fixedWidth: true), Colour = Col("FFD966"), Origin = Anchor.TopRight, Position = new(135, 879) };
    readonly OsuSpriteText percent = new() { Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold, fixedWidth: true), Colour = Col("8C66FF"), Position = new(15, 879) };
    EditorMenuBar mainMenu = null!;
    readonly Container top = new() { RelativeSizeAxes = Axes.X, Height = 40, Depth = -6 };
    void Shell()
    {
        stage.Add(chrome);
        stage.Add(top);
        Add(menuSamples);
        MenuItem Item(string label, Action act) => new(label, () => { if (!modal) Safe(act); });
        mainMenu = new EditorMenuBar
        {
            RelativeSizeAxes = Axes.Both,
            MaxHeight = 600,
            Items = [
            new MenuItem(T("文件","File","ファイル")){Items=[
                Item("返回起始页",ReturnHome),Item("新建    Ctrl+N",NewDoc),Item("打开谱面    Ctrl+O",()=>OpenDialog()),Item("载入音乐",()=>OpenDialog(1)),
                Item("保存    Ctrl+S",()=>SaveDialog(false)),Item(OperatingSystem.IsAndroid() ? "导出 maidata.txt" : "另存为    Ctrl+Shift+S",()=>SaveDialog(true)),
                Item("切换难度",NextLevel),Item("恢复副本    Ctrl+R",Recover)]},
            new MenuItem(T("编辑","Edit","編集")){Items=[
                Item("撤销    Ctrl+Z",()=>{doc.Undo();Reload();}),Item("重做    Ctrl+Y",()=>{doc.Undo(true);Reload();}),
                Item("剪切    Ctrl+X",()=>{copied=selected.ToList();Transform(_=>"");}),Item("复制    Ctrl+C",()=>copied=selected.ToList()),
                Item("粘贴    Ctrl+V",()=>Paste(Snap(Time),copied)), Item("全部选中    Ctrl+A",()=>selected.UnionWith(chart.Notes)),
                Item("镜像    Ctrl+M",()=>Transform(n=>Edits.Transform(n.Raw,0,true))),Item("Simai    Ctrl+T",ShowEditor)]},
            new MenuItem(T("查看","View","表示")){Items=[
                Item("波形透明度",()=>NumberDialog("波形透明度 %",cfg.Wave*100,v=>cfg.Wave=(float)Math.Clamp(v/100,0,1))),
                Item("时间轴刻度",()=>cfg.Ticks=!cfg.Ticks),Item("时间控制点",()=>cfg.Timing=!cfg.Timing),
                Item("切换圆盘节奏线模式",CycleBeatMode),Item("触摸区域",()=>cfg.Sensors=!cfg.Sensors),
#if !ANDROID
                Item("窗口 / 全屏    F11",WindowModeToggle),
#endif
                Item("侧栏    Tab",()=>compact=!compact),Item("预览    F5",Preview)]},
            new MenuItem("Timing"){Items=[
                Item("分析 BPM",AnalyzeBpm),
                Item("谱面整体 Offset",()=>OffsetDialog(false)), Item("全局播放 Offset",()=>OffsetDialog(true)),
                Item("添加控制点",()=>Commit(Edits.Insert(body,chart,Time,"("+Number(Point.Bpm)+")",true))),
                Item("节拍器",()=>metro=!metro),Item("打拍    T",Tap),Item("循环起点",()=>loopA=Time),Item("循环终点",()=>loopB=Time),
                Item("取消循环",()=>loopA=loopB=-1),Item("自定义吸附",CustomSnap)]},
            Item(T("设置","Settings","設定"),()=>page=5),
            Item(T("更新日志","Changelog","更新履歴"),ShowChangelog)
        ]
        };
        tabs.Anchor = tabs.Origin = Anchor.BottomRight;
        tabs.X = -10;
        top.Add(mainMenu);
        top.Add(tabs);
        chrome.AddRange([
            new TimelineButton{Position=new(timelineW,40),Size=new(25,NoteTracks.Height/2),Icon=FontAwesome.Solid.SearchPlus,Action=()=>SetZoom(targetZoom/1.3)},
            new TimelineButton{Position=new(timelineW,40+NoteTracks.Height/2),Size=new(25,NoteTracks.Height/2),Icon=FontAwesome.Solid.SearchMinus,Action=()=>SetZoom(targetZoom*1.3)},
            new PlaybackControl{Position=new(1100,850),Size=new(220,50)},
            new TestGameplayButton{Position=new(1320,850),Size=new(120,50),Action=Preview},
            clockLabel,bpmLabel,percent
        ]);
    }
    void LayoutShell()
    {
        chrome[0].X = chrome[1].X = timelineW;
        chrome[2].Position = new(W - 340, H - 50);
        chrome[3].Position = new(W - 120, H - 50);
        clockLabel.Y = H - 46;
        percent.Y = bpmLabel.Y = H - 21;
        waveClip.Width = trackWidth;
    }
    void CustomSnap() => NumberDialog("吸附", divisor, v => divisor = Math.Clamp((int)v, 1, 192));
    void ShellFrame()
    {
        chrome.Alpha = top.Alpha = full ? 0 : 1;
        if (full)
            return;
        var display = title + (doc.Dirty ? "  *" : "") + "     /     " + levels[doc.Level] + "  " + level;
        Label(display, W / 2f, 20, 15, muted, false, true, 421);
        Box(0, 40, timelineW, NoteTracks.Height, panel, .34f);
        Box(0, 40, timelineW, NoteTracks.RulerHeight, panel);
        Box(0, 40, NoteTracks.Gutter, NoteTracks.Height, "28352F");
        for (int lane = 1; lane <= NoteTracks.Count; lane++)
        {
            float y = NoteTracks.Centre(lane);
            bool hover = NoteTracks.At(mouse.Y) == lane && mouse.X < timelineW;
            if (hover || lane % 2 == 0)
                Box(0, y - NoteTracks.LaneHeight / 2, timelineW, NoteTracks.LaneHeight, hover ? cyan : bright, hover ? .087f : .025f);
            Box(0, y - NoteTracks.LaneHeight / 2, timelineW, 1, muted, lane == 5 ? .36f : .14f);
            Label(lane.ToString(), 14, y, 12, hover ? cyan : muted, true, true);
        }
        Box(NoteTracks.Gutter - 1, 40, 1, NoteTracks.Height, muted, .26f);
        Box(timelineW, 40, 25, NoteTracks.Height, "444F4B");
        Box(timelineW + 25, 40, 130, NoteTracks.Height, "2E3834");
        Btn("1 / " + divisor, W - 112, 86, 99, () => divisor = snaps[(Array.IndexOf(snaps, divisor) + 1) % snaps.Length], false, 32, cyan, 18);
        Label(T("节拍细分", "Beat snap", "拍子"), W - 63, 140, 13, muted, true, true);
        Hit(W - 115, 126, 110, 26, CustomSnap);
        clockLabel.Text = Stamp(Time);
        percent.Text = $"{Time / Duration:0.00%}";
        bpmLabel.Text = $"{chart.At(Time).Bpm:0.##} BPM";
        Box(0, H - 50, 150, 50, panel);
        Box(150, H - 50, summaryW, 50, ink);
        Box(150, H - 26, summaryW, 1, "45534D");
        foreach (double t in timingChanges)
            if (t >= 0 && t <= Duration)
                Box(150 + (float)(summaryW * t / Duration), H - 44, 2, 38, pink);
        Box(150 + (float)(summaryW * Time / Duration), H - 50, 2, 50, bright);
    }
}
