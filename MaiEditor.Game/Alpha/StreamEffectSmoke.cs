#if !ANDROID
using osuTK.Input;
using SixLabors.ImageSharp.PixelFormats;

namespace MaiEditor;

public partial class Studio
{
    void StreamEffectSmoke()
    {
        master.Value = 0;
        cfg.Muted = true;
        var w = new WindowChecks(this, "stream-effects");
        const string source = """
            &title=Alpha · Streams
            &inote_5=
            (120){4}<ROTATE*(True,25)><HS*1.5>1,
            @*{8}(240)<SV*0.75>2,<ALPHA*0.7>2,3,4, *@
            @{4}<FAKE*True>4,<ANGLE*45>5,6,
            <COLOR*FF77AA>3,4,5,6,7,8,1,2,E
            """;
        Vector2 Side(int x, int y) => new(W - x, y + NoteTracks.Bottom);
        bool Has(int id) => chart.Alpha!.Tokens.Any(t => t.Stream == id && t.Raw == "<SV*2>");
        w.Do(() =>
        {
            StartDocument(new Document(source), null, 1);
            w.Check(chart.Errors.Count == 0, string.Join(" ", chart.Errors.Select(e => e.Message)));
            Seek(500);
        });
        w.Until("默认全部，按主谱写入，启用特效", () => composeStream == allStreams && EditStream == 0 && onAlphaSurface &&
            chart.Alpha?.Streams.Length == 2 && PlaybackFor(chart) != null);
        w.Do(() => { page = 2; eventsTab = true; FilterEvents(); });
        w.Until("Timing 列表只显示标记", () => filteredEvents.Length == 2 && filteredEvents.All(AlphaClip.IsMarker));
        w.Do(() => { page = 3; Seek(500); });
        w.Until("Design 列表包含镜头和变速", () => designShelf?.ListedEffects.Count == 7 &&
            designRowsCache.Any(row => row.Type == "SV"));
        w.Shot("all");
        w.Do(() => w.Click(Side(210, 90)));
        w.Until("打开事件筛选下拉", () => popup != null && menuItems.Any(i => i.Hint == "SV"));
        w.Do(() =>
        {
            int index = menuItems.FindIndex(i => i.Hint == "SV");
            w.Click(popup!.Position + new Vector2(45, menuTop + menuRow * (index + .5f)));
        });
        w.Until("下拉筛选只影响列表", () => popup == null && designShelf?.ListedEffects is [{ Name: "SV" }] &&
            designRowsCache.Any(row => row.Type == "FAKE") && doc.Text == source);
        w.Shot("filtered");
        w.Do(() => { designShelf!.FilterDesign(); w.Click(new(203, NoteTracks.Bottom + 91)); });
        w.Do(() => w.Click(new(89, NoteTracks.Bottom + 143)));
        w.Until("全部模式新增 SV 只写入主谱", () => designShelf is { Stream: 0, Raw: "<SV*2>" } && Has(0) && !Has(1) && !Has(2) && composeStream == allStreams);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("新增主谱 SV 一次撤销", () => doc.Text == source);
        w.Do(ClearEffects);
        w.Do(() => w.Click(new(72, NoteTracks.Bottom + 30)), 270);
        w.Until("演出页可选流", () => popup is StreamBrowser);
        w.Do(() => { w.Press(Key.Number2); w.Press(Key.Enter); });
        w.Until("当前流列表仅列本流，轨道保留灰色参照", () => page == 3 && designShelf?.ListedEffects.Count == 2 &&
            designShelf.ListedEffects.All(t => t.Stream == 2) && summaryStream == 2 &&
            designHits.Any(h => InDesignStream(h.Clip.Token)) && designHits.Any(h => !InDesignStream(h.Clip.Token)));
        w.Do(() =>
        {
            var a = chart.Alpha!.Tokens.Single(t => t.Name == "FAKE");
            var b = chart.Alpha.Tokens.Single(t => t.Name == "SV");
            var pixels = new Rgba32[10];
            PaintSummaryTicks([a, b, b with { Time = 700 }, b with { Time = 300 }, a with { Time = 300 }], 1000, pixels, 10, [], 2);
            w.Check(pixels[3] == pixels[5] && pixels[5].A == 255 && pixels[7] is { A: > 0 and < 160 } grey &&
                grey.R == grey.G && grey.R == grey.B, "全曲概览本流优先，参照灰色半透明");
        });
        w.Shot("selected");
        w.Do(() => w.Click(new(89, NoteTracks.Bottom + 143)));
        w.Until("叠加流 2 新增 SV，保留其他流", () => designShelf is { Stream: 2, Raw: "<SV*2>" } && Has(2) && !Has(0) && !Has(1) && DesignTarget == 2);
        w.Shot("sv");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("可撤销，仍选原流", () => doc.Text == source && DesignTarget == 2);
        w.Do(() => { ClearEffects(); designShelf!.FilterDesign(type: "SV"); });
        w.Until("选流与指令筛选取交集", () => designShelf?.ListedEffects.Count == 0);
        w.Do(() => ChooseDesignStream(1));
        w.Until("切换后同一筛选只显示目标流事件", () => designShelf?.ListedEffects is [{ Name: "SV", Stream: 1 }] && doc.Text == source);
        w.Do(() => w.Check(DesignTime(566) == 562.5, "An explicit overlay BPM still sets its own grid"));
        w.Do(() => { cfg.ComposeEffects = false; ChooseStream(0); Seek(500); });
        w.Until("关闭特效同时跳过镜头、SV、HS 物件倍率", () => !onAlphaSurface && PlaybackFor(chart) == null &&
            chart.Notes.Any(n => n.Speed == 1.5) && Speed(chart.Notes.First(n => n.Speed == 1.5), cfg) == PreviewSpeed.Units(cfg.Speed) &&
            targets.Count > 0 && chart.Alpha!.Scroll.Count > 0);
        w.Shot("plain");
        w.Do(() => full = true);
        w.Until("全屏仍为完整演出", () => onAlphaSurface && EditMap == chart && PlaybackFor(chart) != null && alphaDisc.Rotation == -25);
        w.Do(() => { full = false; page = 3; });
        w.Until("演出不受编排选项影响", () => onAlphaSurface && designShelf != null && PlaybackFor(chart) != null);
        w.Do(() => { page = 1; ChooseStream(allStreams); });
        w.Until("返回编排自动恢复无特效", () => !onAlphaSurface && summaryStream == allStreams && !ShowReferences);
        w.Do(() => { cfg.ComposeEffects = true; w.Click(new(W - 65, 90)); });
        w.Until("分拍选择器对齐时间轴上沿并恢复完整物件模型", () => snapControl.Y == NoteTracks.MenuHeight && snapControl.Y + snapControl.Height == 120 && popup != null && onAlphaSurface && divisor == 4);
        w.Do(() => w.Move(popup!.Position + new Vector2(65, menuTop + menuRow * 2.5f)));
        w.Until("悬停只预览三连音", () => previewDivisor == 3 && divisor == 4);
        w.Shot("snap");
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消分拍预览后吸附保持不变", () => previewDivisor == null && divisor == 4 && popup == null);
        w.Do(() => w.Wheel(new(W - 63, 92), 1));
        w.Until("滚轮按常用组更新细分但不移动播放头", () => divisor == 8 && Math.Abs(Time - 500) < .1 && doc.Text == source);
        w.Do(() => w.Click(new(W - 109, 90)));
        w.Until("左箭头退到四分拍", () => divisor == 4);
        w.Do(() => w.Move(new(480, 64)));
        w.Shot("snap-common");
        w.Do(() => w.Click(new(W - 17, 110)));
        w.Until("下排按 osu! 默认切为六分拍", () => divisor == 6 && (int)beatDivisor.Group.Type == 1);
        w.Do(() => w.Click(new(W - 17, 90)));
        w.Until("上排切换十二分拍", () => divisor == 12);
        w.Shot("snap-triplets");
        w.Do(() => w.Click(new(W - 17, 110)));
        w.Until("未输入自定义数值时跳过该组", () => divisor == 4 && (int)beatDivisor.Group.Type == 0);
        w.Do(() => w.Drag(new(W - 113, 60), new(W - 63, 60)));
        w.Until("拖动原版刻度吸附到二分拍", () => divisor == 2);
        w.Do(() => beatDivisor.SetArbitraryDivisor(192));
        w.Until("保留自定义分拍上限", () => divisor == 192 && (int)beatDivisor.Group.Type == 2);
        w.Do(() => w.Click(new(W - 17, 110)));
        w.Until("自定义返回常用", () => divisor == 4);
        w.Do(() => w.Click(new(W - 109, 110)));
        w.Until("重新选择自定义记住上限", () => divisor == 192);
        void Select(string name) => InspectDesign(chart.Alpha!.Tokens.First(t => t.Name == name));
        void MenuClick(string name)
        {
            int index = menuItems.FindIndex(i => i.Title == name);
            w.Check(index >= 0, "选项 " + name);
            w.Click(popup!.Position + new Vector2(45, menuTop + menuRow * (index + .5f)));
        }
        w.Do(() => { beatDivisor.SetArbitraryDivisor(4, true); page = 3; ChooseDesignStream(allStreams); });
        w.Until("回到事件列表", () => designShelf?.ListedEffects.Count == 7);
        w.Do(() => Select("COLOR"));
        w.Until("颜色默认全部对象", () => designShelf?.Raw == "<COLOR*FF77AA>" && doc.Text == source);
        w.Do(() => w.Click(Side(280, 231)));
        w.Until("直接打开作用对象列表", () => popup != null && menuItems.Any(i => i.Title == "Hold"));
        w.Shot("targets");
        w.Do(() => MenuClick("Tap"));
        w.Until("继承原值到 Tap", () => designShelf?.Raw == "<COLOR*tap=FF77AA>");
        w.Do(() => w.Click(Side(280, 231)));
        w.Until("继续添加对象", () => popup != null);
        w.Do(() => MenuClick("Hold"));
        w.Until("多对象保持各自配置", () => designShelf?.Raw == "<COLOR*tap=FF77AA,hold=FF77AA>");
        w.Do(() => w.Click(Side(324, 357)));
        w.Until("色板仅修改当前对象", () => designShelf?.Raw == "<COLOR*tap=FF77AA,hold=FF749F>");
        w.Shot("target-colour");
        w.Do(() => w.Click(Side(178, 231)));
        w.Until("视觉模式切换菜单", () => popup != null);
        w.Do(() => MenuClick("起止值过渡"));
        w.Until("仅当前对象切换过渡", () => designShelf?.Raw == "<COLOR*tap=FF77AA,hold=(FF749F,FF749F,8:1,linear)>");
        w.Shot("transition");
        w.Do(() => w.Click(Side(280, 231)));
        w.Until("切回全部前保留多对象", () => popup != null);
        w.Do(() => MenuClick("全部"));
        w.Until("合并全部时请求确认", () => modal);
        w.Do(() => dialogs.Peek().Close());
        w.Until("取消合并后保持各自配置", () => !modal && designShelf?.Raw.Contains("tap=FF77AA,hold=") == true);
        w.Do(() => Select("ROTATE"));
        w.Until("未写参数保持原文", () => designShelf?.Raw == "<ROTATE*(True,25)>");
        w.Shot("rotate-optional");
        w.Do(() => { ClearEffects(); StartDocument(new Document("&inote_5=(120){4}<TEXT*(\"示例\")>1,2,E"), null, 3); });
        w.Until("短字幕项目", () => page == 3 && designShelf?.ListedEffects.Count == 1);
        w.Do(() => Select("TEXT"));
        w.Until("未写可选项的字幕不变", () => !doc.Dirty && designShelf?.Raw == "<TEXT*(\"示例\")>");
        w.Shot("text-optional");
        const string automation = "&inote_5=(120){4}<ROTATE*(True,25)>1,2,3,4,5,6,7,8,E";
        string grouped = "";
        AlphaClip[] Lane() => designRowsCache.Single(r => r.Type == "ROTATE").Clips;
        w.Do(() => { ClearEffects(); StartDocument(new Document(automation), null, 3); });
        w.Until("载入自动化编辑用谱面", () => designShelf?.ListedEffects is [{ Name: "ROTATE" }] && !doc.Dirty);
        w.Do(() => w.Click(Side(257, 141)));
        w.Until("选中列表中的旋转", () => designSelection is [{ Name: "ROTATE" }]);
        w.Do(() => w.Click(Side(120, 231)));
        w.Until("打开数值自动化与关闭选项", () => modal && dialogs.Peek().Card.Width == 908);
        w.Do(() =>
        {
            var card = dialogs.Peek().Card;
            void Set(int x, int y, string value) => card.Children.OfType<DialogField>().Single(f => f.X == x && f.Y == y).Text = value;
            Set(144, 125, "1");
            Set(30, 428, "0");
            Set(180, 428, "80");
            Set(180, 498, "8");
            w.InDialog(80, 230);
        }, 450);
        w.Do(() =>
        {
            var origin = (stage.Size - dialogs.Peek().Card.Size) / 2;
            w.Drag(origin + new Vector2(536, 388), origin + new Vector2(475, 331));
        });
        w.Until("拖动控制点只预览，未修改谱面", () => doc.Text == automation &&
            dialogs.Peek().Card.Children.OfType<DialogField>().Any(f => f.X == 360 && f.Y == 526 && f.Text.StartsWith("0.20")));
        w.Shot("curve-edit");
        w.Do(() => w.InDialog(810, 641));
        w.Until("八段旋转和配对关闭合入一条轨道片段", () => !modal && designSelection.Count == 1 &&
            chart.Alpha?.Tokens.Count == 10 && Lane() is [{ Length: 1000, Automation.Stop: not null }]);
        w.Do(() => { grouped = doc.Text; w.Press(Key.Escape); });
        w.Until("右侧只占一行", () => designSelection.Count == 0 && designShelf?.ListedEffects.Count == 1);
        w.Shot("curve-list");
        w.Do(() => w.Click(Side(257, 141)));
        w.Until("选中曲线可操作全部指令", () => designSelection.Count == 1 && WithMediaEnds(designSelection).Length == 10);
        w.Shot("curve-summary");
        w.Do(() => w.Click(Side(98, 322)));
        w.Until("展开可单独选中采样点", () => Lane().Length == 10 && doc.Text == grouped && WithMediaEnds(designSelection).Length == 1);
        w.Do(() => w.Click(Side(117, 231)));
        w.Until("重新折叠不影响原文", () => Lane().Length == 1 && doc.Text == grouped);
        w.Do(() => w.Click(Side(287, 321)));
        w.Until("重新编辑显示拟合值", () => modal && dialogs.Peek().Card.Width == 908);
        w.Do(() => w.InDialog(810, 641), 420);
        w.Until("重新生成前确认覆盖", () => dialogs.Count == 2 && doc.Text == grouped);
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => w.Press(Key.Escape));
        w.Until("两次取消保留原曲线", () => !modal && doc.Text == grouped);
        w.Do(() => w.Press(Key.Delete));
        w.Until("整组删除不留关闭事件，音符不受影响", () => chart.Alpha?.Tokens.Count is null or 0 && chart.Notes.Count == 8);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("整组删除一次撤销", () => doc.Text == grouped && Lane().Length == 1);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("整条曲线一次撤销", () => doc.Text == automation);
        w.Do(() => w.Press(Key.Y, true));
        w.Until("重新载入已生成的曲线", () => doc.Text == grouped && Lane() is [{ Resizable: true }]);
        void DragTail(int offset, string name = "ROTATE")
        {
            var hit = designHits.Single(h => h.Clip.Token.Name == name && h.Clip.Automation != null);
            w.Check(hit.EndsHere, "曲线尾端手柄可见");
            var point = new Vector2(hit.Right - 3, hit.Y);
            w.Drag(point, point + new Vector2(Tx(offset) - Tx(0), 0));
        }
        w.Do(() => DragTail(500));
        w.Until("拖动已生成曲线的尾端延长，关闭点随动", () => !modal && designSelection.Count == 1 &&
            Lane() is [{ Length: 1500, Automation.Stop.Time: 1500, Automation.EventCount: 10 }]);
        w.Shot("curve-stretch");
        w.Do(() => DragTail(-750));
        w.Until("曲线缩短后仍选中整条", () => designSelection.Count == 1 &&
            Lane() is [{ Length: 750, Automation.Stop.Time: 750, Automation.EventCount: 10 }]);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("一次撤销缩短", () => Lane() is [{ Length: 1500 }]);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("一次撤销延长，原始文本完全还原", () => doc.Text == grouped && Lane() is [{ Length: 1000 }]);
        const string conflict = "&inote_5=(120){4}<SV*0>1,<SV*1>2,<SV*2>3,<SV*0.5>4,5,6,E";
        w.Do(() => { ClearEffects(); StartDocument(new Document(conflict), null, 3); });
        w.Until("三点 SV 曲线和独立手写事件", () => designShelf?.ListedEffects.Count == 2 &&
            designHits.Any(h => h.Clip.Automation != null && h.EndsHere));
        w.Do(() => DragTail(1000, "SV"));
        w.Until("延长覆盖同流事件前确认，预览尚未写入", () => modal && doc.Text == conflict &&
            chart.Alpha?.Tokens.Count == 4);
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消覆盖保留独立事件", () => !modal && doc.Text == conflict && !doc.Dirty);
        w.Do(() => DragTail(1000, "SV"));
        w.Until("再次拖动仍提示冲突", () => modal && doc.Text == conflict);
        w.Do(() => w.InDialog(643, 217), 400);
        w.Until("确认覆盖后只替换同类事件并保留所有音符", () => !modal && chart.Notes.Count == 6 &&
            chart.Alpha?.Tokens.Count == 3 && designHits.Any(h => h.Clip is { Length: 2000, Automation: not null }));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤销覆盖还原手写事件和原曲线", () => doc.Text == conflict && chart.Alpha?.Tokens.Count == 4);
        const string precise = "&inote_5=(140){4}<SV*1>1,2,3,4,5,E";
        w.Do(() => { ClearEffects(); StartDocument(new Document(precise), null, 3); });
        w.Until("载入循环小数拍长", () => designShelf?.ListedEffects is [{ Name: "SV" }] && !doc.Dirty);
        w.Do(() => EditAutomation(chart.Alpha!.Tokens.Single(), ""));
        w.Until("打开 SV 曲线", () => modal && dialogs.Peek().Card.Width == 908);
        w.Do(() =>
        {
            var fields = dialogs.Peek().Card.Children.OfType<DialogField>();
            fields.Single(f => f.X == 180 && f.Y == 428).Text = "2";
            fields.Single(f => f.X == 180 && f.Y == 498).Text = "4";
            w.InDialog(810, 641);
        }, 420);
        w.Until("未编辑的曲线时长沿用完整拍长", () => !modal && chart.Cells.Count == 5 &&
            chart.Alpha?.Tokens.Count == 4 && chart.Alpha.Tokens.All(t => t.Raw.Contains("0.428571429,linear")));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("精确拍长曲线一次撤销", () => doc.Text == precise);
        w.Do(() =>
        {
            const string shift = "&inote_5=(150){4}@*{4},,<TVNOISE*(False,8:1)>,*@1,{24},(300){8},(150){16}2,3,4,5,E";
            StartDocument(new Document(shift), null, 3);
            beatDivisor.SetArbitraryDivisor(4, true);
            ChooseDesignStream(1);
            var effect = chart.Alpha!.Tokens.Single(t => t.Name == "TVNOISE");
            double target = DesignTime(effect.Time);
            w.Check(Math.Abs(target - 2300d / 3) < .001, $"Overlay snaps to the shifted main sixteenth: {target}");
            string moved = AlphaEditing.Write(body, chart, target, 1, effect.Raw, effect);
            var parsed = new Codec().Parse(moved);
            w.Check(parsed.Errors.Count == 0 && Math.Abs(parsed.Alpha!.Tokens.Single(t => t.Name == "TVNOISE").Time - target) < .001 &&
                chart.Notes.Select(n => n.Time).SequenceEqual(parsed.Notes.Select(n => n.Time)), "Reparse keeps the snapped effect and main notes aligned");
            ChooseStream(1);
            w.Check(timingChanges.SequenceEqual(NoteTracks.TimingChanges(chart)) && Math.Abs(Snap(800) - target) < .001,
                $"Compose inherits both main tempo markers and the Design grid: {timingChanges.Length} changes, {Snap(800)} ms");
            w.Check(Math.Abs(Snap(460) - 1400d / 3) < .001, "Snap to the upcoming tempo instead of a phantom tick");
            Seek(400);
            Step(1);
            w.Check(Math.Abs(Time - 1400d / 3) < .01, "Forward step stops at the short tempo segment");
            Step(-1);
            w.Check(Math.Abs(Time - 400) < .01, "Reverse step returns to the previous visible tick");
        });
        const string on = "<ROTATE*(True,30,0.25,True)>", off = "<ROTATE*(False,True)>";
        string OverlayPair(string overlay, string main) => $"(120){{4}}@*{{4}}{on},,{overlay}{off},,,*@1,2,{main}3,4,5,6,E";
        foreach (var (sourceBody, stream, head, originalTail, cursor, target, label) in new[]
        {
            (OverlayPair("", "(240)"), 1, 0d, 1000d, 1312.5, 1312.5, "inherited"),
            (OverlayPair("(240)", ""), 1, 0d, 1000d, 1312.5, 1312.5, "explicit"),
            (OverlayPair("(240)", ""), allStreams, 0d, 1000d, 1375d, 1375d, "all-streams"),
            ($"(120){{#0.124}},{{#0.000995}}{on},{{4}}1,,{off},,,E", 0, 124d, 1124.995, 125d, 250d, "adjacent cell"),
        })
        {
            string resize = "&inote_5=" + sourceBody;
            string? preview = null;
            bool AtTail(double end) => AlphaAutomation.Recognize(chart) is [{ IsPair: true, Stop: not null } run] &&
                run.Anchor.Time == head && run.Anchor.Stream == (stream == 0 ? 0 : 1) && run.Anchor.Raw == on &&
                run.Stop.Raw == off && Math.Abs(run.Stop.Time - end) < .001;
            w.Do(() =>
            {
                StartDocument(new Document(resize), null, 3);
                ChooseDesignStream(stream);
                Seek(500);
            });
            w.Until($"{label}: paired tail is visible", () => AtTail(originalTail) &&
                designHits.Any(h => h is { EndsHere: true, Clip.Automation.IsPair: true }));
            w.Do(() =>
            {
                var hit = designHits.Single(h => h.Clip.Automation is { IsPair: true });
                w.Move(new(hit.Right - 8, hit.Y));
                w.MouseState(MouseButton.Left, true);
                w.Check(designDrag is { Resize: true }, $"{label}: grab the tail off-center");
                w.Move(new(Tx(cursor), hit.Y));
                preview = designDrag?.Preview;
                w.Check(AtTail(target) && doc.Text == resize && preview != null,
                    $"{label}: cursor at {cursor} ms previews the legal {target} ms tail without committing");
            });
            if (label == "inherited") w.Shot("resize-on-ruler");
            if (label == "adjacent cell") w.Shot("resize-minimum");
            w.Do(() => w.MouseState(MouseButton.Left, false));
            w.Until($"{label}: mouse-up commits the same tail", () => designDrag == null && AtTail(target) && body == preview);
            w.Do(() => w.Press(Key.Z, true));
            w.Until($"{label}: one undo restores the original tail", () => AtTail(originalTail) && doc.Text == resize);
        }
        string rotation = "";
        string[] batches = [];
        string[] Batches() => chart.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent).GroupBy(t => t.Time)
            .Select(g => string.Concat(g.Select(t => t.Raw))).ToArray();
        w.Do(() =>
        {
            const string rotationBody = "(120){4}<ROTATE*(True,30,0.25,True)><SV*tap=1>1,2,(240)3,4,5,6,7,8,1,2,3,4,E";
            var codec = new Codec();
            var map = codec.Parse(rotationBody, 0);
            var effect = new AlphaAutomation(map, map.Alpha!.Tokens.Single(t => t.Name == "ROTATE"));
            string text = effect.Prepare(new(2000, true, effect.Fields[0] with { Start = 80, End = 0 },
                AutomationCurve.InOut, 32)).Apply(rotationBody, 0);
            map = codec.Parse(text, 0);
            var speed = new AlphaAutomation(map, map.Alpha!.Tokens.Single(t => t.Name == "SV"));
            rotation = "&inote_5=" + speed.Prepare(new(1999.984, false, speed.Fields[0] with { Start = 1, End = 3 },
                AutomationCurve.InOut, 8)).Apply(text, 0);
            StartDocument(new Document(rotation), null, 3);
            ChooseDesignStream(0);
            batches = Batches();
        });
        bool MovedCurves(double time) => AlphaAutomation.Recognize(chart).OrderBy(r => r.Anchor.Name).ToArray() is
            [{ SegmentCount: 32, Stop: not null } rotate, { SegmentCount: 8, Stop: null }] &&
            Math.Abs(rotate.Anchor.Time - time) < Cell.MinimumStepMs &&
            Batches().SequenceEqual(batches);
        w.Until("Both generated curves are folded", () => MovedCurves(0) &&
            designHits.Any(h => h.Clip.Automation is { SegmentCount: 32 }));
        w.Do(() =>
        {
            var hit = designHits.First(h => h.Clip.Automation is { SegmentCount: 32 });
            var point = new Vector2(hit.Left + 5, hit.Y);
            SetDesignSelection(AlphaAutomation.Recognize(chart).Select(r => r.Anchor));
            w.Check(StartDesignDrag(point), "Start a shared-cell multi-curve drag");
            MoveDesign(point + new Vector2(Tx(1062.5) - Tx(0), 0));
            w.Check(MovedCurves(1062.5) && doc.Text == rotation && designDrag?.Moved.Count == 2,
                "Preview keeps both curves folded and selected without changing the document");
            EndDesignDrag();
        });
        w.Until("Commit keeps both curves and their selection", () => MovedCurves(1062.5) && doc.Text != rotation && designSelection.Count == 2);
        w.Do(() =>
        {
            Seek(0);
            w.Check(DesignCommand(Cmd.MoveHere), "Return the same selection using Move Here");
        });
        w.Until("The return keeps both curves folded and selected", () => MovedCurves(0) && designSelection.Count == 2);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("One undo restores the first move", () => MovedCurves(1062.5));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("One undo restores the original curve", () => doc.Text == rotation);

        string sampled = "";
        bool SampledAt(double time) => AlphaAutomation.Recognize(chart).OrderBy(r => r.Anchor.Name).ToArray() is
            [{ SegmentCount: 32, Stop: not null } rotate, { SegmentCount: 16, Stop: not null } shake] &&
            Math.Abs(rotate.Anchor.Time - time) < Cell.MinimumStepMs && rotate.Anchor.Time == shake.Anchor.Time &&
            Batches().SequenceEqual(batches);
        w.Do(() =>
        {
            const string sampledBody = "(120){4}<SHAKE*(True,0.5,12,30,0.25)><ROTATE*(True,30,0.25,True)>1,2,(240)3,4,5,6,7,8,1,2,3,4,E";
            var codec = new Codec();
            var map = codec.Parse(sampledBody);
            var shake = new AlphaAutomation(map, map.Alpha!.Tokens.Single(t => t.Name == "SHAKE"));
            var frequency = shake.Fields.Single(f => f.Label == "频率") with { Start = 1, End = 60 };
            string text = shake.Prepare(new(2000, true, frequency, AutomationCurve.InOut, 16)).Apply(sampledBody, 0);
            map = codec.Parse(text);
            var rotate = new AlphaAutomation(map, map.Alpha!.Tokens.Single(t => t.Name == "ROTATE"));
            sampled = "&inote_5=" + rotate.Prepare(new(1999.978, true, rotate.Fields[0] with { Start = 0, End = 80 },
                AutomationCurve.InOut, 32)).Apply(text, 0);
            StartDocument(new Document(sampled), null, 3);
            ChooseDesignStream(0);
            Seek(0);
            batches = Batches();
        });
        w.Until("Sampled and seconds runs start folded in 42 cells", () => SampledAt(0) && batches.Length == 42 &&
            designHits.Any(h => h.Clip.Automation is { SegmentCount: 32 }));
        w.Do(() =>
        {
            var hit = designHits.First(h => h.Clip.Automation is { SegmentCount: 32 });
            var point = new Vector2(hit.Left + 5, hit.Y);
            SetDesignSelection(AlphaAutomation.Recognize(chart).Select(r => r.Anchor));
            w.Check(WithMediaEnds(designSelection).Length == 52 && StartDesignDrag(point), "Drag all 52 commands by their two folded anchors");
            MoveDesign(point + new Vector2(Tx(1062.5) - Tx(0), 0));
            w.Check(SampledAt(1062.5) && doc.Text == sampled && designDrag?.Moved.Count == 2,
                "Preview keeps both runs folded without writing the document");
            EndDesignDrag();
        });
        w.Until("Commit keeps the two selected runs folded", () => SampledAt(1062.5) && doc.Text != sampled && designSelection.Count == 2);
        w.Do(() => StartDocument(new Document(doc.ExportText()), null, 3));
        w.Until("Reopening the export retains both runs and all 42 ordered cells", () => SampledAt(1062.5));
        w.Do(() =>
        {
            SetDesignSelection(AlphaAutomation.Recognize(chart).Select(r => r.Anchor));
            Seek(0);
            w.Check(WithMediaEnds(designSelection).Length == 52 && DesignCommand(Cmd.MoveHere), "Return all 52 commands after reopening");
        });
        w.Until("Both reopened anchors move back with all their members", () => SampledAt(0) && designSelection.Count == 2);

        foreach (var (cells, duration, target) in new[] {
            ("2,3,4,5,(180){#1.999989}6,{#0.000017},{4}7,8", 1999.992, 2500d),
            ("2,3,4,5,(150.002){32}6,7,8", 2000d, 2500 + 3750 / 150.002) })
        {
            bool ShakeAt(double time) => AlphaAutomation.Recognize(chart) is
                [{ SegmentCount: 16, Stop: not null, EventCount: 18 } run] &&
                Math.Abs(run.Anchor.Time - time) < Cell.MinimumStepMs && Batches().SequenceEqual(batches);
            w.Do(() =>
            {
                string source = $"(120){{4}}<SHAKE*(True,0.5,12,30,0.25)>1,{cells},1,2,3,4,E";
                var map = new Codec().Parse(source);
                var effect = new AlphaAutomation(map, map.Alpha!.Tokens.Single());
                var field = effect.Fields.Single(f => f.Label == "频率") with { Start = 1, End = 60 };
                sampled = "&inote_5=" + effect.Prepare(new(duration, true, field, AutomationCurve.InOut, 16)).Apply(source, 0);
                StartDocument(new Document(sampled), null, 3);
                ChooseDesignStream(0);
                beatDivisor.SetArbitraryDivisor(16, true);
                Seek(0);
                batches = Batches();
            });
            w.Until($"SHAKE starts folded in 17 cells before moving to {target:F3}", () => ShakeAt(0) && batches.Length == 17 &&
                designHits.Any(h => h.Clip.Automation is { SegmentCount: 16 }));
            w.Do(() =>
            {
                var hit = designHits.First(h => h.Clip.Automation is { SegmentCount: 16 });
                var point = new Vector2(hit.Left + 5, hit.Y);
                SetDesignSelection([hit.Clip.Token]);
                w.Check(StartDesignDrag(point), "Drag SHAKE by its folded anchor");
                MoveDesign(point + new Vector2(Tx(target) - Tx(0), 0));
                w.Check(ShakeAt(target) && doc.Text == sampled && designDrag?.Moved.Count == 1,
                    "SHAKE preview keeps all 18 commands folded without writing the document");
                EndDesignDrag();
            });
            w.Until("Commit retains the entire selected SHAKE run", () => ShakeAt(target) && doc.Text != sampled && designSelection.Count == 1);
            w.Do(() => StartDocument(new Document(doc.ExportText()), null, 3));
            w.Until("Reopened SHAKE stays folded at the destination", () => ShakeAt(target));
            w.Do(() =>
            {
                SetDesignSelection([AlphaAutomation.Recognize(chart).Single().Anchor]);
                Seek(0);
                w.Check(WithMediaEnds(designSelection).Length == 18 && DesignCommand(Cmd.MoveHere), "Return all 18 SHAKE commands after reopening");
            });
            w.Until("The reopened SHAKE anchor moves the entire curve back", () => ShakeAt(0) && designSelection.Count == 1);
        }

        w.Do(() =>
        {
            const string source = "(120){4}\n@{#2.49999}1,{#0.00002},{4}2,3,4,5,6,7,8,\n" +
                "1,2,3,4,5,(180)<SHAKE*(True,0.5,12,30,0.25)>6,7,8,1,2,3,4,E";
            var map = new Codec().Parse(source);
            var model = new AlphaAutomation(map, map.Alpha!.Tokens.Single(t => t.Name == "SHAKE"));
            var field = model.Fields.Single(f => f.Label == "频率") with { Start = 1, End = 60 };
            StartDocument(new Document("&inote_5=" + model.Prepare(new(2000, true, field, AutomationCurve.InOut, 16)).Apply(source, 0)), null, 3);
            ChooseDesignStream(0);
            Seek(2500);
            Select("SHAKE");
        });
        w.Until("Inspector starts with the main SHAKE curve selected", () => designSelection is [{ Time: 2500, Stream: 0 }]);
        w.Do(() => w.Click(Side(90, 90)));
        w.Until("Inspector opens the stream picker", () => dialogs.TryPeek(out var menu) && menu.Card.Children.OfType<StreamBrowser>().Any());
        w.Do(() => { w.Press(Key.Number1); w.Press(Key.Enter); });
        w.Until("Inspector follows the placed 2499.99 ms anchor and retains all 18 commands", () => DesignTarget == 1 &&
            designSelection is [{ Time: 2499.99, Stream: 1 }] && WithMediaEnds(designSelection).Length == 18);
        w.Do(() => w.Press(Key.Delete));
        w.Until("Deleting the retained selection removes the full transferred curve", () => !chart.Alpha!.Tokens.Any(AlphaClip.IsDesignEvent));
        w.Run();
    }
}
#endif
