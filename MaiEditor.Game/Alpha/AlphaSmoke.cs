#if !ANDROID
using osuTK.Input;
using MajdataEdit;

namespace MaiEditor;

public partial class Studio
{
    void AlphaSmoke()
    {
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
        w.Do(() => { glitch = designShelf!.Raw; w.Click(new(W - 125, NoteTracks.Bottom + 272)); });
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
        w.Until("菜单复制一组事件", () => popup == null && copiedEffects.Length == 2 && doc.Text == before);
        w.Do(() => w.Click(new(Tx(1000), NoteTracks.Bottom - 7), MouseButton.Right));
        w.Until("空轨打开粘贴菜单", () => popup != null && menuItems[0].Title == "粘贴到此拍");
        w.Do(() => MenuItem("粘贴到此拍"));
        w.Until("右键粘贴跟随鼠标拍格", () => designSelection.Count == 2 && designSelection[0].Time == 1000 &&
            designSelection[1].Time == 3500 && chart.Alpha!.Captions.Count == 2);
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
        w.Until("下方进度条标记打开 Timing 事件表", () => eventsTab && page == 2 && eventPosition == chart.Alpha!.Tokens[0].Position);
        w.Shot("events");
        w.Do(() => w.Click(new(154, H - 42)));
        w.Until("重复点击切换同拍事件", () => eventPosition == chart.Alpha!.Tokens[1].Position);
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
        w.Do(() => w.Click(new(Tx(0), NoteTracks.MenuHeight + 8)));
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
        PreviewHudSmoke(w);
        w.Do(() => { StartDocument(new Document(Document.Demo), null, 1); });
        w.Until("切回普通谱面释放变换", () => !onAlphaSurface && alphaSurface.Alpha == 0 && screen == null);
        string mediaRoot = Path.GetFullPath("artifacts/qa-local/TestPV");
        if (File.Exists(Path.Combine(mediaRoot, "pv.mp4")) && File.Exists(Path.Combine(mediaRoot, "track.wav")))
        {
            w.Do(() =>
            {
                var media = new Document("&title=Media\n&inote_5=(120){4}<AUDIO*(True,track.wav)><PVOVERLAY*(True,bg.png)>1," +
                    "<PVOVERLAY*(True,pv.mp4,4:1)>2,3,<AUDIO*(False)><PVOVERLAY*(False,4:1)>4,E", Path.Combine(mediaRoot, "alpha-test.txt"));
                StartDocument(media, null, 3);
                Seek(250);
            });
            w.Until("载入附加音轨与本地图片", () => alphaAudio is { IsLoaded: true, IsRunning: false }
                && Math.Abs(alphaAudio.CurrentTime - 250) < 25 && incoming.Path == "bg.png");
            w.Do(() => { Seek(750); });
            w.Until("视频叠加和图片交叉淡入", () => incoming.Movie is { FrameTime: >= 0 } &&
                outgoing.Path == "bg.png" && Math.Abs(incoming.Alpha - .5) < .02 && Math.Abs(alphaAudio!.CurrentTime - 750) < 35);
            w.Shot("media");
            w.Do(() => { rate.Value = .5; Toggle(); });
            w.Until("变速后双音轨同时播放", () => Playing && alphaAudio?.IsRunning == true && Time > 875 && Math.Abs(alphaAudio.CurrentTime - Time) < 95);
            w.Do(() => { Toggle(); rate.Value = 1; Seek(1670); });
            w.Until("关闭附加音轨与过渡", () => alphaAudio == null && incoming.Path == null && outgoing.Movie?.FrameTime >= 0);
            w.Do(() => Seek(270));
            w.Until("回拖重建媒体状态", () => alphaAudio is { IsLoaded: true, IsRunning: false } && incoming.Path == "bg.png" && outgoing.Path == null);
            w.Do(() => StartDocument(new Document(Document.Demo), null, 1));
            w.Until("换谱释放附加媒体", () => alphaAudio == null && incoming.Path == null && outgoing.Path == null);
        }
        w.Run();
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
        w.Until("Design 显示判定、连击和独立命中贴图", () => Text("Critical Perfect") && Text("FiNALE Rate") && Text("COMBO") &&
            Picture("judge_text_cPerfect") == 1 && Picture("judge_text_cPerfect_break") == 1 && previewStats.At(VisualTime).Total == 4);
        w.Until("ViewX 普通、D 键和 Break 命中各有五片，Touch 使用三组星星和光圈", () =>
            Copies("Hex_Perfect") == 10 && Copies("Star_Perfect") == 5 && Copies("TouchEffectCircle") == 1 &&
            Copies("TouchEffectStar_1") == 4 && Copies("TouchEffectStar_2") == 8 && Copies("ColorBall") == 2);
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
            Text("FiNALE Rate") && Picture("judge_text_cPerfect_break") == 1 && Text("MaiEditor   ·   AUTO"));
        w.Until("F5 同时显示 Hit、Touch 和烟花", () => Copies("Star_Perfect") == 5 && Copies("TouchEffectStar_1") == 4 && Copies("Firework") == 1);
        w.Shot("f5-judge");
        w.Do(() => Seek(320));
        w.Until("F5 触摸和文字结束后仍有烟花", () => Picture("judge_text_cPerfect") == 0 && Picture("TouchEffectCircle") == 0 &&
            Copies("Firework") == 1 && Copies("ColorBall") == 1);
        w.Shot("f5-hanabi");
        w.Do(() => Seek(1570));
        w.Until("隐藏判定信息保留左下角时间", () => !Text("Critical Perfect") && Text("MaiEditor   ·   AUTO") && Text("DX SCORE"));
        w.Do(() => Seek(3100));
        w.Until("直线末段和 DX 达成率", () => Picture("just_str_l") == 1 && Text("ACHIEVEMENT") && Text("FiNALE Rate"));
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
            w.Check(holdSlices.TryGetValue("hold_mine", out var slices) && slices.Length == 3 &&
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
