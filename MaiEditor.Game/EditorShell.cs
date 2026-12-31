// 对齐本地 Editor、TimelineArea 与 BottomBar 的布局尺寸。
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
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
    const int snapTop = NoteTracks.MenuHeight, snapWidth = 112, snapHeight = 80;
    int SnapLeft => W - 119;
    int timelineW => W - 155;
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
    BeatDivisorControl snapControl = null!;
    PlaybackControl playbackControl = null!;
    TestGameplayButton gameplayButton = null!;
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
        BuildMenu();
#if !ANDROID
        stage.Add(chatLauncher = new QuietAction(Ui.Tr("聊天"), 0, 0, chatWidth, 50, () => Safe(ToggleChat),
            FontAwesome.Solid.Comments, roomPink, 17) { Alpha = 0, Depth = -8 });
#endif
        chrome.AddRange([
            new TimelineButton{Position=new(timelineW,40),Size=new(25,NoteTracks.Height/2),Icon=FontAwesome.Solid.SearchPlus,Action=()=>SetZoom(targetZoom/1.3)},
            new TimelineButton{Position=new(timelineW,40+NoteTracks.Height/2),Size=new(25,NoteTracks.Height/2),Icon=FontAwesome.Solid.SearchMinus,Action=()=>SetZoom(targetZoom*1.3)},
            playbackControl = new PlaybackControl{Position=new(1100,850),Size=new(220,50)},
            gameplayButton = new TestGameplayButton{Position=new(1324,856),Size=new(108,38),Action=Preview},
            clockLabel,bpmLabel,percent,
            snapControl = new BeatDivisorControl(beatDivisor, ChooseDivisor) { Position = new(SnapLeft, snapTop), Size = new(snapWidth, snapHeight) }
        ]);
    }
    void BuildMenu()
    {
        menuKeys.Clear();
        top.Clear();
        top.Width = menuEnd;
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
                Bound(Ui.Tr("新建项目"),Cmd.New),Item(Ui.Tr("编辑模式向导"), () => ModeWizard()),Bound(Ui.Tr("打开谱面"),Cmd.Open),Bound(Ui.Tr("保存"),Cmd.Save),
                Bound(OperatingSystem.IsAndroid() ? Ui.Tr("导出 maidata.txt") : Ui.Tr("另存为"),Cmd.SaveAs),
#if !ANDROID
                Bound(Ui.Tr("导出谱面包"),Cmd.ExportPackage),Item(Ui.Tr("导出预览视频"), ExportMovieDialog),Item(Ui.Tr("检查更新"), OpenUpdates),
#endif
            ]},
            new MenuItem(T("编辑","Edit","編集")){Items=[
                Bound(Ui.Tr("撤销"),Cmd.Undo),Bound(Ui.Tr("重做"),Cmd.Redo),Bound(Ui.Tr("剪切"),Cmd.Cut),Bound(Ui.Tr("复制"),Cmd.Copy),
                Bound(Ui.Tr("粘贴"),Cmd.Paste),Bound(Ui.Tr("原位复制"),Cmd.Duplicate),Bound(Ui.Tr("全部选中"),Cmd.All)]},
            new MenuItem(T("播放","Playback","再生")){Items=[
                Bound(Ui.Tr("循环起点"),Cmd.LoopStart), Bound(Ui.Tr("循环终点"),Cmd.LoopEnd), Bound(Ui.Tr("取消循环"),Cmd.LoopClear),
#if !ANDROID
                Bound(Ui.Tr("窗口 / 全屏"),Cmd.Window),
#endif
            ]},
            Item(T("设置","Settings","設定"),OpenSettings),
#if !ANDROID
            Item(Ui.Tr("协作"), RoomPanel),
#endif
        ]
        };
        top.Add(mainMenu);
        top.Add(new QuietAction("", 0, 0, 114, 40, () => Safe(ReturnHome))
        {
            Depth = -1,
            TooltipText = Ui.Tr("返回起始页")
        });
    }

    void LayoutShell()
    {
        snapControl.X = SnapLeft;
        chrome[0].X = chrome[1].X = timelineW;
        chrome[2].Position = new(W - 340, H - 50);
        chrome[3].Position = new(W - 116, H - 44);
        clockLabel.Y = H - 46;
        percent.Y = bpmLabel.Y = H - 21;
        top.Width = menuEnd;
        waveClip.X = trackGutter;
        waveClip.Width = trackWidth;
    }
#endif
    int? previewDivisor;
    readonly BindableBeatDivisor beatDivisor = new(4);
    int divisor { get => beatDivisor.Value; set => beatDivisor.SetArbitraryDivisor(value); }

    void CustomSnap() => NumberDialog(T("自定义分拍", "Custom subdivision", "カスタム分割"), divisor, v =>
    {
        if (v != Math.Truncate(v) || !beatDivisor.SetArbitraryDivisor((int)v))
            throw new FormatException(Ui.Tr("分拍必须是 1 到 192 之间的整数"));
    });

    void ChooseDivisor()
    {
        if (modal || full || session != null || welcome != null || popup != null) return;
        var options = snaps.Select(value => new Option((value == divisor ? "●   " : "     ") + "1/" + value,
            () => divisor = value, $"{EditMap.At(Time).Beat / value:0.##} ms", () => previewDivisor = value));
        ShowPopup(T("节拍细分", "Beat snap", "拍の分割"), options.Append(new(Ui.Tr("自定义…"), CustomSnap, "1 – 192")),
            new(W - 440, snapTop), pause: false);
    }

    void StepSnap(int direction, bool group)
    {
        if (group) beatDivisor.CycleDivisorType(direction);
        else if (direction > 0) beatDivisor.SelectNext();
        else beatDivisor.SelectPrevious();
    }

#if WEB
    void DragBeatSnap(float x) => divisor = beatDivisor.Nearest((x - SnapLeft - 5) / (snapWidth - 10));
#endif

    int lastSnapValue;
    double snapStarted;
    float snapFrom;
    BeatDivisorPresetCollection? lastSnapGroup;

    // Web 的 Canvas 以及只读的 Slide 和悬停预览都复用原版的刻度映射与选档规则。
    void BeatSnapSelector()
    {
#if !WEB
        snapControl.Alpha = previewDivisor == null ? 1 : 0;
        if (session == null && previewDivisor == null) return;
#endif
        int value = session?.Divisor ?? previewDivisor ?? divisor;
        var group = beatDivisor.Group;
        if (!group.Presets.Contains(value))
        {
            if (BeatDivisorPresetCollection.COMMON.Presets.Contains(value)) group = BeatDivisorPresetCollection.COMMON;
            else if (BeatDivisorPresetCollection.TRIPLETS.Presets.Contains(value)) group = BeatDivisorPresetCollection.TRIPLETS;
            else group = lastSnapGroup?.Type == BeatDivisorType.Custom && lastSnapGroup.Presets[^1] == value
                ? lastSnapGroup : BeatDivisorPresetCollection.Custom(value);
        }
        float left = SnapLeft, centre = left + snapWidth / 2f, tickY = snapTop + 20;
        Box(left, snapTop, snapWidth, 40, EditorTheme.Input);
        Box(left, snapTop + 40, snapWidth, 40, EditorTheme.Elevated);
        float Position(int part) => left + 5 + (snapWidth - 10) * BindableBeatDivisor.GetMappedPosition(part);
        if (group != lastSnapGroup)
        {
            lastSnapValue = value;
            lastSnapGroup = group;
            snapStarted = double.NegativeInfinity;
        }
        float t = 1 - MathF.Pow(1 - UiProgress(snapStarted, 100), 5);
        float marker = t >= 1 ? Position(lastSnapValue) : snapFrom + (Position(lastSnapValue) - snapFrom) * t;
        if (lastSnapValue != value)
        {
            snapFrom = marker;
            snapStarted = UiTime;
            lastSnapValue = value;
        }
        var presets = (int[])group.Presets;
        int largest = presets[^1];
        for (int i = 0; i <= largest; i++)
        {
            int part = BeatStyle.GetDivisorForBeatIndex(i, largest, presets);
            bool solid = part * (largest - i) == largest;
            if (!solid && value % part != 0) continue;
            float x = left + 5 + (snapWidth - 10f) * i / largest, opacity = solid ? 1 : .2f;
            var style = BeatStyle.ForDivisor(part);
            float radius = 2 * style.Width, span = 9 * style.Height - radius;
            Box(x - radius, tickY - span, radius * 2, span * 2, style.Colour, opacity);
            Dot(x, tickY - span, radius, style.Colour, opacity);
            Dot(x, tickY + span, radius, style.Colour, opacity);
        }
        for (int i = 0; i < 7; i++)
            Box(marker - .5f - i * .58f, snapTop + 33 + i, 1 + i * 1.16f, 1.1f, drag == "beat-snap" ? EditorTheme.Button : EditorTheme.Elevated);

        void Row(int y, string label, bool type)
        {
            Label(label, centre, y, type ? 14 : 20, type ? bright : "DDFFFF", false, true, 72);
#if WEB
            if (session != null) return;
            if (!type) Hit(left + 20, y - 10, 72, 20, ChooseDivisor);
            void Arrow(int sign)
            {
                float x = centre + 46 * sign;
                bool hover = Over(x - 10, y - 10, 20, 20);
                if (hover) Box(x - 10, y - 10, 20, 20, bright, .13f, 6);
                string colour = hover ? bright : "94D1BD";
                Line(new(x - sign * 2, y - 4), new(x + sign * 2.5f, y + 1.2f), 2.2f, colour);
                Line(new(x - sign * 2, y + 6), new(x + sign * 2.5f, y + .8f), 2.2f, colour);
                Hit(x - 10, y - 10, 20, 20, () => StepSnap(sign, type));
            }
            Arrow(-1);
            Arrow(1);
#endif
        }
        Row(snapTop + 50, "1/" + value, false);
        Row(snapTop + 70, group.Type switch { BeatDivisorType.Common => "common", BeatDivisorType.Triplets => "triplets", _ => "custom" }, true);
#if WEB
        if (session == null) Hit(left, snapTop, snapWidth, 40, () =>
        {
            drag = "beat-snap";
            DragBeatSnap(mouse.X);
        });
#endif
    }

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
            Label(session.Changed ? Ui.Tr("●   草稿已修改") : Ui.Tr("轨迹编辑模式"), W - 154, 20, 15, session.Changed ? gold : muted, true);
        }
        Box(0, 40, timelineW, NoteTracks.Height, ink, .18f);
        Box(0, 40, timelineW, NoteTracks.RulerHeight, panel);
        Box(0, 40, trackGutter, NoteTracks.Height, EditorTheme.Base);
        if (LayerWidth > 0 && layers.Solo is int solo && solo > 0)
            Box(trackGutter, NoteTracks.MenuHeight, trackWidth, NoteTracks.Height, LayerColour(solo), .16f);
        // Web 画布按顺序绘制，先铺底再画轨道翻页控件。
        Box(timelineW, 40, 25, NoteTracks.Height, EditorTheme.Button);
        Box(timelineW + 25, 40, 130, NoteTracks.Height, EditorTheme.Heading);
        if (page == 3) DesignGrid();
        else for (int lane = 1; lane <= NoteTracks.Count; lane++)
        {
            float y = NoteTracks.Centre(lane);
            bool destination = drag == "track" && dropLane == lane && grabbed?.Zone != "C";
            bool hover = drag != "track" && NoteTracks.At(mouse.Y) == lane && mouse.X >= LayerWidth && mouse.X < timelineW;
            if (destination)
            {
                Box(0, y - NoteTracks.LaneHeight / 2, timelineW, NoteTracks.LaneHeight, cyan, .18f);
                Box(0, y - NoteTracks.LaneHeight / 2, trackGutter, NoteTracks.LaneHeight, cyan);
            }
            else if (hover || lane % 2 == 0)
                Box(0, y - NoteTracks.LaneHeight / 2, timelineW, NoteTracks.LaneHeight, hover ? cyan : bright, hover ? .087f : .025f);
            Box(0, y - NoteTracks.LaneHeight / 2, timelineW, 1, muted, lane == 5 ? .36f : .14f);
            Label(lane.ToString(), LayerWidth + 14, y, 12, destination ? ink : hover ? cyan : muted, true, true);
        }
        Box(trackGutter - 1, 40, 1, NoteTracks.Height, muted, .26f);
        BeatSnapSelector();
        if (session is { } edit)
        {
            Box(0, H - 50, W, 50, EditorTheme.Base);
            Label(Stamp(edit.Current.Time), 16, H - 25, 21, bright, true);
            Label($"{60000 / edit.Beat:0.##} BPM", 171, H - 25, 16, gold, true);
            Label(Ui.F($"分支 {edit.Branch + 1}    /    第 {edit.Part + 1} 段     {edit.Section.From}{SlideDraft.Token(edit.Section)}"), 316, H - 25, 16, cyan, true);
            Label(Ui.F($"等待 {edit.Path.Delay:0.##} ms    ·    滑动 {edit.Path.Duration:0.##} ms"), W / 2f, H - 25, 16, bright, false, true, 352);
            Label(pending.Active ? Ui.Tr("Enter 采用绘制    ·    Esc 放弃绘制") : splitting || connection != null ? Ui.Tr("Esc 返回段落") :
                Ui.Tr("Enter 确认    ·    Esc 取消"), W - 318, H - 25, 15, muted, true);
            return;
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
