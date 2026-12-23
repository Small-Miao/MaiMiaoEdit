#if !ANDROID
using osuTK.Input;
using MajdataEdit;
using SixLabors.ImageSharp.PixelFormats;

namespace MaiEditor;

public partial class Studio
{
    void AlphaSmoke()
    {
        if (args.Contains("--motion-audit"))
        {
            var test = new WindowChecks(this,"motion");
            test.Do(() =>
            {
                StartDocument(new Document("&title=Motion\n&lv_5=10\n&inote_5=(120){4}1,2,3,4,5,6,7,8,1,2,3,4,E"),null,3);
                Seek(3000);
            });
            test.Do(() => test.Click(new(47,48)));
            test.Until("合成入口与异步反编译",()=>MotionMode && doc.IsProject && !doc.EditingLocked);
            test.Do(() => test.Drag(new(62,120),new(MotionX(3000),MotionTracks+16)));
            test.Until("拖入八流点列",()=>doc.ProjectLevel?.Instances.Length==1 && chart.Notes.Count(n=>n.VisualOnly)==8);
            test.Do(() => test.Click(new(196,125)));
            test.Until("同一源的第二个引用",()=>doc.ProjectLevel is {Instances.Length:2,Motions.Length:1});
            test.Do(() => test.Click(new(W-278,255)));
            test.Until("解除关联后保留两个实例",()=>doc.ProjectLevel is {Instances.Length:2,Motions.Length:2});
            test.Do(()=>test.Drag(new(MotionX(500),MotionBottom-16),new(MotionX(1000),MotionBottom-16)));
            test.Until("拖动关键帧仅影响独立副本",()=>doc.ProjectLevel is {} d &&
                d.Motions[1].Keys[1].Beat==-4 && d.Motions[0].Keys[1].Beat==-5);
            test.Do(()=>{messageUntil=0; test.Move(new(460,73));});
            test.Shot("composition");
            test.Do(()=>test.Click(new(188,MotionTop+20)));
            test.Until("源合成逐流展开",()=>insideSource);
            test.Shot("source");
            test.Do(() => test.Click(new(W-428,61)));
            test.Until("返回事件轨道",()=>!MotionMode);
            test.Do(()=>test.Press(Key.F6));
            test.Until("F6 打开 Alpha+ 源码",()=>simaiPane!=null && projectScript?.Text.Contains("@place")==true);
            test.Do(()=>test.Click(new(203,NoteTracks.Bottom+30)));
            test.Until("后台合流后显示只读标准谱",()=>StandardPreview && !doc.EditingLocked && !projectScript!.Text.Contains("@place"));
            test.Run();
            return;
        }
        if (args.Contains("--alpha-text"))
        {
            var textChecks = new WindowChecks(this, "alpha-text");
            SimaiInputSmoke(textChecks);
            textChecks.Run();
            return;
        }
        if (args.Contains("--alpha-effects"))
        {
            var filters = new WindowChecks(this, "alpha-effects");
            RenderAlphaFilters(filters);
            filters.Run();
            return;
        }
        if (args.Contains("--alpha-render"))
        {
            var renderChecks = new WindowChecks(this, "alpha-render");
            RenderAlphaNotes(renderChecks);
            renderChecks.Run();
            return;
        }
        if (args.Contains("--design-stress"))
        {
            DesignStressSmoke(args.FirstOrDefault(a => a.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)));
            return;
        }
        if (args.Contains("--design-input"))
        {
            var checks = new WindowChecks(this, "design-input");
            DesignInputSmoke(checks);
            checks.Run();
            return;
        }
        var w = new WindowChecks(this, "alpha");
        const string source = """
            &title=Alpha · Orbit
            &artist=MaiEditor
            &first=0
            &lv_5=14
            &inote_5=
            (120){4}
            <TEXT*("Simai Alpha",6,0.05,0.08,32,Allerta,0,Fade,0.3,77FFD9,TopLeft)>
            <JLINE*77FFD9><JUDGELINEEXPAND*(True,8:1,1)><COMBODISPLAY*(Combo)>
            @{4}XD3[4:3]/XA3[4:3],,4d,5d,6d,7d,
            <COLOR*slidestar=FFB449>1A3B5K7[2:3],A1-E5[2:1],1dh[4:1],C,1~[5-7[4:1]],
            <INVERT*(True,1)>4,5,6,<INVERT*(False)><ROTATE*(True,90)>1,2,3,4,E
            """;
        w.Do(() =>
        {
            StartDocument(new Document(source), null, 1);
            cfg.Sensors = true;
            w.Check(chart.Errors.Count == 0, string.Join(" ", chart.Errors.Select(x => x.Message)));
            Seek(730);
        });
        w.Until("副流、字幕、滤镜和判定线展开", () => onAlphaSurface && screen?.Text.Count == 1 &&
            display.Expansion == 22.5f && alphaDisc.Used > 15 && targets.Count > 0);
        w.Do(() =>
        {
            w.Check(CaptionImage("absent.ttf", "缺少字体", 28) == null, "字体缺失时使用内置字体");
#if WINDOWS
            string? root = alphaFolder;
            try
            {
                alphaFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var file = Directory.EnumerateFiles(alphaFolder, "*.ttf").OrderBy(p => !p.EndsWith("arial.ttf", StringComparison.OrdinalIgnoreCase))
                    .FirstOrDefault();
                if (file != null)
                {
                    var face = CaptionImage(Path.GetFileName(file), "Simai Alpha", 32);
                    w.Check(face is { Width: > 20, Height: > 0 } && ReferenceEquals(face, CaptionImage(Path.GetFileName(file), "Simai Alpha", 32)),
                        "本地 TTF 文件栅格化与纹理缓存");
                }
            }
            finally { alphaFolder = root; ReleaseCaptions(); }
#endif
        });
        w.Shot("compose");
        w.Do(() => { full = true; Seek(1130); });
        w.Until("测试预览跟随定位", () => full && Math.Abs(VisualTime - 1130) < 5);
        w.Shot("play");
        w.Do(() => Seek(2700));
        w.Until("反色滤镜", () => screen?.Value("Invert") == 1);
        w.Shot("invert");
        w.Do(() => Seek(4350));
        w.Until("旋转物件", () => alphaDisc.Rotation == -90 && screen?.Value("Invert") == 0);
        w.Do(() =>
        {
            var anchor = stage.ToLocalSpace(comboLayer.ToScreenSpace(Vector2.Zero));
            var edge = stage.ToLocalSpace(comboLayer.ToScreenSpace(new Vector2(50, 0)));
            w.Check((anchor - centre).Length < .1f && (edge - centre - new Vector2(50, 0)).Length < .1f &&
                comboLayer.Depth > alphaDisc.Sprites[alphaDisc.Used - 1].Depth, "转场时圆心固定朝上，物件显示在读数前方");
        });
        w.Shot("rotate");
        w.Do(() => { full = false; Seek(730); });
        w.Until("回拖旋转复位", () => alphaDisc.Rotation == 0 && screen?.Value("Invert") == 0 && targets.Count > 0);
        w.Do(() => page = 3);
        w.Until("Design 两侧常驻事件抽屉，进入时不写草稿", () => designShelf != null && !modal && alphaDesk == null);
        w.Do(() =>
        {
            var colors = designHits.Select(h => EventColour(h.Clip.Token)).Distinct().Count();
            w.Check(colors == designHits.Select(h => h.Clip.Token.Name).Distinct().Count(), "按事件类型自动分配稳定颜色");
        });
        w.Shot("design");
        w.Until("Design 事件轨隐藏音符", () => designHits.Any(h => h.Clip.Caption == "Simai Alpha") &&
            timelineHits.Count == 0 && timelineTails.Count == 0);
        string before = "";
        w.Do(() =>
        {
            before = doc.Text;
            var hit = designHits.First(h => h.Clip.Caption == "Simai Alpha");
            w.Drag(new(hit.Left + 15, hit.Y), new(hit.Left + 15 + Tx(500) - Tx(0), hit.Y));
        });
        w.Until("平移字幕保留时长和普通音符", () => chart.Alpha?.Captions.Single() is { time: .5, duration: 6 } &&
            chart.Notes[0].Time == 0 && !modal);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("一次撤销字幕平移", () => before == doc.Text);
        w.Do(() => Seek(5250));
        w.Do(() =>
        {
            var hit = designHits.First(h => h.Clip.Caption == "Simai Alpha");
            w.Drag(new(hit.Right - 3, hit.Y), new(hit.Right - 3 + Tx(0) - Tx(500), hit.Y));
        });
        w.Until("拖尾自动转换字幕拍长", () => chart.Alpha?.Captions.Single() is { time: 0, duration: 5.5f } &&
            body.Contains("\"Simai Alpha\",4:11,0.05,0.08"));
        w.Shot("caption");
        w.Do(() => { w.Press(Key.Z, true); Seek(730); });
        w.Until("一次撤销字幕时长", () => before == doc.Text);
        w.Do(() =>
        {
            var hit = designHits.First(h => h.Clip.Caption == "Simai Alpha");
            w.Click(new(hit.Left + 21, hit.Y));
        });
        w.Until("单击字幕在设计页打开属性", () => page == 3 && !modal && designShelf?.Raw.StartsWith("<TEXT*") == true);
        w.Shot("caption-edit");
        string chartSource = "";
        w.Do(() => chartSource = designShelf!.Raw);
        Vector2 XLabel() => new(W - 315, NoteTracks.Bottom + 451);
        w.Do(() => w.Click(new(W - 250, NoteTracks.Bottom + 270)));
        w.Until("字幕可以折叠内容分组", () => designShelf?.ContentFolded == true && doc.Text == before);
        w.Do(() => w.Click(new(W - 250, NoteTracks.Bottom + 270)));
        w.Until("展开恢复横纵坐标", () => designShelf?.ContentFolded == false);
        w.Do(() => w.Wheel(XLabel(), -3));
        w.Until("事件参数连续滚动", () => designShelf?.FieldScroll > 50);
        w.Shot("caption-colour");
        w.Do(() => w.Wheel(XLabel(), 5));
        w.Until("参数能滚回顶部", () => Math.Abs(designShelf!.FieldScroll) < .1);
        w.Do(() =>
        {
            w.Move(XLabel());
            w.MouseState(MouseButton.Left, true);
            w.Move(XLabel() + new Vector2(12, 0));
            w.Move(XLabel() + new Vector2(40, 0));
        });
        w.Until("横拖只改变预览", () => designShelf?.Scrubbing == true && designShelf.Raw != chartSource && doc.Text == before);
        w.Do(() => { w.Press(Key.Escape); w.MouseState(MouseButton.Left, false); });
        w.Until("取消横拖保留字幕原文和选中", () => designShelf?.Raw == chartSource && doc.Text == before);
        w.Do(() => w.Drag(XLabel(), XLabel() + new Vector2(40, 0)));
        w.Until("横拖坐标提交一次", () => body.Contains(",0.15,0.08,") && designShelf is { Scrubbing: false });
        w.Do(() => w.Press(Key.Z, true));
        w.Until("一次撤销坐标横拖", () => doc.Text == before && designShelf?.Raw == chartSource);
        w.Do(() =>
        {
            var label = captionHits.Single();
            var center = (label.Min + label.Max) / 2;
            w.Drag(center, center + new Vector2(.15f, .25f) * captionLayer.Size);
        });
        w.Until("画面拖动字幕联动横纵参数", () => designShelf?.Raw.Contains(",0.2,0.33,") == true && before != doc.Text);
        w.Shot("translated");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤回坐标", () => before == doc.Text);
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => { Seek(730); });
        w.Do(() =>
        {
            var label = captionHits.Single();
            var center = (label.Min + label.Max) / 2;
            w.Drag(center, center + new Vector2(.15f, .25f) * captionLayer.Size);
        });
        w.Until("直接拖动字幕提交单次编辑", () => body.Contains(",0.2,0.33,") && !modal);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤销直接拖动不影响字幕内容", () => before == doc.Text);
        w.Do(() => ShowAlpha(category: 2, effect: "INNERBRIGHTNESS"));
        w.Until("暗度使用数值", () => designShelf?.Raw == "<INNERBRIGHTNESS*(0.5,8:1)>");
        w.Do(() => w.Click(new(W - 31, NoteTracks.Bottom + 272)));
        w.Until("暗度步进", () => designShelf?.Raw == "<INNERBRIGHTNESS*(0.55,8:1)>");
        w.Do(() => w.Drag(new(W - 160, NoteTracks.Bottom + 361), new(W - 95, NoteTracks.Bottom + 361)));
        w.Until("暗度数值滑杆", () => designShelf is { CanApply: true } &&
            designShelf.Raw != "<INNERBRIGHTNESS*(0.55,8:1)>" && designShelf.Raw.StartsWith("<INNERBRIGHTNESS*(0."));
        w.Shot("brightness");
        w.Do(() => w.Click(new(W - 170, NoteTracks.Bottom + 413)));
        w.Until("内侧暗度独立恢复默认", () => designShelf?.Raw == "<INNERBRIGHTNESS*(Default,8:1)>");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => ShowAlpha(category: 3, effect: "MOVE"));
        w.Until("位移十字锚点", () => movePivot != null && designShelf != null);
        w.Do(() => w.Drag(movePivot!.Value.Anchor, movePivot.Value.Anchor + new Vector2(.1f, -.1f) * backgroundArea.Size));
        w.Until("向上拖动使位移 Y 变大", () => designShelf?.Raw.Contains(",0.2,0.2,") == true);
        w.Shot("move");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() =>
        {
            before = doc.Text;
            w.Click(new(36, NoteTracks.Bottom + 91));
        });
        w.Do(() =>
        {
            w.Click(new(125, NoteTracks.Bottom + 143));
        });
        w.Until("Design 中打开 Alpha", () => designShelf != null && !modal && page == 3 && before != doc.Text);
        w.Shot("library");
        w.Until("Design 仅保留效果工具", () => designShelf is { Raw: "<COLOR*00BBFF>", CanApply: true });
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("点击即添加后一次撤销", () => doc.Text == before);
        w.Do(() => ShowAlpha(category: 3, effect: "GLITCH"));
        w.Until("故障放入当前拍", () => designShelf?.Raw.StartsWith("<GLITCH*(True,") == true && !modal);
        string glitch = "";
        w.Do(() => { glitch = designShelf!.Raw; w.Click(new(W - 125, NoteTracks.Bottom + 303)); });
        w.Until("单击切换故障为关闭", () => designShelf?.Raw.StartsWith("<GLITCH*(False") == true && chart.Errors.Count == 0);
        w.Do(() => w.Click(new(W - 199, NoteTracks.Bottom + 272)));
        w.Until("恢复故障原有强度", () => designShelf?.Raw == glitch && body.Contains(glitch));
        w.Shot("mode");
        w.Do(() => { ClearEffects(); designOffset = 0; Seek(730); });
        w.Do(() =>
        {
            before = doc.Text;
            var firstHit = designHits.First(h => h.Clip.Token.Name == "TEXT");
            var secondHit = designHits.First(h => h.Clip.Token.Name == "INVERT");
            w.Click(new(firstHit.Left + 17, firstHit.Y));
            w.KeyState(Key.ShiftLeft, true);
            w.Click(new(secondHit.Left + 17, secondHit.Y));
            w.KeyState(Key.ShiftLeft, false);
        });
        w.Until("Shift 多选字幕与滤镜", () => designSelection.Count == 2 && !modal);
        w.Shot("selected");
        void RightClickCaption()
        {
            var caption = designHits.First(h => h.Clip.Token.Name == "TEXT");
            w.Click(new(caption.Left + 20, caption.Y), MouseButton.Right);
        }
        void MenuItem(string label)
        {
            int i = menuItems.FindIndex(item => item.Title == label && item.Run != null);
            if (i < 0 || popup == null) throw new InvalidOperationException("没有可用的菜单项 " + label);
            w.Click(new(popup.X + 65, popup.Y + menuTop + (i + .5f) * menuRow));
        }
        w.Do(RightClickCaption);
        w.Until("右键保留组选择", () => popup != null && designSelection.Count == 2 && doc.Text == before);
        w.Shot("context");
        w.Do(() => MenuItem("复制"));
        w.Until("菜单复制一组事件", () => popup == null && copiedEffects.Length == 2 && copiedMembers.Length == 3 &&
            copiedMembers.Any(t=>t.Name=="INVERT" && AlphaClip.State(t)==false) && doc.Text == before);
        w.Do(() => w.Click(new(Tx(1000), NoteTracks.Bottom - 7), MouseButton.Right));
        w.Until("空轨打开粘贴菜单", () => popup != null && menuItems[0].Title == "粘贴到此拍");
        w.Do(() => MenuItem("粘贴到此拍"));
        w.Until("右键粘贴跟随鼠标拍格", () => designSelection.Count == 2 && designSelection[0].Time == 1000 &&
            designSelection[1].Time == 3500 && chart.Alpha!.Captions.Count == 2 &&
            chart.Alpha.Tokens.Any(t=>t.Name=="INVERT" && t.Time==5000 && AlphaClip.State(t)==false));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("整组粘贴仅撤销一次", () => doc.Text == before);
        w.Do(() => { ClearEffects(); designOffset = 0; Seek(730); });
        w.Do(() =>
        {
            var a = designHits.First(h => h.Clip.Token.Name == "TEXT");
            var b = designHits.First(h => h.Clip.Token.Name == "INVERT");
            SetDesignSelection([a.Clip.Token, b.Clip.Token]);
        });
        w.Do(() =>
        {
            var h = designHits.First(x => x.Clip.Token.Name == "TEXT");
            w.Drag(new(h.Left + 20, h.Y), new(h.Left + 20 + Tx(500) - Tx(0), h.Y));
        });
        w.Until("多选等距移动", () => designSelection.Count == 2 && designSelection[0].Time == 500 && designSelection[1].Time == 3000);
        w.Do(RightClickCaption);
        w.Until("组移后右键", () => popup != null && designSelection.Count == 2);
        w.Do(() => MenuItem("删除"));
        w.Until("删除多选不动音符", () => designSelection.Count == 0 && chart.Alpha!.Captions.Count == 0 && chart.Notes[0].Time == 0);
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Z, true); });
        w.Until("两次撤销组删和组移", () => doc.Text == before);
        w.Do(RightClickCaption);
        w.Until("未选中时右键直接选中单个片段", () => popup != null && designSelection is [{ Name: "TEXT" }]);
        w.Do(() => MenuItem("复制一份"));
        w.Until("复制一份接在字幕末尾", () => designSelection is [{ Name: "TEXT", Time: 6000 }] && chart.Alpha!.Captions.Count == 2);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("复制一份可撤销", () => doc.Text == before);
        w.Do(RightClickCaption);
        w.Do(() => MenuItem("剪切"));
        w.Until("菜单剪切仅移除选中事件", () => copiedEffects is [{ Name: "TEXT" }] && chart.Alpha!.Captions.Count == 0);
        w.Do(() => w.Click(new(Tx(500), NoteTracks.Bottom - 7), MouseButton.Right));
        w.Do(() => MenuItem("粘贴到此拍"));
        w.Until("剪切后可异位粘贴", () => designSelection is [{ Name: "TEXT", Time: 500 }] && chart.Alpha!.Captions.Count == 1);
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Z, true); });
        w.Until("撤销剪切和粘贴", () => doc.Text == before && !modal);
        w.Do(() => w.Click(new(154, H - 42)));
        w.Until("Design 底部只按鼠标位置定位，不跳转事件表", () => page == 3 && alphaDesk == null &&
            Math.Abs(Time - 4 * Duration / summaryW) < 1 && doc.Text == before);
        w.Do(() => { page = 2; eventsTab = true; eventGroup = 0; eventQuery = ""; FilterEvents(); });
        w.Until("Timing 事件表列出同拍的多个事件", () => page == 2 && eventsTab && filteredEvents.Length > 1);
        w.Do(() => w.Click(new(108, 240 + extraY / 2)));
        w.Until("事件表可单独选择首个事件", () => eventPosition == chart.Alpha!.Tokens[0].Position);
        w.Shot("events");
        w.Do(() => w.Click(new(154, H - 42)));
        w.Until("重复点击概览不切换同拍事件", () => eventPosition == chart.Alpha!.Tokens[0].Position &&
            Math.Abs(Time - 4 * Duration / summaryW) < 1);
        w.Do(() => w.Click(new(108, 282 + extraY / 2)));
        w.Until("事件表仍可切换同拍事件", () => eventPosition == chart.Alpha!.Tokens[1].Position);
        w.Do(() => w.Click(new(108, 797 + extraY / 2)));
        w.Until("选择 SV 预览不改文档", () => alphaDesk is { CanApply: true, Raw: "<SV*2>" } && doc.Text == before);
        w.Shot("sv");
        w.Do(() => w.Click(new(W - 31, NoteTracks.Bottom + 272)));
        w.Until("精调参数", () => alphaDesk?.Raw == "<SV*2.1>");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("仅撤销预览参数", () => alphaDesk?.Raw == "<SV*2>" && doc.Text == before);
        w.Do(() => w.Drag(new(W - 90, NoteTracks.Bottom + 321), new(W - 60, NoteTracks.Bottom + 321)));
        w.Shot("slider");
        w.Until("滑杆写入参数", () => alphaDesk?.Raw != "<SV*2>" && alphaDesk?.CanApply == true);
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消草稿还原", () => alphaDesk == null && doc.Text == before && chart.Alpha!.Scroll.Count == 0);
        w.Do(() => w.Click(new(Tx(0) + 14, NoteTracks.MenuHeight + 8)));
        w.Until("同拍多指令事件列表", () => alphaDesk is { Browsing: true, CanApply: true });
        w.Shot("markers");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => { Seek(500); page = 1; cfg.RhythmLines = false; slideLength = length = "4:1"; });
        w.Do(() => w.Click(new(163, 145 + extraY / 2)), 340);
        w.Until("Compose 的扩展工具直接操作圆盘", () => page == 1 && extensionShelf != null && !modal && extensionTool == AlphaTool.DTap);
        void Tool(AlphaTool choice) => w.Click(new(102, NoteTracks.Bottom + 93 + (int)choice * 48));
        w.Do(() => Tool(AlphaTool.TouchSlide), 360);
        w.Until("选择 Touch Slide", () => extensionTool == AlphaTool.TouchSlide && !DrawingExtension);
        w.Shot("point");
        w.Do(() => w.Click(KeyAt(2, "B")));
        w.Until("点击圆盘放下起点", () => extensionPoints is [{ Sensor: "B2" }] && doc.Text == before);
        w.Do(() => w.Click(KeyAt(6, "B")));
        w.Until("点击圆盘生成轨迹", () => extensionPreview?.Raw == "B2-B6[4:1]" && doc.Text == before);
        w.Shot("points");
        void MoveGrip(bool start, double offset)
        {
            var n = extensionPreview!;
            var p = new Vector2(Tx(start ? n.Time + n.Slides[0].Delay : n.End), NoteTracks.Y(n));
            w.Drag(p, p + new Vector2(Tx(offset) - Tx(0), 0));
        }
        w.Do(() => MoveGrip(true, -250));
        w.Until("拖动启动点修改等待", () => extensionPreview?.Slides[0].Delay == 250 && doc.Text == before);
        w.Do(() => MoveGrip(false, 250));
        w.Until("拖动结尾改变时长", () => extensionPreview?.Slides[0].Duration == 750 && doc.Text == before);
        string written = "";
        w.Do(() => { written = extensionPreview!.Raw; w.Press(Key.Enter); });
        w.Until("完成后保留工具", () => !modal && extensionShelf != null && !DrawingExtension && body.Contains(written) &&
            focus?.Raw == written && chart.Errors.Count == 0);
        w.Do(() => ShowAlpha(note: focus), 380);
        w.Until("选中已放置的扩展轨迹", () => alphaDesk?.Raw == written && extensionShelf == null && modal);
        w.Do(() => w.Drag(KeyAt(6, "B"), KeyAt(8, "A")));
        w.Until("拖动 Touch Slide 终点实时改写", () => alphaDesk?.Raw == written.Replace("B6", "A8") && alphaDesk.CanApply);
        w.Shot("point-drag");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("单次撤销整段节点拖动", () => alphaDesk?.Raw == written && alphaDesk.CanApply);
        w.Do(() => w.Press(Key.Escape));
        w.Until("退出节点编辑", () => alphaDesk == null && !modal && focus?.Raw == written);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("一次撤销恢复原始文本", () => before == doc.Text);
        w.Do(OpenExtensions, 375);
        w.Do(() => { slideLength = "4:1"; Tool(AlphaTool.DTap); });
        w.Do(() => w.Click(OnDisc(Geometry.Axis(3, true))));
        w.Until("D 键单击落点", () => focus?.Raw == "3d");
        w.Do(() => w.Press(Key.Z, true));
        w.Do(() => Tool(AlphaTool.DHold));
        w.Do(() =>
        {
            var p = OnDisc(Geometry.Axis(7, true));
            w.Drag(p, p + new Vector2(Tx(750) - Tx(0), 0));
        });
        w.Until("D 长按横拖六格", () => focus is { DKey: true, Lane: 7, Hold: 750 } && chart.Errors.Count == 0);
        w.Do(() => w.Press(Key.Z, true));
        w.Do(() => Tool(AlphaTool.Code));
        w.Do(() => { w.Click(KeyAt(1)); w.Click(KeyAt(3, "B")); w.Click(KeyAt(7)); });
        w.Until("SlideCode 自动控制点", () => extensionPreview?.Raw == "1B3K7[4:1]" && doc.Text == before);
        w.Do(() => w.Click(KeyAt(7), MouseButton.Right));
        w.Until("右键完成一次", () => focus?.Raw == "1B3K7[4:1]" && !DrawingExtension && chart.Errors.Count == 0);
        w.Do(() => w.Press(Key.Z, true));
        w.Do(() => Tool(AlphaTool.Orbit));
        w.Do(() => { w.Click(KeyAt(1)); w.Click(centre); w.Click(KeyAt(5)); });
        w.Until("点选 P0 绕圆", () => extensionPreview?.Raw == "1P05[4:1]");
        w.Do(() => w.Press(Key.BackSpace));
        w.Until("撤点保留绕圆和起点", () => extensionPoints.Count == 2);
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消草稿无残留", () => extensionPreview == null && !DrawingExtension && doc.Text == before);
        w.Do(() => Tool(AlphaTool.Noise));
        w.Do(() => w.Drag(centre, centre + new Vector2(Tx(250) - Tx(0), 0)));
        w.Until("噪域时长吸附", () => focus is { Noise: true, Hold: 250 });
        w.Do(() => w.Press(Key.Z, true));
        w.Do(() => w.Press(Key.Escape));
        w.Until("返回标准物件", () => extensionShelf == null && doc.Text == before);
        TimelineGlyphSmoke(w);
        StreamSmoke(w, MenuItem);
        StreamScrollSmoke(w);
        StreamMarkerSmoke(w);
        DesignInputSmoke(w);
        PreviewHudSmoke(w);
        ComboDepthSmoke(w);
        w.Do(() => { StartDocument(new Document(Document.Demo), null, 1); });
        w.Until("切回普通谱面释放变换", () => !onAlphaSurface && alphaSurface.Alpha == 0 && screen == null);
        string mediaRoot = Path.GetFullPath("artifacts/qa-local/TestPV");
        if (File.Exists(Path.Combine(mediaRoot, "pv.mp4")) && File.Exists(Path.Combine(mediaRoot, "track.wav")))
        {
            w.Do(() =>
            {
                var media = new Document("&title=Media\n&inote_5=(120){4}<AUDIO*(True,track.wav)><PVOVERLAY*(True,bg.png)>1," +
                    "<PVOVERLAY*(True,pv.mp4,4:1)>2,3,<AUDIO*(False)><PVOVERLAY*(False,4:1)>4,E", Path.Combine(mediaRoot, "alpha-test.txt"));
                cfg.FillVideo = false;
                cfg.Background = cfg.VideoBackground = true;
                StartDocument(media, null, 3);
                Seek(250);
            });
            w.Until("载入附加音轨与本地图片", () => alphaAudio is { IsLoaded: true, IsRunning: false }
                && Math.Abs(alphaAudio.CurrentTime - 250) < 25 && incoming.Path == "bg.png");
            w.Do(() => { Seek(750); });
            w.Until("视频叠加和图片交叉淡入", () => incoming.Movie is { FrameTime: >= 0 } &&
                outgoing.Path == "bg.png" && Math.Abs(incoming.Alpha - .5) < .02 && Math.Abs(alphaAudio!.CurrentTime - 750) < 35);
            w.Do(() =>
            {
                w.Check(outgoing.Picture != null && Math.Abs(outgoing.Picture.Height - R * 2.25f) < .1f &&
                    Math.Abs(incoming.Movie!.Height - R * 2.25f) < .1f && backgroundArea.Alpha < .001f,
                    "Alpha 交叉淡入的图片和视频按同一判定圈高度等比缩放，底图不透出");
            });
            w.Shot("media");
            w.Do(() =>
            {
                full = true;
                cfg.Dim = 0;
                cfg.VideoBackground = true;
                Seek(1220);
            });
            w.Until("明亮 PV 下描边和阴影跟随连击读数", () => incoming.Movie is { FrameTime: >= 0 }
                && comboLayer.Alpha > 0 && captionEdge.Children.Count == 9 && numberEdge.Children.Count == 9 &&
                numberEdge.Children.Cast<ComboText>().All(c => c.Text == comboNumber.Text && c.Glyphs == comboNumber.Glyphs) &&
                captionEdge.Children.Cast<ComboText>().All(c => c.Text == comboCaption.Text && c.Glyphs == comboCaption.Glyphs));
            w.Do(() =>
            {
                w.Check(Math.Abs(incoming.Movie!.Height - R * 2.25f) < .1f, "切换全屏时媒体使用本帧判定圈尺寸");
                cfg.FillVideo = true;
            });
            w.Until("手动铺满保留媒体比例", () => incoming.Movie is { Texture: { } texture } clip &&
                Math.Abs(clip.Width - Math.Max(backgroundArea.Width, backgroundArea.Height * texture.DisplayWidth / texture.DisplayHeight)) < .1f);
            w.Shot("combo-video");
            w.Do(() => { cfg.FillVideo = false; full = false; Seek(750); });
            w.Do(() => { rate.Value = .5; Toggle(); });
            w.Until("变速后双音轨同时播放", () => Playing && alphaAudio?.IsRunning == true && Time > 875 && Math.Abs(alphaAudio.CurrentTime - Time) < 95);
            w.Do(() => { Toggle(); rate.Value = 1; Seek(1670); });
            w.Until("关闭附加音轨与过渡", () => alphaAudio == null && incoming.Path == null && outgoing.Movie?.FrameTime >= 0);
            w.Until("PV 淡出同步恢复底图", () => Math.Abs(backgroundArea.Alpha - .34f) < .015f &&
                Math.Abs(outgoing.Alpha - .66f) < .015f);
            w.Do(() => Seek(270));
            w.Until("回拖重建媒体状态", () => alphaAudio is { IsLoaded: true, IsRunning: false } && incoming.Path == "bg.png" && outgoing.Path == null);
            w.Do(() => StartDocument(new Document(Document.Demo), null, 1));
            w.Until("换谱释放附加媒体", () => alphaAudio == null && incoming.Path == null && outgoing.Path == null);
        }
        w.Run();
    }

    // 默认使用合成谱。传入本地 maidata.txt 时只读文本，不加载旁边的文件、不更新最近项目。
    void DesignStressSmoke(string? file)
    {
        var w = new WindowChecks(this, "design-stress");
        var timer = new System.Diagnostics.Stopwatch();
        string source = file != null ? File.ReadAllText(file) :
            "&title=Design Stress\n&inote_5=(120){4}\n" + string.Concat(Enumerable.Repeat(
                "@{16}<COLOR*00BBFF><ANGLE*45>,(240)<SIZE*0.8>" + new string(',', 127) + "\n", 6393)) +
                "<TEXT*(\"测试\",4:1)><NEON*(0.1,0.3,0.15,1)><JLINE*77FFD9><COMBODISPLAY*(Combo)>1,E";
        DesignRow[] rows = [];
        Texture? overview = null;
        void ClickTab(int target) => w.Click(TabCentre(target));
        w.Do(() => StartDocument(new Document(source), null, 1));
        w.Until("多流谱面已在 Compose 就绪", () => page == 1 && composeStream == allStreams && tabWidth > 0);
        w.Do(() =>
        {
            designOffset = 0;
            overview = summaryTicks;
            timer.Restart();
            ClickTab(3);
        });
        w.Until("点击 Design 后轨道与两侧抽屉可用", () => page == 3 && designShelf != null &&
            ReferenceEquals(designMap, chart.Alpha) && designRowsCache.Length > designRows);
        w.Do(() =>
        {
            timer.Stop();
            rows = designRowsCache;
            int clips = rows.Sum(r => r.Clips.Length);
            w.Check(rows.Select(r => r.Type).Distinct().Count() == rows.Length &&
                rows.All(row => row.Clips.All(c => c.Key == row.Type)), $"按类型合并为 {rows.Length} 轨，保留不同流及作用对象");
            w.Check(timer.Elapsed.TotalSeconds < 14 && clips == chart.Alpha!.Tokens.Count(AlphaClip.IsDesignEvent),
                $"首次切页 {timer.ElapsedMilliseconds} ms，{chart.Alpha!.Streams.Length} 条流，已排入 {clips} 个事件");
            w.Wheel(new(58, NoteTracks.Top + 37), -1);
        }, 0);
        w.Until("滚动事件轨道后复用分行结果", () => designOffset == 1 && rows == designRowsCache);
        w.Do(() => w.Click(new(W - 91, 172)));
        w.Until("翻轨按钮能上移且不重建列表", () => designOffset == 0 && rows == designRowsCache);
        w.Do(() => w.Click(new(W - 37, 172)));
        w.Until("翻轨按钮能下移且不重建列表", () => designOffset == 1 && rows == designRowsCache);
        w.Do(() => Seek(Duration * .75));
        w.Shot("design");
        w.Do(() => w.Check(overview != null && overview == summaryTicks && summarySource == chart.Alpha!.Markers &&
            pool.Take(used).Count(s => s.Texture == eventTicks || s.Texture == streamTicks) == 2 &&
            !clicks.Any(c => c.bounds.IntersectsWith(new D.RectangleF(150, H - 50, summaryW, 50))),
            "切页和定位复用概览，两行标记合计两个精灵，无独立点击区域"));
        w.Do(() => { Seek(0); w.Press(Key.A, true); });
        w.Until("全选保留每个源事件，重合的选区描边有界", () => designSelection.Count == rows.Sum(r => r.Clips.Length) &&
            visibleSelection.Count == designSelection.Count && designOutlines.Count <= designRows * (trackWidth / 6 + 2));
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消全选后没有残留描边", () => designSelection.Count == 0 && visibleSelection.Count == 0 && designOutlines.Count == 0);
        w.Do(() => ClickTab(1));
        w.Until("可以返回 Compose", () => page == 1 && designShelf == null);
        w.Do(() => { timer.Restart(); ClickTab(3); });
        w.Until("再次进入 Design", () => page == 3 && designShelf != null);
        w.Do(() => w.Check(rows == designRowsCache && doc.Text == source,
            $"再次切页 {timer.ElapsedMilliseconds} ms，缓存复用且原文未变"), 0);
        w.Run();
    }

    void DesignInputSmoke(WindowChecks w)
    {
        string source = """
            &title=Design · Streams
            &inote_5=
            (120){4}
            @{4}<ALPHAV*tap=0.25><TEXT*("副流",4:4)>,,,,
            @{4}<ALPHA*hold=0.5>,<TEXT*("短片段",4:1)>,,
            <ALPHA*0.75>1,
            """ + "\n" + string.Concat(Enumerable.Range(1, 24).Select(i => $"({120 + i})<ANGLE*{i}>1,")) + "E";
        int delay = cfg.HoverDelay;
        Vector2 point = default;
        Vector2 Row(int index) => new(popup!.X + 72, popup.Y + menuTop + (index + .5f) * menuRow);
        w.Do(() =>
        {
            cfg.HoverDelay = 160;
            StartDocument(new Document(source), null, 3);
            designOffset = 0;
            Seek(850);
            w.Check(chart.Errors.Count == 0, "合轨交互样例 " + string.Join(" ", chart.Errors.Select(e => e.Message)));
        });
        w.Until("跨音符流、目标与实时变体合并在同一条透明度轨", () =>
            designRowsCache.SingleOrDefault(r => r.Type == "ALPHA")?.Clips.Length == 3 &&
            designHits.Count(h => h.Clip.Key == "ALPHA") == 3);
        // 窗口可能在截图或选择候选期间缩放，每次按当前时间轴重新取同一组片段的交点。
        Vector2 OverlapPoint()
        {
            var items = designHits.Where(h => h.Clip.Key == "ALPHA").ToArray();
            float left = items.Max(h => h.Left), right = items.Min(h => h.Right);
            w.Check(items.Length == 3 && items.All(h => h.Y == items[0].Y) && right > left, "透明度同拍三条均可命中");
            return new(left + Math.Min(15, (right - left) / 2), items[0].Y);
        }
        w.Do(() => w.Move(OverlapPoint()));
        w.Until("悬停列出所有流、类型与参数", () => chooser && menuItems.Count == 3 &&
            menuItems[0].Title.Contains("实时透明度") && menuItems[1].Hint.Contains("hold") && menuItems[2].Title.Contains("主谱"));
        w.Do(() => w.Move(Row(1)));
        w.Until("悬停预览不改选择或原文", () => previewEffect?.Stream == 2 && designSelection.Count == 0 && doc.Text == source);
        w.Shot("overlap");
        w.Do(() => w.Click(Row(1)));
        w.Until("选择列表中的指定叠加流", () => designSelection is [{ Stream: 2, Name: "ALPHA" }] && previewEffect == null);
        w.Do(() => w.Click(OverlapPoint()));
        w.Until("重复点击轮选到主谱", () => designSelection is [{ Stream: 0, Name: "ALPHA" }]);
        w.Do(() =>
        {
            var origin = OverlapPoint();
            w.Drag(origin, origin + new Vector2(Tx(500) - Tx(0), 0));
        });
        w.Until("拖动仅改变主谱的透明度", () => designSelection is [{ Stream: 0, Time: 500 }] &&
            chart.Alpha!.Tokens.Count(t => t.Stream > 0 && t.Name.StartsWith("ALPHA") && t.Time == 0) == 2);
        w.Do(() => { w.Press(Key.Z, true); w.Move(new(90, 52)); });
        w.Until("合轨移动可撤销", () => doc.Text == source);
        w.Do(() =>
        {
            ClearEffects();
            var longer = designHits.Single(h => h.Clip.Caption == "副流");
            var shorter = designHits.Single(h => h.Clip.Caption == "短片段");
            w.Check(longer.EndsHere && longer.Right > shorter.Right && longer.Y == shorter.Y,
                "相交片段保留真实尾点");
            point = new(shorter.Left + 18, shorter.Y);
            w.Move(point);
        });
        w.Until("部分交叠的两条字幕也能展开", () => chooser && menuItems.Count == 2);
        w.Do(() =>
        {
            w.Click(Row(0));
            w.KeyState(Key.ShiftLeft, true);
            w.Click(point);
            w.KeyState(Key.ShiftLeft, false);
        });
        w.Until("Shift 可在重叠处再选一条", () => designSelection.Count == 2);
        w.Do(() => w.Click(point, MouseButton.Right));
        w.Until("右键可切换候选并保留多选", () => menuItems.FirstOrDefault()?.Title == "切换重叠事件" && designSelection.Count == 2);
        w.Do(() =>
        {
            w.Press(Key.Escape);
            cfg.HoverDelay = delay;
            eventsTab = false;
            page = 2;
            Seek(0);
            FollowPoint();
            Toggle();
        });
        w.Until("Timing 播放中", () => Playing && page == 2 && chart.Tempos.Count == 25);
        w.Do(() =>
        {
            for (int i = 0; i < 5; i++) w.Wheel(new(160, 240 + extraY / 2), -1);
        });
        w.Do(() =>
        {
            w.Check(pointScroll == 5 && Playing && timingIndex == -1, "手动滚动后播放不抢回视口，也不改变当前控制点");
            w.Click(new(W - 595, 797 + extraY / 2));
        }, 500);
        w.Until("跟随播放恢复定位", () => !browsingPoints && pointScroll == 0);
        Vector2 Track(float fraction) => new(W - 520, 221 + extraY / 2 + 501 * fraction);
        w.Do(() => w.Drag(Track(.1f), Track(1.02f)));
        w.Until("控制点滑块到末页，播放不抢回滚动位置", () => pointScroll == 13 && browsingPoints && Playing);
        w.Do(() => w.Click(Track(0)));
        w.Until("点击控制点轨道回到首行", () => pointScroll == 0);
        w.Do(() => { Toggle(); w.Click(new(325, 146 + extraY / 2)); });
        w.Until("切到谱面事件列表", () => eventsTab && filteredEvents.Length > 12);
        w.Do(() =>
        {
            for (int i = 0; i < 4; i++) w.Wheel(new(W - 570, 240 + extraY / 2), -1);
            w.Wheel(new(120, 261 + extraY / 2), 1);
        });
        w.Until("编辑按钮与行间空白均可滚动", () => eventScroll == 3 && doc.Text == source);
        double beforeScroll = 0;
        w.Do(() => { beforeScroll = Time; w.Drag(Track(.19f), Track(1.04f)); });
        w.Until("事件列表拖到最后，不定位或修改谱面", () =>
            eventScroll == filteredEvents.Length - timingRows && Time == beforeScroll && doc.Text == source && !modal);
        w.Shot("event-scroll");
        w.Do(() => w.Click(Track(0)));
        w.Until("单击事件轨道返回开头", () => eventScroll == 0);
        w.Do(() => w.Click(new(W - 570, 240 + extraY / 2)));
        w.Until("点击行末仍可打开事件编辑", () => alphaDesk is { Browsing: true });
        w.Do(() => w.Drag(new(232, NoteTracks.Bottom + 85), new(232, NoteTracks.Bottom + 660)), 425);
        w.Until("谱面事件侧栏滑块拖动不更改原文", () => alphaDesk!.FirstLibraryRow > 5 && doc.Text == source);
        w.Shot("event-library");
        w.Do(() => w.Press(Key.Escape));
        w.Until("事件浏览返回列表", () => alphaDesk == null && page == 2 && doc.Text == source);
        w.Do(() => { eventsTab = false; page = 1; });
    }

    void TimelineGlyphSmoke(WindowChecks w)
    {
        const string example = """
            &title=Alpha · Timeline
            &lv_5=13+
            &inote_5=
            (120){8}
            1d,2dh[4:1],3d-7d[4:1],B4-E8[4:1],
            5B3A5K1[4:1],6Q32[4:1],7rq3[4:1],A8>>E4[4:1],
            XD1[4:1],2~[5-7[4:1]],B3~[2.2],4~[tap.png],
            5,6h[4:1],7-3[4:1],D8,
            @{8}1d,XB2[8:1],
            1,2d,3db,4dx,E
            """;
        w.Do(() =>
        {
            StartDocument(new Document(example, Path.Combine(AssetRoot, "Skin", "sd", "timeline-test.txt")), null, 1);
            w.Check(chart.Errors.Count == 0, "扩展物件图标示例 " + string.Join(" ", chart.Errors.Select(e => e.Message)));
            Seek(2475);
            extensionTool = AlphaTool.DTap;
            OpenExtensions();
        });
        w.Until("十二种工具与八轨共用独立图标", () => extensionGlyphs.Count == 12 &&
            extensionGlyphs.Values.Distinct().Count() == 12 &&
            timelineHits.Select(h => AlphaStroke.ToolFor(h.Note)).OfType<AlphaTool>().Distinct().Count() == 12);
        w.Do(() =>
        {
            var half = timelineHits.Single(h => h.Note.Stream == 1 && h.Note.DKey);
            var touch = timelineHits.Single(h => h.Note.Raw == "D8");
            var noise = timelineHits.Single(h => h.Note.Raw == "XD1[4:1]");
            var carrier = timelineHits.Single(h => h.Note.Carrier);
            w.Check(half.Size < 9 && PickTimeline(new(half.X, half.Y)) == half.Note &&
                new Target(half.Note, "move").Label == "D Tap" && new Target(touch.Note, "move").Label == "Touch",
                "分行半键独立命中，D 区触摸保留原图标和名称");
            w.Check(timelineTails.Any(t => t.Note == noise.Note && t.Tint == ExtensionColour(AlphaTool.Noise)) &&
                new Target(noise.Note, "tail").Label == "噪域 尾点" && new Target(carrier.Note, "move").Label == "轨迹继承",
                "噪域长条、继承图标和重叠菜单使用扩展语义");
        });
        w.Shot("timeline-icons");
        w.Do(() => { CloseExtensions(); ChooseStream(0); });
        w.Until("副流图标淡显且不参与主谱命中", () => ShowReferences &&
            referenceTracks.Any(t => t.Note.Noise) && timelineHits.All(h => h.Note.Stream == 0) && doc.Text == example);
    }

    void StreamSmoke(WindowChecks w, Action<string> pick)
    {
        const string source = """
            &title=Alpha · Layers
            &lv_4=12
            &inote_4=(150){8}4,3,2,1,E
            &lv_5=13+
            &inote_5=
            (120){4}8,
            @*{8}(240)1,2h[4:2],4-8[4:1], *@
            @{8}1,5,6h[4:2],7,
            1,3b,C,4,5,6,7,8,,E
            """;
        void Menu() => w.Click(new(75, 223 + extraY / 2));
        void StreamTab(int index) => w.Click(popup!.Position + new Vector2(51 + index * 89, 25));
        Vector2 Head(string raw)
        {
            var h = timelineHits.First(t => t.Note.Raw == raw);
            return new(h.X, h.Y);
        }
        bool Untouched() => body.Contains("@{8}1,5,6h[4:2],7,") && body.EndsWith("1,3b,C,4,5,6,7,8,,E");
        w.Do(() =>
        {
            StartDocument(new Document(source), null, 1);
            cfg.RhythmLines = false;
            showReferences = true;
            divisor = 4;
            length = slideLength = "4:1";
            Seek(500);
        });
        w.Until("打开多流谱面默认全部，三个同拍同轨物件同时显示和试听", () => composeStream == allStreams && EditMap == chart &&
            timelineHits.Count(t => t.Note.Time == 500) == 3 && targets.Select(t => t.n.Stream).Distinct().Count() == 3 &&
            !ShowReferences && events.Any(c => c.Name == "break") && events.Any(c => c.Name == "slide"));
        w.Shot("stream-all");
        w.Do(() => { w.Press(Key.A, true); w.Press(Key.D, true); });
        w.Until("全部模式原位复制保留主谱和两条叠加流", () => selected.Count == 16 && chart.Notes.Count == 32 &&
            chart.Notes.Count(n => n.Stream == 1) == 6 && chart.Notes.Count(n => n.Stream == 2) == 8);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("全部模式原位复制一次撤销", () => doc.Text == source && timelineHits.Count(t => t.Note.Time == 500) == 3);
        w.Do(() =>
        {
            var t = timelineHits.First(h => h.Note.Stream == 1 && h.Note.IsHold);
            w.Click(new(t.X, t.Y));
        });
        w.Until("全部模式中识别物件所属流和节拍", () => focus is { Stream: 1 } && GridFor(focus).At(625).Beat == 250);
        w.Do(() => w.Click(new(W - 70, 249 + extraY / 2)));
        w.Until("物件属性可直达所属流并保留选中", () => composeStream == 1 && focus is { Stream: 1 } &&
            EditMap.Tempos.Count == 1 && EditMap.Tempos[0].Bpm == 240);
        w.Do(() => { Seek(500); Menu(); });
        w.Do(() => StreamTab(0));
        w.Until("从单流切回全部", () => composeStream == allStreams && selected.Count == 0 && EditMap == chart);
        w.Do(() => w.Click(Head("2h[4:2]"), MouseButton.Right));
        w.Until("全部模式右键提示流号", () => menuItems.Any(i => i.Title == "只编辑此流" && i.Hint == "叠加流 1"));
        w.Do(() => pick("只编辑此流"));
        w.Until("右键进入所属流保留选中", () => EditStream == 1 && focus is { Stream: 1, IsHold: true });
        w.Do(() => { Seek(850); Menu(); });
        w.Until("附近按长按和滑动的持续范围排列", () => popup is StreamBrowser { FirstStream: 1 });
        w.Do(() => { StreamTab(0); Seek(500); });
        w.Do(() => { w.Press(Key.Number2); w.Click(KeyAt(1)); });
        w.Until("全部模式在三颗同轨音符前新增同名物件仍选中新主谱物件", () => focus is { Stream: 0, Time: 500 } &&
            chart.Notes.Count(n => n.Time == 500) == 4 && ReferenceEquals(focus, chart.Notes.First(n => n.Time == 500 && n.Stream == 0)));
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Number1); });
        w.Do(Menu);
        w.Until("全部和主谱固定，下面只列出两条叠加流", () => popup is StreamBrowser { Matches: 2, RowCount: 2 });
        w.Do(() => { messageUntil = 0; w.Move(new(492, 640)); });
        w.Shot("stream-menu");
        w.Do(() => StreamTab(1));
        w.Until("选定主谱只命中主谱", () => composeStream == 0 && EditMap != chart &&
            timelineHits.Any(t => t.Note.Time == 500) && timelineHits.All(t => t.Note.Stream == 0) && targets.All(t => t.n.Stream == 0));
        w.Do(() => { w.Click(Head("1")); w.Press(Key.C, true); });
        w.Until("主谱复制只取得当前物件", () => focus is { Stream: 0 } && copied is [{ Raw: "1", Stream: 0 }]);
        w.Do(Menu);
        w.Until("标准面板可切换到附近的叠加流", () => popup is StreamBrowser { FirstStream: 1 });
        w.Do(() => w.Click(popup!.Position + new Vector2(61, 105)));
        w.Until("切换清空选区，叠加流独立吸附和试听", () => popup == null && selected.Count == 0 && EditStream == 1 &&
            EditMap.Notes.Count == 3 && Snap(566) == 562.5 && !events.Any(c => c.Name == "break") && events.Any(c => c.Name == "slide"));
        w.Until("圆盘、轨道和拖动手柄都排除参照", () => targets.Any(t => t.n.Stream == 1) && targets.All(t => t.n.Stream == 1) &&
            timelineHits.Count == 3 && timelineHits.All(t => t.Note.Stream == 1) && timelineTails.Count == 3 && timelineTails.All(t => t.Note.Stream == 1));
        w.Do(() => w.Click(new(190, 223 + extraY / 2)));
        w.Until("关闭参照", () => !ShowReferences);
        w.Shot("stream-solo");
        w.Do(() => { w.Click(new(190, 223 + extraY / 2)); w.Click(Head("1")); });
        w.Until("同拍同轨只选本流", () => ShowReferences && focus is { Stream: 1, Raw: "1" });
        w.Do(() => { messageUntil = 0; w.Move(new(232, 537 + extraY / 2)); });
        w.Shot("stream-active");
        w.Do(() => w.Press(Key.B));
        w.Until("按 B 只改叠加流", () => focus is { Stream: 1, Raw: "1b" } && Untouched());
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.V, true); });
        w.Until("主谱粘贴到叠加流，选中新副本", () => EditMap.Notes.Count == 4 && focus is { Raw: "1", Stream: 1 } &&
            ReferenceEquals(focus, EditMap.Notes[0]) && Untouched());
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.A, true); });
        w.Until("全选只选当前流", () => selected.Count == 3 && selected.All(n => n.Stream == 1));
        w.Do(() => w.Press(Key.Delete));
        w.Until("删除整组选区仍能在空流编辑", () => EditStream == 1 && EditMap.Notes.Count == 0 && chart.Notes.Count > 0 && Untouched());
        w.Do(() => w.Press(Key.Z, true));
        w.Until("整组删除一次撤销", () => doc.Text == source && EditStream == 1 && timelineHits.Count == 3);
        w.Do(() => w.Drag(Head("1"), Head("1") + new Vector2(Tx(1000) - Tx(500), 0)));
        w.Until("上轨拖出叠加流结尾", () => focus is { Time: 1000, Stream: 1, Raw: "1" } && Untouched());
        w.Do(() => { w.Press(Key.Z, true); Seek(650); });
        w.Do(() =>
        {
            var tail = timelineTails.Single(t => t.Note.IsHold);
            w.Drag(new(tail.X, tail.Y), new(tail.X + Tx(125) - Tx(0), tail.Y));
        });
        w.Until("Hold 拖尾沿用流内 BPM", () => focus is { Stream: 1, Hold: 625 } && Untouched());
        w.Do(() => w.Press(Key.Z, true));
        w.Do(() => { w.Click(Head("4-8[4:1]")); w.Press(Key.E, true); });
        w.Until("标准 Slide 编辑沿用流内节拍", () => session is { Beat: 250, Original.Stream: 1 });
        w.Do(() => { session!.SetDuration(2); w.Press(Key.Enter); });
        w.Until("确认 Slide 只改当前流", () => session == null && focus is { Stream: 1, Slides.Count: 1 } &&
            focus.Slides[0].Duration == 500 && Untouched());
        w.Do(() => { w.Press(Key.Z, true); Seek(1250); w.Press(Key.Number2); });
        w.Do(() => w.Click(KeyAt(7)));
        w.Until("圆盘 Tap 写入指定流", () => focus is { Stream: 1, Raw: "7", Time: 1250 } && Untouched());
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Number3); });
        w.Do(() => w.Drag(KeyAt(6), KeyAt(6) + new Vector2(Tx(250) - Tx(0), 0)));
        w.Until("圆盘 Hold 按流内 BPM 定长", () => focus is { Stream: 1, Hold: 250, Lane: 6 } && Untouched());
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Number5); });
        w.Do(() => w.Click(KeyAt(5, "B")));
        w.Until("圆盘 Touch 进入当前流", () => focus is { Stream: 1, Zone: "B", Lane: 5 } && Untouched());
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Number6); });
        w.Do(() => w.Click(centre));
        w.Until("圆盘 Touch Hold 进入当前流", () => focus is { Stream: 1, Zone: "C", Hold: 250 } && Untouched());
        w.Do(() => { w.Press(Key.Z, true); OpenExtensions(); });
        w.Do(() => extensionShelf!.SelectTool(AlphaTool.DTap), 360);
        w.Do(() => w.Click(OnDisc(Geometry.Axis(3, true))));
        w.Until("扩展 D Tap 也写入当前流", () => focus is { Stream: 1, Raw: "3d" } && Untouched());
        w.Do(() => { w.Press(Key.Escape); w.Press(Key.Z, true); Seek(500); w.Press(Key.F5); });
        w.Until("F5 整谱播放恢复三条流的音效", () => full && Playing && EditMap == chart &&
            events.Any(c => c.Name == "break") && events.Any(c => c.Name == "slide"));
        w.Do(() => { if (Playing) Toggle(); w.Press(Key.Escape); });
        w.Until("退出 F5 仍是原流", () => !full && EditStream == 1 && !events.Any(c => c.Name == "break") && doc.Text == source);
        w.Do(() => page = 3);
        w.Until("Design 使用全谱", () => designShelf != null && EditMap == chart && events.Any(c => c.Name == "break"));
        w.Do(() =>
        {
            page = 2;
            eventsTab = true;
            eventPosition = chart.Alpha!.Streams[1].Position;
        });
        w.Do(() => w.Click(new(635, 796 + extraY / 2)), 350);
        w.Until("从 Timing 进入第二条流的标准界面", () => page == 1 && !modal && EditStream == 2 &&
            Math.Abs(Time - 500) < 1 && EditMap.At(500).Bpm == 120 && timelineHits.All(t => t.Note.Stream == 2));
        w.Do(() => { Seek(2500); Menu(); });
        w.Do(() => StreamTab(2));
        w.Until("在当前拍建立空流并进入", () => EditStream == 3 && EditMap.Notes.Count == 0 && chart.Alpha!.Streams[2].Time == 2500);
        w.Do(() => { w.Press(Key.Number2); w.Click(KeyAt(2)); });
        w.Until("首音和其余流一起无损回读", () => focus is { Stream: 3, Lane: 2 } && new Document(doc.Text).Read().Notes.Any(n =>
            n.Stream == 3 && n.Time == 2500 && n.Raw == "2"));
        w.Do(() => { w.Press(Key.Z, true); w.Press(Key.Z, true); });
        w.Until("撤销新增流回到主谱", () => EditStream == 0 && doc.Text == source);
        w.Do(() => { ChooseStream(2); Switch(4); });
        w.Until("切换难度不会沿用旧流", () => doc.Level == 4 && EditStream == 0 && EditMap == chart && EditMap.Notes.Count == 4);
    }

    sealed partial class AlphaWorkbench
    {
        public bool ContentFolded => Folded(0);
        public double FieldScroll => inspectorScroll?.Current ?? 0;
        public int FirstLibraryRow => offset;
        public object[] Controls(bool library) => (library ? left : right).Children.Cast<object>().ToArray();
    }

    sealed partial class StreamBrowser
    {
        public int FirstStream => results.Count == 0 ? -1 : results[offset].Id;
        public int Matches => results.Count;
        public int RowCount => rows.Length;
        public object FirstButton => rows[0].Button;
    }

    void StreamScrollSmoke(WindowChecks w)
    {
        string groups = string.Concat(Enumerable.Range(1, 32).Select(i =>
            $"@{{8}}{(i - 1) % 8 + 1},\n<COLOR*{0x349900 + i:X6}>1,\n"));
        var layers = new Document(Document.Set(Document.Empty, "inote_5", "(120){4}\n" + groups + "E"));
        string original = layers.Text;
        object[] rows = [], tools = [];
        w.Do(() => { StartDocument(layers, null, 1); Seek(0); });
        w.Until("载入长流列表", () => chart.Alpha?.Streams.Length == 32 && composeStream == allStreams);
        w.Do(() => w.Click(new(70, 222 + extraY / 2)), 320);
        void Open() => w.Click(new(70, 222 + extraY / 2));
        w.Until("32 条流只建立六个可见行", () => popup is StreamBrowser { Alpha: >= .999f, RowCount: 6, Matches: 32 });
        w.Do(() =>
        {
            var menu = (StreamBrowser)popup!;
            var button = menu.FirstButton;
            var cursor = menu.Position + new Vector2(61, 105);
            for (int i = 0; i < 8; i++) w.Wheel(cursor, -1);
            w.Check(popup == menu && menu.Alpha >= .999f && menu.FirstButton == button && menu.FirstStream == 9,
                "滚动八行后保留控件及透明度，首行是第九条流");
            messageUntil = 0;
            w.Move(new(492, 640));
        });
        w.Shot("stream-scroll");
        w.Do(() => w.Click(popup!.Position + new Vector2(61, 105)));
        w.Until("滚动后的首行选择正确音符流", () => popup == null && composeStream == 9 && EditMap.Notes is [{ Stream: 9, Lane: 1 }]);
        w.Do(Open);
        w.Until("重新打开按播放头附近排序", () => popup is StreamBrowser { FirstStream: 9 });
        w.Do(() => w.Click(popup!.Position + new Vector2(246, 64)));
        w.Until("切换按编号排列", () => popup is StreamBrowser { FirstStream: 1 });
        w.Do(() => w.Press(Key.Number3));
        w.Until("按前缀筛出 3、30、31、32，精确编号在首行", () => popup is StreamBrowser { FirstStream: 3, Matches: 4 });
        w.Do(() => { w.Press(Key.Number9); w.Press(Key.Enter); });
        w.Until("无匹配时回车不改动目标", () => popup is StreamBrowser { Matches: 0 } && composeStream == 9 && doc.Text == original);
        w.Do(() => { w.Press(Key.BackSpace); w.Press(Key.Keypad1); });
        w.Until("主键盘和小键盘可组合输入流号，单结果收起空行", () => popup is StreamBrowser { FirstStream: 31, Matches: 1, Height: < 180 });
        w.Do(() => w.Press(Key.Enter));
        w.Until("回车直达第 31 条流", () => popup == null && composeStream == 31 && EditMap.Notes is [{ Stream: 31 }]);
        w.Do(() => { Open(); w.Press(Key.Number2); w.Press(Key.Escape); });
        w.Until("Esc 先清筛选后恢复附近", () => popup is StreamBrowser { FirstStream: 31, Matches: 32 });
        w.Do(() => { w.Press(Key.End); w.Click(popup!.Position + new Vector2(51, 25)); });
        w.Until("滚到底部仍可直接切到全部", () => popup == null && composeStream == allStreams && EditMap == chart && doc.Text == original);
        w.Do(() => ShowAlpha(chart.Alpha!.Streams[0]));
        w.Until("叠加流单页属性已打开", () => alphaDesk is { Browsing: true, CanApply: true });
        w.Do(() =>
        {
            var desk = alphaDesk!;
            rows = desk.Controls(true);
            tools = desk.Controls(false);
            for (int i = 0; i < 6; i++) w.Wheel(new(W - 95, NoteTracks.Bottom + 328), i % 2 == 0 ? -1 : 1);
            w.Check(desk.Controls(false).SequenceEqual(tools), "单页属性滚轮不重建按钮");
            for (int i = 0; i < 4; i++) w.Wheel(new(120, NoteTracks.Bottom + 192), -1);
            w.Check(desk.FirstLibraryRow == 12 && desk.Controls(true).SequenceEqual(rows) &&
                desk.Controls(false).SequenceEqual(tools), "长事件列表连续滚动不重建抽屉");
        }, 400);
        w.Shot("stream-settings");
        w.Do(() => w.Click(new(96, NoteTracks.Bottom + 94)));
        w.Until("滚动事件列表后可点选正确的流", () => alphaDesk?.At == 3000 && alphaDesk.Raw == "@{8}7,");
        w.Do(() => w.Click(new(W - 125, NoteTracks.Bottom + 396)));
        w.Until("从叠加流参数页直达标准编辑区", () => !modal && page == 1 && EditStream == 7 && doc.Text == original);
        w.Do(OpenExtensions);
        w.Do(() =>
        {
            var drawer = extensionShelf!;
            var before = drawer.Controls(false);
            w.Wheel(new(W - 102, NoteTracks.Bottom + 296), -1);
            w.Check(before.SequenceEqual(drawer.Controls(false)), "滚轮不把扩展工具换成空属性页");
        }, 390);
        w.Do(() => { CloseExtensions(); page = 3; Seek(0); });
        w.Until("整谱显示附近事件", () => designShelf != null && designSelection.Count == 0 && EditMap == chart);
        w.Do(() => { tools = designShelf!.Controls(false); Seek(7000); }, 380);
        w.Do(() =>
        {
            w.Check(tools.SequenceEqual(designShelf!.Controls(false)) && layers.Text == original, "播放头移动原地刷新附近事件，不闪烁或改谱");
            w.Click(new(W - 173, NoteTracks.Bottom + 142));
        });
        w.Until("附近事件点击指向滚动后的新项目", () => designSelection is [{ Time: 6000 }]);
        void ChooseTarget() => w.Click(new(W - 75, NoteTracks.Bottom + 120));
        bool Choosing() => dialogs.TryPeek(out var d) && d.Card.Children.Any(c => c is StreamBrowser);
        w.Do(ChooseTarget);
        w.Until("Design 事件按流号选目标", Choosing);
        w.Do(() => { w.Press(Key.Number3); w.Press(Key.Number1); w.Press(Key.Enter); });
        w.Until("移动事件到第 31 条流并遵守流起点", () => !modal && designSelection is [{ Time: 15000, Stream: 31 }] &&
            designShelf?.Stream == 31 && chart.Errors.Count == 0);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("事件跨流移动一次撤销还原", () => doc.Text == original);
        w.Do(() => ShowAlpha(chart.Alpha!.Tokens.First(t => t.Name == "COLOR")));
        w.Until("Timing 中打开主谱事件", () => alphaDesk is { Stream: 0, CanApply: true } && dialogs.Count == 1);
        w.Do(ChooseTarget, 370);
        w.Until("Timing 复用流选择器", Choosing);
        w.Do(() => { w.Press(Key.Number2); w.Press(Key.Enter); });
        w.Until("选择第 2 条只改草稿", () => dialogs.Count == 1 && alphaDesk is { Stream: 2, CanApply: true } && doc.Text == original);
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消后保留原事件归属", () => !modal && doc.Text == original && chart.Alpha!.Tokens.First(t => t.Name == "COLOR").Stream == 0);
    }

    void StreamMarkerSmoke(WindowChecks w)
    {
        const string source = """
            &title=Alpha · Stream markers
            &inote_5=(120){4}1,,,,
            <COLOR*0088CC>
            @{4}3,
            2,,,,
            @{4}4,
            @{4}5,
            3,,,,
            @{4}6,
            4,E
            """;
        float At(double time) => 150 + (float)(summaryW * time / Duration);
        void Click(double time) => w.Click(new(Tx(time), NoteTracks.MenuHeight + 8));
        bool On(int id, double at) => page == 1 && composeStream == id && Math.Abs(Time - at) < 1 &&
            popup == null && !modal && alphaDesk == null && doc.Text == source && EditMap.Notes.All(n => n.Stream == id);
        w.Do(() => { StartDocument(new Document(source), null, 1); Seek(1800); });
        w.Until("节点测试谱包含普通事件和四条流", () => chart.Alpha?.Streams.Length == 4 && chart.Errors.Count == 0);
        w.Do(() => Click(2000));
        w.Until("顶栏叠加流菱形单击切换并定位，同拍普通事件不拦截", () => On(1, 2000));
        w.Until("标尺 BPM 为同拍流与事件让位", () => RulerTextX(Tx(2000)) >= Tx(2000) + 22);
        w.Do(() =>
        {
            var colour = chart.Alpha!.Tokens.Single(t => t.Name == "COLOR");
            var stream = chart.Alpha.Streams[0];
            var pixels = new Rgba32[32];
            PaintSummaryTicks([colour with { Time = 0 }, colour with { Time = 125 }, colour with { Time = 187.5 },
                stream with { Time = 125 }, stream with { Time = 1000 }, colour with { Time = -1 },
                stream with { Time = 1001 }], 1000, pixels);
            w.Check(pixels.Select((pixel, i) => (pixel, i)).Where(p => p.pixel.A != 0).Select(p => p.i)
                .SequenceEqual([0, 2, 3, 18, 31]), "相邻事件各占一线，同拍流单列在下半区，首尾可见");
            w.Check(pool.Take(used).Any(s => s.Texture == eventTicks && s.Y + s.Height / 2 < H - 26) &&
                pool.Take(used).Any(s => s.Texture == streamTicks && s.Y - s.Height / 2 > H - 25),
                "事件与叠加流分列在分界线上下");
            w.Click(new(At(6000), H - 15));
        });
        w.Until("底部叠加流只定位，不切换正在编辑的流", () => On(1, 6000));
        w.Do(() => w.Click(new(At(2000) + 3, H - 42)));
        w.Until("底部事件附近不吸附或切页", () => On(1, 2000 + 3 * Duration / summaryW));
        w.Do(() => w.Drag(new(At(2000), H - 32), new(At(4000), H - 15)));
        w.Until("从事件细线拖过分界线只移动播放头", () => On(1, 4000));
        w.Do(() => { page = 2; eventsTab = true; Seek(4000); });
        w.Do(() => Click(4000));
        w.Until("同拍节点仅列出该拍两条流，Timing 中可选", () => popup is StreamBrowser { Matches: 2, FirstStream: 2 });
        w.Do(() => { w.Press(Key.Number3); w.Press(Key.Enter); });
        w.Until("同拍节点按原流号切换", () => On(3, 4000));
        w.Do(() => { page = 3; Seek(6000); });
        w.Until("进入 Design 后保留流节点", () => designShelf != null && EditMap == chart);
        w.Do(() => Click(6000));
        w.Until("Design 顶栏节点返回目标流编辑", () => On(4, 6000));
        w.Do(() => Seek(4000));
        w.Do(() => w.Move(new(Tx(4000), NoteTracks.MenuHeight + 8)));
        w.Shot("stream-markers");
    }

    // 对实际经过圆心的精灵验证层级，防止只检查池中最后一个无关特效而漏掉轨迹与头部。
    void ComboDepthSmoke(WindowChecks w)
    {
        bool Covers(string skin, int count = 1)
        {
            var layer = onAlphaSurface ? alphaDisc : ui;
            if (comboLayer.Alpha == 0 || !layer.Children.Contains(comboLayer)) return false;
            var objects = layer.Sprites.Take(layer.Used).Where(s =>
                s.Texture == Skin(skin) && s.Alpha > .01f && (s.Position - centre).Length < R * .22f).ToArray();
            return objects.Length >= count && objects.All(s => s.Depth < comboLayer.Depth);
        }
        const string chartText = "1-5[4:2],,,,Ch[4:2],,,,C,,E";
        w.Do(() =>
        {
            cfg.ComboDisplay = EditorComboIndicator.Combo;
            cfg.Sensors = false;
            cfg.Paths = true;
            StartDocument(new Document("&title=Layers\n&inote_5=(120){4}" + chartText), null, 3);
            Seek(500);
        });
        w.Until("Design 滑轨穿过圆心并盖在连击字形上", () => !onAlphaSurface && Covers("slide"));
        w.Shot("depth-slide");
        w.Do(() => Seek(1000));
        w.Until("Design 正中星星在读数上方", () => Covers("star"));
        w.Shot("depth-star");
        w.Do(() => Seek(2220));
        w.Until("Design 中心 Touch Hold 及进度边框均在数字前", () =>
            Covers("touchhold_border") && Enumerable.Range(0, 4).All(i => Covers("touchhold_" + i)));
        w.Shot("depth-hold");
        w.Do(() => { full = true; Seek(3920); });
        w.Until("F5 的四瓣 Touch 与中心点盖住文字", () => Covers("touch", 4) && Covers("touch_point"));
        w.Shot("depth-touch");
        w.Do(() =>
        {
            full = false;
            StartDocument(new Document("&title=Alpha · Layers\n&inote_5=(120){4}<ROTATE*(True,90)>" + chartText), null, 3);
            full = true;
            Seek(1000);
        });
        w.Until("Alpha 旋转后的 F5 星星与轨迹都在圆心文字前方", () =>
            onAlphaSurface && alphaDisc.Rotation == -90 && Covers("star") && Covers("slide"));
        w.Shot("depth-alpha");
        w.Do(() => cfg.ComboDisplay = EditorComboIndicator.None);
        w.Until("对照帧仅隐藏圆心文字", () => comboLayer.Alpha == 0 && Math.Abs(VisualTime - 1000) < 1);
        w.Shot("depth-alpha-hidden");
        w.Do(() =>
        {
            full = false;
            cfg.ComboDisplay = EditorComboIndicator.Combo;
            StartDocument(new Document("&title=Alpha · Text\n&inote_5=(120){4}<ROTATE*(True,90)>1,,,,,,E"), null, 3);
            full = true;
            Seek(1000);
        });
        w.Until("空白对照帧只显示同一个连击数字", () => comboLayer.Alpha > 0 && comboNumber.Text.ToString() == "1" &&
            Math.Abs(VisualTime - 1000) < 1);
        w.Shot("depth-alpha-text");
        w.Do(() => { full = false; cfg.ComboDisplay = EditorComboIndicator.Combo; cfg.Sensors = true; });
    }

    void PreviewHudSmoke(WindowChecks w)
    {
        const string hud = """
            &title=Alpha · Judgement
            &inote_5=(120){4}
            <SHOWJUDGEINFO*(True)><SHOWCOMBOINFO*(True)><SHOWJUDGETEXT*(True)><COMBODISPLAY*(Combo)>
            1/3b/7d/A5f, <SHOWCOMBOINFO*(False)>2h[4:1]/E8h[4:1],
            <SHOWJUDGEINFO*(False,4:1)><SHOWJUDGETEXT*(False,4:1)>4,
            <SHOWJUDGEINFO*(Default)><SHOWCOMBOINFO*(Default)><SHOWJUDGETEXT*(Default)><COMBODISPLAY*(Default)>6,
            <SHOWJUDGEINFO*(True)><SHOWCOMBOINFO*(True)><SHOWJUDGETEXT*(True)><COMBODISPLAY*(DxAcc)>2-6[4:1],,,
            1>3[4:1],,,1w5[4:1]b,,,,E
            """;
        bool Text(string name) => comboLayer.Alpha > 0 && (comboCaption.Text.ToString() == name || comboNumber.Text.ToString() == name)
            || labels.Take(labelCount).Any(l => l.Alpha > .001f && l.Text.ToString() == name);
        float Picture(string name)
        {
            var layer = onAlphaSurface ? alphaDisc : ui;
            return layer.Sprites.Take(layer.Used).Where(s => s.Texture == Skin(name)).Select(s => s.Alpha).DefaultIfEmpty().Max();
        }
        int Copies(string name)
        {
            var layer = onAlphaSurface ? alphaDisc : ui;
            return layer.Sprites.Take(layer.Used).Count(s => s.Texture == Skin(name) && s.Alpha > .001f);
        }
        bool NoHits() => Picture("Hex_Perfect") == 0 && Picture("Star_Perfect") == 0 &&
            Picture("Circle") == 0 && Picture("TouchEffectCircle") == 0;
        bool Hidden() => NoHits() && Picture("ColorBall") == 0 && Picture("Firework") == 0 && !Text("Critical Perfect") && !Text("FiNALE Rate") && !Text("COMBO") &&
            !Text("DX SCORE") && Picture("judge_text_cPerfect") == 0 && Picture("judge_text_cPerfect_break") == 0;
        w.Do(() =>
        {
            cfg.DesignStats = false;
            cfg.ShowJudgeInfo = cfg.ShowComboInfo = cfg.ShowJudgeText = false;
            cfg.NoteGuides = cfg.Markers = cfg.Effects = true;
            cfg.ComboDisplay = EditorComboIndicator.ScoreDeluxe;
            StartDocument(new Document(hud), null, 1);
            w.Check(chart.Errors.Count == 0, "判定演示谱 " + string.Join(" ", chart.Errors.Select(e => e.Message)));
            Seek(120);
        });
        w.Until("Compose 读取显示指令但不绘制任何判定", () => !full && display is
            { JudgeInfo: 1, ComboInfo: 1, JudgeText: 1, Combo: EditorComboIndicator.Combo } && Hidden());
        w.Shot("compose-no-judge");
        w.Do(() => Toggle());
        w.Until("物件播放期间判定仍不可见", () => Playing && Time > 140 && Hidden());
        w.Do(() => { Toggle(); Seek(120); page = 3; });
        w.Until("演出精简模式只隐藏两侧统计", () => !Text("Critical Perfect") && !Text("FiNALE Rate") &&
            Text("COMBO") && Picture("judge_text_cPerfect_break") == 1 && display.JudgeInfo == 1);
        w.Do(() => w.Click(new(W - 63, 60)));
        w.Until("Design 显示判定、连击和独立命中贴图", () => Text("Critical Perfect") && Text("FiNALE Rate") && Text("COMBO") &&
            Picture("judge_text_cPerfect") == 1 && Picture("judge_text_cPerfect_break") == 1 && previewStats.At(VisualTime).Total == 4);
        w.Until("ViewX 普通、D 键和 Break 命中各有五片，Touch 使用三组星星和光圈", () =>
            Copies("Hex_Perfect") == 10 && Copies("Star_Perfect") == 5 && Copies("TouchEffectCircle") == 1 &&
            Copies("TouchEffectStar_1") == 4 && Copies("TouchEffectStar_2") == 8 && Copies("ColorBall") == 2);
        w.Do(() =>
        {
            bool packaged = File.Exists(Path.Combine(AssetRoot, "Fonts", "Minimoon.ttf"));
            var glyphs = comboNumber.Glyphs;
            w.Check((!packaged || glyphs != null) && glyphs == comboCaption.Glyphs &&
                (glyphs == null ? comboNumber.Font.Family != comboFamily :
                    comboCaption.Font.Family == comboFamily && comboNumber.Font.Family == comboFamily &&
                    "COMBO DX SCORE ACHIEVEMENT 0123456789.,%-".All(c => glyphs.Get(comboFamily, c) != null) &&
                    glyphs.Get(comboFamily, '1')!.XAdvance == glyphs.Get(comboFamily, '8')!.XAdvance),
                glyphs == null ? "未安装 Minimoon 时使用默认字库" : "Minimoon 圆心字形齐全，数字等宽，标题和数值共用图集");
        });
        w.Shot("judgement");
        w.Do(() => Seek(230));
        w.Until("烟花与触摸特效独立于判定文字的淡出", () => Picture("Firework") > 0 &&
            Picture("TouchEffectCircle") > 0 && Picture("judge_text_cPerfect") is > 0 and < .5f);
        w.Shot("hanabi");
        w.Do(() => { cfg.Markers = cfg.Effects = false; Seek(120); });
        w.Until("关闭 Hit 和烟花仍显示文字", () => NoHits() && Picture("Firework") == 0 &&
            Picture("ColorBall") == 0 && Picture("judge_text_cPerfect_break") == 1);
        w.Do(() => { cfg.Markers = true; });
        w.Do(() => InspectDesign(chart.Alpha!.Tokens.Single(t => t.Name == "COMBODISPLAY" && t.Time == 0)));
        w.Until("打开圆心显示属性", () => designShelf?.Raw == "<COMBODISPLAY*(Combo)>");
        w.Do(() => w.Click(new(W - 100, NoteTracks.Bottom + 361)));
        w.Until("属性直接选用 DX 分数", () => designShelf?.Raw == "<COMBODISPLAY*(DxScore)>" && Text("DX SCORE") && Text("12"));
        w.Shot("indicators");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤销恢复圆心连击", () => Text("COMBO") && !Text("DX SCORE"));
        w.Do(() => { ClearEffects(); Seek(710); });
        w.Until("隐藏右侧统计不影响圆心", () => Text("COMBO") && Text("Critical Perfect") && !Text("FiNALE Rate") &&
            Picture("judge_text_cPerfect") == 0);
        w.Until("两条长按各预热三圈粒子", () => Copies("Circle") == 6 && Picture("Firework") == 0);
        w.Shot("hold-effects");
        w.Do(() => Seek(1125));
        w.Until("长按尾、触摸长按与判定淡出同步", () => previewStats.At(VisualTime).Total == 7 &&
            Math.Abs(Picture("judge_text_cPerfect") - .75f) < .01 && display.JudgeInfo == .75f && Text("COMBO"));
        w.Do(() => Seek(1570));
        w.Until("Default 使用本机显示开关", () => !Text("Critical Perfect") && !Text("FiNALE Rate") &&
            Text("DX SCORE") && !Text("COMBO") && Picture("judge_text_cPerfect") == 0);
        w.Until("判定提示隐藏时仍可单独显示 Hit", () => Copies("Hex_Perfect") == 5 && Picture("judge_text_cPerfect") == 0);
        w.Do(() => { cfg.Effects = true; Seek(0); w.Press(Key.F5); });
        w.Until("F5 开始播放", () => full && Playing);
        w.Do(() => { Toggle(); Seek(120); });
        w.Until("F5 复用 Design 预览，回拖重新计算", () => Text("COMBO") && Text("Critical Perfect") &&
            Text("FiNALE Rate") && Picture("judge_text_cPerfect_break") == 1 && Text("Alpha · Judgement"));
        w.Until("F5 同时显示 Hit、Touch 和烟花", () => Copies("Star_Perfect") == 5 && Copies("TouchEffectStar_1") == 4 && Copies("Firework") == 1);
        w.Shot("f5-judge");
        w.Do(() => Seek(320));
        w.Until("F5 触摸和文字结束后仍有烟花", () => Picture("judge_text_cPerfect") == 0 && Picture("TouchEffectCircle") == 0 &&
            Copies("Firework") == 1 && Copies("ColorBall") == 1);
        w.Shot("f5-hanabi");
        w.Do(() => Seek(1570));
        w.Until("隐藏判定信息保留左下角曲名", () => !Text("Critical Perfect") && Text("Alpha · Judgement") && Text("DX SCORE"));
        w.Do(() => Seek(3100));
        w.Until("直线末段和 DX 达成率", () => Picture("just_str_l") == 1 && Text("ACHIEVEMENT") && Text("FiNALE Rate"));
        w.Until("预览达成率的百分号和小数点沿用圆心字库并限制宽度", () =>
            comboNumber.Text.ToString().EndsWith('%') && comboNumber.Text.ToString().Contains('.') &&
            (comboCaption.Glyphs == null || comboNumber.Font.Family == comboFamily) &&
            comboNumber.Width * comboNumber.Scale.X <= R * .811f);
        w.Shot("f5-straight");
        w.Do(() => Seek(4600));
        w.Until("弧线末段", () => Picture("just_curv_r") == 1 && Picture("just_str_l") == 0);
        w.Shot("f5-curve");
        w.Do(() => Seek(6100));
        w.Until("扇形末段", () => Picture("just_wifi_d") == 1 && Picture("just_curv_r") == 0);
        w.Shot("f5-fan");
        w.Do(() => Seek(6140));
        w.Until("Break 扇形用闪烁贴图替换普通末端", () => Picture("just_wifi_d_break") == 1 && Picture("just_wifi_d") == 0);
        w.Shot("f5-break-fan");
        w.Do(() => Seek(6350));
        w.Until("扇形判定在第 21 帧淡出一半", () => Math.Abs(Picture("just_wifi_d_break") - .5f) < .001);
        w.Do(() => Seek(6420));
        w.Until("第 25 帧之后移除末端判定", () => Picture("just_wifi_d") == 0 && Picture("just_wifi_d_break") == 0);
        w.Do(() => { w.Press(Key.Escape); page = 1; Seek(120); });
        w.Until("退出预览切回 Compose 无文字残留", () => !full && !Playing && page == 1 && Hidden());
        w.Do(() =>
        {
            cfg.ShowJudgeInfo = cfg.ShowComboInfo = cfg.ShowJudgeText = cfg.Markers = true;
            cfg.ComboDisplay = EditorComboIndicator.Combo;
            StartDocument(new Document("&title=Classic\n&inote_5=(120){4}1,2,3,4,E"), null, 3);
            Seek(100);
        });
        w.Until("普通谱面沿用预览默认设置", () => !onAlphaSurface && Text("COMBO") && Text("Critical Perfect") &&
            Text("FiNALE Rate") && Picture("judge_text_cPerfect") == 1);
        w.Do(() =>
        {
            StartDocument(new Document("&title=Overlap\n&inote_5=(120){32}1/A1/Ch[4:1],1/A1,,,,,,,,E"), null, 3);
            Seek(150);
        });
        w.Until("重复命中使用同一判定槽，触摸与外键互不覆盖", () => Copies("judge_text_cPerfect") == 2 &&
            Copies("Hex_Perfect") == 5 && Copies("TouchEffectStar_2") == 8 && Copies("Circle") == 3);
        w.Do(() => { cfg.ComboDisplay = EditorComboIndicator.None; page = 1; });
        w.Until("普通谱面的物件编辑区也不显示判定", Hidden);
        w.Do(() =>
        {
            StartDocument(new Document("&title=Skin\n&inote_5=(120){4},1m/2b/3bm/4hm[4:1]/7-3m[4:1]/A8b/Cbh[4:2]/D6m,,,,E"), null, 3);
            w.Check(chart.Errors.Count == 0, "ViewX 变体谱面");
            Seek(390);
        });
        w.Until("加载 Mine 物件", () => Copies("tap_mine") == 1);
        w.Shot("viewx-skin");
        w.Do(() =>
        {
            var layer = onAlphaSurface ? alphaDisc : ui;
            w.Check(holdSlices.TryGetValue(SkinPath("hold_mine"), out var slices) && slices.Length == 3 &&
                slices.All(t => layer.Sprites.Take(layer.Used).Any(s => s.Texture == t && s.Alpha > 0)), "Mine 长按独立头尾与连接段");
            w.Check(Copies("tap_break_mine") == 1 && Copies("touch_mine") == 4 && Copies("touch_break") == 4 &&
                Copies("slide_mine") > 0, "Mine 和 Break 独立皮肤、四片触摸及轨道");
            w.Check(Copies("Guide_Mine") == 3 && Copies("Guide_Break") == 1, "Mine 和 Break 引导线各自选图");
        });
        w.Do(() => { cfg.NoteGuides = false; Seek(790); });
        w.Until("关闭引导线不隐藏 Break 长按进度、扇片和命中动画", () =>
            Copies("Guide_Mine") == 0 && Copies("Guide_Break") == 0 && Copies("touchhold_break_border") == 1 &&
            Enumerable.Range(0, 4).All(i => Copies("touchhold_break_" + i) == 1) && Copies("Star_Perfect") == 5);
        w.Shot("viewx-touch");
        w.Do(() => { cfg.NoteGuides = true; page = 1; Seek(490); });
        w.Until("Compose 不显示引导线、触摸命中光和烟花", () => Hidden() && Copies("Guide_Break") == 0 && Copies("touch_just") == 0);
    }
}
#endif
