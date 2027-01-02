using MajdataCore;
using MajdataEdit;
using MaiEditor;

internal static class AlphaTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        Chart Read(string text, double offset = 0)
        {
            var chart = codec.Parse(text, offset);
            check(chart.Errors.Count == 0, text + " " + string.Join(" / ", chart.Errors.Select(e => e.Message)));
            return chart;
        }

        NoiseTests.Run(check);
        SimaiSyntaxTests.Run(check);
        MeasureFormatTests.Run(check);
        AlphaPropertyTests.Run(check);
        AutomationTests.Run(check);
        var trailScreen = new AlphaScreen(Read("(120){4},,<TRAIL*(True,1)>,<TRAIL*(False)>,E").Alpha!);
        foreach (var (t, ready, value) in new[] { (499, false, 0), (500, true, 0), (1050, true, 1),
            (1560, false, 0), (900, true, 0), (0, false, 0) })
        {
            trailScreen.Seek(t);
            check(trailScreen.PrepareTrail == ready && trailScreen.Value("Trail") == value,
                "残影半秒预热窗支持跳转和回拖 " + t);
        }
        var flipScreen = new AlphaScreen(Read("(120){4}<FLIP*(True,45,False)>,<FLIP*(True,0,True)>,<FLIP*(False)>,E").Alpha!);
        flipScreen.Seek(0);
        var reflected = AlphaScreen.MirrorPoint(new(6, 4), flipScreen.ScreenMirrorAxis);
        check((reflected - new System.Numerics.Vector2(-4, -6)).Length() < .0001,
            "以屏幕中心为原点按像素反射，Y 轴向下");
        flipScreen.Seek(503);
        check(flipScreen.ScreenMirrorAxis == default && flipScreen["Flip"].Event?.flipNotesOnly == true, "仅镜像物件");
        flipScreen.Seek(1003);
        check(flipScreen.ScreenMirrorAxis == default && flipScreen["Flip"].Event == null, "解除镜像");
        // 参考版 0.6.2，1280 × 800，0.5 秒起 30 fps。由四个判定圈边界的中点测得。
        var shake = new AlphaScreen(Read("(120){4}<SHAKE*(True,1,18)>1,,,,,,2,E").Alpha!);
        (float X, float Y)[] offsets =
        [
            (19f, -3f), (-0.5f, 20.5f), (-27f, -11f), (-6.5f, 3f), (14f, -11f),
            (-13.5f, 16f), (-5.5f, 0f), (2.5f, 16f), (-16.5f, -11f), (-4.5f, -24.5f),
            (33.5f, -3f), (8.5f, -3.5f), (7f, 15.5f), (13.5f, 19.5f), (-38.5f, -3f),
            (-13.5f, -10.5f), (11.5f, -19f), (-27f, 11.5f), (-43.5f, 2f), (-33f, -31.5f),
            (-13.5f, -3f), (-47f, 29f), (-10.5f, 7f), (2.5f, 11f), (20f, 35.5f),
            (10f, 2.5f), (14.5f, 2.5f), (17f, 19.5f), (21.5f, 14f), (12f, -17.5f),
            (19f, 8.5f), (10f, 0.5f), (-6.5f, -6f), (6f, 5.5f), (7.5f, -10f),
            (33.5f, 2.5f), (-10f, -2.5f), (15f, -25.5f), (-38.5f, 4.5f), (-1.5f, -1.5f),
            (4.5f, -10.5f), (6f, -10.5f), (6f, 3.5f), (-29.5f, -15f), (9.5f, -2f),
        ];
        for (int i = 0; i < offsets.Length; i++)
        {
            shake.Seek(500 + i * 1000d / 30);
            var delta = shake.ShakeOffset * new System.Numerics.Vector2(1280, -800)
                - new System.Numerics.Vector2(offsets[i].X, offsets[i].Y);
            check(delta.Length() < .5f, $"抖动第 {i} 帧圆心偏差 {delta}");
        }
        shake.Seek(500);
        var direction = new AlphaScreen(Read("(120){4}<SHAKE*(True,1,18,90)>,,<SHAKE*(False)>,E").Alpha!);
        direction.Seek(500);
        check(Math.Abs(direction.ShakeOffset.X) < .00001 && Math.Abs(direction.ShakeOffset.Y - shake.ShakeOffset.X) < .00001,
            "指定角度后沿同一噪声路径投影");
        direction.Seek(1010);
        check(direction.ShakeOffset == default, "关闭抖动立即复位");
        int examples = 0;
        foreach (var cmd in AlphaCommandGrammar.Commands)
        {
            var list = AlphaCommandExamples.Examples(cmd.name).Split(" / ", StringSplitOptions.RemoveEmptyEntries);
            check(list.Length > 0, cmd.name + " 至少有一份模板");
            foreach (string sample in list)
            {
                var chart = codec.ParseAlpha("(150){8}" + sample + "1,2,E");
                check(chart.Errors.Count == 0, sample + " " + string.Join(" / ", chart.Errors.Select(e => e.Message)));
                check(chart.Alpha!.Tokens.Single().Command == cmd && chart.Notes.Count == 2, sample + " 指令归属");
                var args = AlphaArgument.Parse(sample);
                check(args.Count > 0 && args.All(p => p.Replace(sample, p.Value) == sample), "属性编辑保留原文 " + sample);
                foreach (var eventClip in AlphaClip.Read(chart).Where(c => c.Resizable && !c.MediaOn))
                {
                    string resized = eventClip.Resize(1050, 8);
                    check(codec.ParseAlpha("(150){8}" + resized + "1,2,E").Errors.Count == 0, "拖动时长可回读 " + resized);
                }
                if (args[0].Label == "模式" && args[0].Options.Contains("False") && args[0].Options.Contains("True"))
                {
                    foreach (var mode in args[0].Options)
                    {
                        string output = AlphaModes.Switch(sample, mode);
                        var reloaded = Read("(150){8}" + output + "1,2,E");
                        check(reloaded.Alpha!.Tokens.Single().Name == cmd.name &&
                              AlphaArgument.Parse(output)[0].Value == mode, "模式转换合法 " + output);
                        check(AlphaModes.Switch(output, args[0].Value, sample) == sample, "模式来回切换恢复原值 " + sample);
                    }
                }
                examples++;
            }
        }
        Console.WriteLine($"Alpha 指令 {AlphaCommandGrammar.Commands.Count} 类，示例 {examples} 条");

        foreach (var input in new[] { "<TEXT*(\"无坐标\")>", "<TEXT*(\"测试, =\",2.5,0.8)>", "<TEXT*(\"空位\",,)>",
            "<TEXT*(\"位置\",1,x=0.2,origin=Center)>", "<TEXT*(\"反序\",y=0.1,x=0.35,font=Allerta)>",
            "<TEXT*(\"空位\",)>", "<MOVE*(True,0.5,-0.3,4:1,True)>", "<MOVE*(Instant,0,0,2:1,False)>" })
        {
            var t = Read("(120){4}" + input + "1,E").Alpha!.Tokens.Single();
            var at = AlphaCoordinate.Read(t)!;
            string output = at.At(.25, -.375);
            var translated = Read("(120){4}" + output + "1,E").Alpha!.Tokens.Single();
            var position = AlphaCoordinate.Read(translated)!;
            check(position is { X: .25, Y: -.375 } && position.Move == at.Move && position.Center == at.Center,
                "拖动坐标不改其他参数 " + output);
        }

        AlphaAnchor a1 = new(1, 1, "A1", 1), b3 = new(3, 3, "B3", .42f), e5 = new(5, 5, "E5", .75f), k7 = new(7, 7, "A7", 1);
        void Stroke(AlphaTool tool, AlphaAnchor[] points, string expected)
        {
            string result = AlphaStroke.Build(tool, points, "4:1", skin: "skin/head.png");
            check(result == expected, "图形工具自动生成 " + expected + " 实际 " + result);
            var chart = Read("(120){4}" + result + ",E");
            check(chart.Notes.Single().Raw == result, "回读扩展手势 " + result);
            check(AlphaStroke.ToolFor(chart.Notes.Single()) == tool, "扩展物件时间轴分类 " + result);
        }
        Stroke(AlphaTool.DTap, [a1], "1d");
        Stroke(AlphaTool.DHold, [k7], "7dh[4:1]");
        Stroke(AlphaTool.DSlide, [a1, e5], "1d-5d[4:1]");
        Stroke(AlphaTool.TouchSlide, [b3, e5, a1], "B3-E5-A1[4:1]");
        Stroke(AlphaTool.Code, [a1, b3, e5, k7], "1B3A5K7[4:1]");
        Stroke(AlphaTool.Orbit, [a1, b3 with { Shape = "Q" }, k7], "1Q37[4:1]");
        Stroke(AlphaTool.Reverse, [a1, e5 with { Shape = "rq", Target = 1 }], "1rq5[4:1]");
        Stroke(AlphaTool.Loops, [a1, e5 with { Shape = ">>", Target = 1 }], "A1>>E5[4:1]");
        Stroke(AlphaTool.Noise, [e5], "XE5[4:1]");
        Stroke(AlphaTool.Borrow, [a1, e5 with { Target = 1 }, k7], "1~[5-7[4:1]]");
        Stroke(AlphaTool.Radius, [e5], "E5~[3.6]");
        Stroke(AlphaTool.Skin, [a1], "1~[skin/head.png]");
        var glyphs = Read("(120){4}D1,1,1h[4:1],1p5[4:1],1pp5[4:1],1d$,1dQ05d[8:1],4d-E1-B3[8:1],XD1,1~[5-7[8:1]],E");
        check(glyphs.Notes.Select(AlphaStroke.ToolFor).SequenceEqual(new AlphaTool?[]
        {
            null, null, null, null, null, AlphaTool.DTap, AlphaTool.Orbit, AlphaTool.TouchSlide, AlphaTool.Noise, AlphaTool.Borrow
        }), "普通 D 区、标准滑条、强制星、半键复合路径和无头继承分别识别");

        foreach (var name in new[] { "INNERBRIGHTNESS", "OUTERBRIGHTNESS" })
        {
            var brightness = AlphaArgument.Parse($"<{name}*(0.45,4:1)>")[0];
            check(brightness.Kind == AlphaValueKind.Number && brightness.Options.Length == 0 &&
                brightness.StepValue(1) == "0.5" && brightness.StepValue(-1) == "0.4", "暗度为数值 " + name);
            check(AlphaArgument.Parse($"<{name}*(0)>")[0].StepValue(-1) == "0" &&
                AlphaArgument.Parse($"<{name}*(1)>")[0].StepValue(1) == "1", "暗度范围 " + name);
            check(AlphaArgument.Parse($"<{name}*(Default,0.2)>")[0].Options.Length == 0, "恢复默认后可继续拖动 " + name);
        }
        check(AlphaModes.Switch("<GLITCH*(True,0.72,4:1)>", "False") == "<GLITCH*(False,4:1)>",
            "关闭故障时删除强度并保留过渡");
        check(AlphaModes.Switch("<MOVE*(True,0.3,-0.2,4:1,True)>", "Instant") == "<MOVE*(Instant,0.3,-0.2,4:1,True)>",
            "模式转换保留 MOVE 的坐标与视频标记");
        const string timeline = "(120){4}<TEXT*(\"Hello, world\",x=0.4,origin=Center)><ROTATE*(Instant,30,8:1,True)>" +
            "<NEON*(0.1,0.3,0.15,1)><AUDIO*(True,bgm.wav)>1,2,<AUDIO*(False)>3,4,E";
        var tracks = Read(timeline);
        var clips = AlphaClip.Read(tracks);
        check(clips.Length == 5 && clips[0].Caption == "Hello, world" &&
            clips[0].Resize(490, 4) == "<TEXT*(\"Hello, world\",4:1,x=0.4,origin=Center)>", "省略时长的字幕保留命名字段");
        check(clips[1].Resize(735, 4) == "<ROTATE*(Instant,30,8:3,True)>", "旋转末尾布尔值与持续时间分离");
        check(clips[2].Resize(1000, 4) == "<NEON*(0.1,8:3,0.15,1)>", "包络拖尾保留渐入渐出");
        check(clips[3].Length == 1000 && clips[3].Stop != null, "配对媒体状态");
        var moving = clips.Take(3).Select(c => c.Token).ToArray();
        string multiple = AlphaEditing.EditEvents(timeline, tracks, 0, moving, 500);
        var groupResult = Read(multiple);
        check(groupResult.Alpha!.Tokens.Where(t => t.Time == 500).Select(t => t.Raw).SequenceEqual(moving.Select(t => t.Raw)),
            "多选移动保持同拍指令的先后次序");
        var deleted = Read(AlphaEditing.EditEvents(timeline, tracks, 0, moving, remove: true));
        check(deleted.Alpha!.Tokens.Count == 2 && deleted.Notes.Count == 4, "多选删除保留其他事件和音符");
        var restoredEvents = AlphaEditing.PasteEvents(AlphaEditing.EditEvents(timeline, tracks, 0, moving, remove: true),
            deleted, 0, moving, 500);
        check(restoredEvents == multiple, "剪切粘贴与整组平移一致");
        const string manyRaw = "<NEON*(True,0.5)>";
        string many = "(120){16}" + string.Concat(Enumerable.Repeat(manyRaw + "1,", 256)) + new string(',', 256) + "E";
        var manyChart = Read(many);
        var manyPaste = Read(AlphaEditing.PasteEvents(many, manyChart, 0, manyChart.Alpha!.Tokens, 32000));
        check(manyPaste.Alpha!.Tokens.Count == 512 && manyPaste.Notes.Count == 256 &&
            manyPaste.Alpha.Tokens[^1].Time == 63875, "批量粘贴完整覆盖后半段拍格");
        var cropped = Read(clips[3].Write(timeline, tracks, 0, 0, 500, 4, true));
        check(AlphaClip.Read(cropped).Single(c => c.MediaOn).Length == 500 && cropped.Notes.Count == 4, "改变音轨长度不移动物件");
        var shifted = Read(clips[3].Write(timeline, tracks, 0, 500, 1000, 4, false));
        check(AlphaClip.Read(shifted).Single(c => c.MediaOn) is { Start: 500, Length: 1000 }, "音轨成对移动");

        foreach (string raw in new[]
        {
            "1d", "6dbh[8:1]", "1d-5d[8:1]", "4d-E1-B3[8:1]", "1rp5[8:1]", "3rq7[8:1]",
            "1Q85[8:1]", "1dQ05d[8:1]", "A1P9A5[8:1]", "1P5A8-B4[8:1]", "A1>>B4[8:1]",
            "A1pB4[8:1]", "B2qqE7[4:1]", "1A3B5K7[8:1]", "5Q9A1P98CQ49K5[8:1]",
            "1dA3K5d[8:1]", "A1A3KB4[8:1]", "B1CKE5[8:1]", "1~[5-7[8:1]]",
            "XD1[8:1]", "XC", "A1~[2.8]", "1~[head.png]-5~[rail.png][4:1]", "1~[skins/head.png]",
            "A1~[touch.png]-E5~[slide.png][4:1]", "1d-5[4:1]*-7[8:1]"
        })
        {
            string text = "(120){4}" + raw + "/8,E";
            var chart = Read(text);
            var n = chart.Notes[0];
            check(chart.Notes.Count == 2 && n.Alpha != null && n.Raw == raw && n.Position == 8, "物件映射 " + raw);
            string mirror = Edits.Transform(n.Raw, 0, true);
            check(Edits.Transform(mirror, 0, true) == n.Raw, "扩展物件镜像可逆 " + raw + " → " + mirror);
            check(Edits.Transform(Edits.Transform(raw, 1, false), -1, false) == raw, "扩展物件旋转可逆 " + raw);
            foreach (var slide in n.Slides)
            {
                var geometry = new Geometry(slide);
                check(geometry.Length > .1 && geometry.Bars.Count > 0, "轨迹有效 " + raw);
                check(System.Numerics.Vector2.Distance(geometry.Point(0), Geometry.Pad(slide.Parts[0].Alpha!.start)) < .001 &&
                      System.Numerics.Vector2.Distance(geometry.Point(1), Geometry.Pad(slide.Parts[^1].Alpha!.end)) < .001,
                    "轨迹端点 " + raw);
                check(geometry.Bars.All(b => double.IsFinite(b.Progress) && float.IsFinite(b.Angle)), "箭头朝向 " + raw);
            }
            check(Edits.Replace(text, n, "2") == "(120){4}2/8,E", "单物件替换 " + raw);
        }
        var skin = Read("(120){4}1d~[images/1b.png]-5~[bar3.png][4:1],E").Notes.Single();
        check(Codec.SetFlag(skin, 'b', true) == "1d~[images/1b.png]b-5~[bar3.png][4:1]", "加 Break 保留 D 键和贴图");
        check(SlideTiming.SetDelay(skin, 0, 250, 500).EndsWith("[bar3.png][0.25##4:1]"), "后置调整跳过贴图");
        check(SlideTiming.ResizeTail(skin, 0, 500, 500, 4) == "1d~[images/1b.png]-5~[bar3.png][16:8]", "滑尾调整跳过贴图");
        check(Edits.Transform(skin.Raw, 1, false) == "2d~[images/1b.png]-6~[bar3.png][4:1]", "旋转不改贴图路径");
        check(Edits.Transform("1P93Q27K5[8:1]", 0, true) == "8Q97P83K4[8:1]", "SlideCode 轨道镜像");
        var motion = Read("(120){4}<HS*2><SV*tap=0.5><SPAWN*2><DESTROY*4><COLOR*FF0000>," +
            "<SIZE*tap=(2,0.5)><ALPHA*0.8><ANGLE*45>,1,<COLORV*00FF00>,<COLORV*NULL>2,E");
        var clock = new AlphaPlayback(motion);
        Note first = motion.Notes.First();
        var visible = clock.Position(first, 950);
        check(Math.Abs(visible.Radius - (4 - .05 * PreviewSpeed.Units(7.5))) < .0001 &&
            clock.Position(first, 1000).Radius == 4, "SV、HS 累积与终点");
        var style = clock.Style(first, 1000);
        check(style.Size.X == 2 && style.Size.Y == .5 && style.Tint.X == 1 &&
            style.Opacity == .8f && style.Angle == 45, "按类型采样尺寸、角度、颜色、透明度");
        check(clock.Style(first, 1650).Tint.Y == 1 && clock.Style(first, 2100).Tint.X == 1 &&
            clock.Style(first, 1000) == style, "实时颜色、NULL 与回拖");
        var curved = Read("(120){4}<SPAWN*1><BOUNCE*4:1>,,1,<ANGLEV*(0,90,4:1,linear)>2,E");
        var mover = new AlphaPlayback(curved);
        check(Math.Abs(mover.Position(curved.Notes[0], 750).Radius - 1) < .001 &&
            Math.Abs(mover.Style(curved.Notes[1], 1750).Angle - 45) < .001, "往返顶点与实时旋转过渡");
        var animated = Read("(120){4}<HS*tap=(1,2,4:1,linear)><SV*slide=0>,,1/2-6[0##1],<SV*slide=1>,E");
        var speed = new AlphaPlayback(animated);
        var path = animated.Notes.Last();
        check(speed.SlideAt(path, path.Slides[0], 1350).Progress == 0 &&
            Math.Abs(speed.SlideAt(path, path.Slides[0], 1750).Progress - .5) < .0001 &&
            speed.Position(animated.Notes[0], 900).Visible, "轨迹独立暂停和变速音符的出生时间");
        var mineMap = Read("(120){4}2!<B8-B7-7m[0##10],E");
        var mineNote = mineMap.Notes.Single();
        var mineSlide = mineNote.Slides.Single();
        var route = new Geometry(mineSlide);
        var mineSample = new AlphaPlayback(mineMap);
        check(route.Bars.Count == 22 && Math.Abs(route.TrailLead - .5 / 23) < .00001 &&
            route.Bars.Select((bar, i) => Math.Abs(bar.Progress - (i + 1d) / 23) < .00001).All(ok => ok),
            "混合触区按整条路径等距排布，转折不出现成团的箭头");
        check(mineSample.Style(mineNote, 533, mineSlide).Grayscale &&
            mineSample.Style(mineNote, 533, mineSlide, true).Grayscale, "Mine 轨迹与导星都按原色明度渲染");
        foreach (var (p, count) in new[] { (.0533, 22), (.627, 9), (.873, 2) })
            check(route.Bars.Count(b => b.Progress > route.ClearedProgress(p) + route.TrailLead) == count,
                $"按触区清除 Mine 箭头 {p}");
        var coloured = Read("(120){4}<COLOR*mine=FF3300>2!<B8-B7-7m[0##10],E");
        var paint = new AlphaPlayback(coloured).Style(coloured.Notes[0], 533, coloured.Notes[0].Slides[0]);
        check(!paint.Grayscale && paint.Tint.X == 1 && paint.Tint.Z == 0, "指定 Mine 颜色取代灰度");

        var borrow = Read("(120){4},,<SIZE*tap=(2,0.5)><SIZE*star=1.25><HS*hold=2>1~[2-6[4:4]]/" +
            "2$~[3-7[4:4]]/3h[16:1]~[4-8[4:4]]/B4~[5-1[4:4]]/Ch[4:2]~[6-2[4:4]],<SIZEV*tap=1.5>,,,E");
        var sampler = new AlphaPlayback(borrow);
        foreach (var item in borrow.Notes)
        {
            var leg = item.Slides.Single();
            check(sampler.CarrierAt(item, leg, 999) == null && sampler.CarrierAt(item, leg, 3001) == null &&
                sampler.CarrierAt(item, leg, 2000) is { Progress: .5f, Elapsed: .5f } &&
                sampler.CarrierAt(item, leg, 1000) is { Progress: 0 } && sampler.CarrierAt(item, leg, 3000) is { Progress: 1 },
                "继承物件只在借用轨迹的时间范围内显示 " + item.Raw);
        }
        var borrowedTap = borrow.Notes[0];
        var borrowedStar = borrow.Notes[1];
        var borrowedHold = borrow.Notes[2];
        check(sampler.Style(borrowedTap, 1350).Size == new System.Numerics.Vector2(2, .5f) &&
            sampler.Style(borrowedTap, 1550).Size.X == 1.5f && sampler.Style(borrowedStar, 1350).Size.X == 1.25f,
            "继承轨迹按原始形态解析 SIZE 与 SIZEV");
        var holdFrame = sampler.CarrierAt(borrowedHold, borrowedHold.Slides[0], 1350);
        check(holdFrame.HasValue && Math.Abs(holdFrame.Value.HoldLength - PreviewSpeed.Units(7.5) * .25) < .0001,
            "继承 Hold 的尾长按时值和 HS 计算");
        var borrowedCurve = Read("(120){4}<SIZE*tap=(0.2,1.2,2,linear)><ALPHA*tap=(0,1,2,linear)>" +
            ",,1~[2-6[4:4]],<ALPHAV*tap=0.7><ALPHAV*tapline=0.25>,<ALPHAV*tapline=NULL>,,,E");
        var curvedCarrier = borrowedCurve.Notes.Single();
        var carrierClock = new AlphaPlayback(borrowedCurve);
        var atFirst = carrierClock.Style(curvedCarrier, 1200);
        check(carrierClock.Appearance(curvedCarrier) == 1000 && Math.Abs(74 * atFirst.Size.X - 54) < .5 &&
            Math.Abs(atFirst.Opacity - .53392857) < .0001, "继承物件的显示起点与外观动画分开，复现原版的 74 → 54 像素");
        check(carrierClock.LineOpacity(curvedCarrier, 1200) == atFirst.Opacity &&
            carrierClock.LineOpacity(curvedCarrier, 1740) == .25f && carrierClock.LineOpacity(curvedCarrier, 2040) == .7f &&
            carrierClock.Style(curvedCarrier, 1200) == atFirst, "引导线独立透明度优先，NULL 恢复物件实时透明度，回拖可逆");
        var touchCurve = Read("(120){4}<SIZE*touch=(0.2,1.2,2,linear)>,,B4~[2-6[4:4]],,,E");
        var touchClock = new AlphaPlayback(touchCurve);
        check(Math.Abs(touchClock.Style(touchCurve.Notes.Single(), 1200).Size.X -
            (.3 + AlphaVisualTiming.GetTouchMotionDuration(7) * .5)) < .0001, "继承 Touch 使用触摸预警时钟");
        var fallback = Read("(120){4}<ALPHA*0.25>1,<ALPHA*tapline=0.5>2,<ALPHAV*tap=0.75>3,E");
        var lineClock = new AlphaPlayback(fallback);
        check(lineClock.LineOpacity(fallback.Notes[0], -80) == .25f && lineClock.LineOpacity(fallback.Notes[1], 1050) == .5f,
            "普通引导线遵循全局透明度和独立轨道优先级");
        var media = Read("(120){4}<AUDIO*(True,music/track.ogg)><PVOVERLAY*(True,1.png)>1," +
            "<PVOVERLAY*(True,2.mp4,4:1)>2,<AUDIO*(False)><PVOVERLAY*(False,8:1)>3,E").Alpha!.Clips!;
        var picture = media.Sample(750, 750);
        check(picture is { Audio.path: "music/track.ogg", Previous.path: "1.png", Overlay.path: "2.mp4", Blend: .5f },
            "附加音轨和 PV 交叉淡入");
        check(media.Sample(1400, 1125) is { Audio: null, Overlay: null, Previous.path: "2.mp4", Blend: .5f }
            && media.Sample(1400, 1500).Previous == null && media.Sample(750, 750) == picture, "媒体停止定位与回拖");
        check(picture is { Coverage: 1, OverlayOpacity: .5f, PreviousOpacity: .5f } &&
            media.Sample(1400, 1125) is { Coverage: .5f, PreviousOpacity: .5f, OverlayOpacity: 0 },
            "叠加切换不泄露底图，关闭时底图跟随恢复");
        var overlap = Read("(120){4}<PVOVERLAY*(True,1.png,4:2)>1,<PVOVERLAY*(True,2.mp4,4:2)>2," +
            "<PVOVERLAY*(False,4:1)>3,E").Alpha!.Clips!;
        var crossfade = overlap.Sample(0, 750);
        check(crossfade is { Coverage: .625f, OverlayOpacity: .15625f, PreviousOpacity: .375f } &&
            overlap.Sample(0, 1250) is { Coverage: .375f, PreviousOpacity: .375f } &&
            overlap.Sample(0, 250) is { Coverage: .25f, OverlayOpacity: .25f } && overlap.Sample(0, 750) == crossfade,
            "连续切片与回拖保留被打断的淡入进度");
        var noHit = Read("(120){4}<FAKE*True>1-5[4:1],2h[4:1],<FAKE*False>XD1[4:1],1~[5-7[8:1]],E");
        check(SoundSchedule.Build(noHit).Count == 0 && new AutoPreview(noHit.Notes).Total.Total == 0, "视觉事件不发音也不计分");
        check(new AutoPreview(noHit.Notes).Recent(1000, 2000).IsEmpty, "假物件、噪域和轨迹继承不显示判定");
        var hud = Read("(120){4}<SHOWJUDGEINFO*(False,4:1)><SHOWCOMBOINFO*(True,4:1)>" +
            "<SHOWJUDGETEXT*(True)><COMBODISPLAY*(Combo)>1d/2b/A4/Ch[4:1]/5-1[4:1]," +
            "<SHOWCOMBOINFO*(False)><SHOWJUDGETEXT*(False,4:1)>," +
            "<SHOWJUDGEINFO*(Default)><SHOWCOMBOINFO*(Default)><SHOWJUDGETEXT*(Default)><COMBODISPLAY*(Default)>,E");
        var screen = new AlphaScreen(hud.Alpha!)
        {
            InitialDisplay = DiscDisplay.Normal with { Combo = EditorComboIndicator.ScoreDeluxe, ComboInfo = 0, JudgeText = 0 }
        };
        screen.Seek(250);
        var middle = screen.Display;
        check(middle is { JudgeInfo: .5f, ComboInfo: .5f, JudgeText: 1, Combo: EditorComboIndicator.Combo }, "显示轨道各自从预览设置渐变");
        screen.Seek(750);
        check(screen.Display is { JudgeInfo: 0, ComboInfo: 0, JudgeText: .5f, Combo: EditorComboIndicator.Combo },
            "隐藏左右统计不影响圆心和判定文字");
        screen.Seek(1000);
        check(screen.Display is { JudgeInfo: 1, ComboInfo: 0, JudgeText: 0, Combo: EditorComboIndicator.ScoreDeluxe },
            "Default 恢复本机预览设置");
        screen.Seek(250);
        check(screen.Display == middle, "回拖重建显示指令");
        var lines = new AlphaScreen(Read("(120){4}<JUDGELINE*2><JLINE*FF000000>1," +
            "<JUDGELINE*(False,4:2)><JLINE*(0000FF,4:2)>," +
            "<JUDGELINE*(3,4:1)><JLINE*(NULL,4:1)>," +
            "<JUDGELINE*(Default,4:1)>,E").Alpha!);
        lines.Seek(750);
        var fading = lines.Display;
        check(fading is { Style: 2, Opacity: .75f, Overlay: .75f, Color: { X: .75f, Y: 0, Z: .25f, W: 1 } },
            "关闭判定线保留旧样式，颜色的 Alpha 通道不覆盖样式淡出");
        lines.Seek(1250);
        check(lines.Display is { Style: 3, Opacity: .75f, Overlay: 0, Color: { X: .75f, Y: .5f, Z: .75f } },
            "打断淡出从当前透明度和颜色接续，切换样式关掉附加图层");
        lines.InitialDisplay = DiscDisplay.Normal with { Style = 2 };
        lines.Seek(1750);
        check(lines.Display is { Style: 2, Opacity: 1, Overlay: .5f }, "Default 取预览判定线样式");
        lines.Seek(750);
        check(lines.Display == fading, "倒放时判定线图案和过渡可重复");
        var captions = new AlphaScreen(Read("(120){4}<TEXT*(\"á😺星\",2,0,0,32,Allerta,0,Typewriter,1)>1," +
            "<TEXT*(\"x\",0.2,0,0,32,Allerta,0,Typewriter,0.1)>,,E").Alpha!);
        foreach (var (at, visibleText) in new[] { (0, ""), (200, "á"), (400, "á😺"), (600, "x"), (800, ""), (200, "á") })
        {
            captions.Seek(at);
            check(string.Concat(captions.Text.Select(c => c.Text)) == visibleText, "打字机按字素显示，同槽短字幕结束后不回退 " + at);
        }
        var stats = new AutoPreview(hud.Notes);
        check(stats.Total == new PreviewCounts(2, 1, 1, 1, 1) && stats.At(0).Total == 4 &&
            stats.At(500).Total == 5 && stats.At(1000).Total == 6, "D 键、Break、Touch、长按尾和 Slide 尾结算");
        check(stats.Recent(100, Judgement.Lifetime).Length == 4 && stats.Recent(400, Judgement.Lifetime).IsEmpty &&
            stats.Recent(500, Judgement.Lifetime) is [{ Note.IsHold: true }] &&
            stats.Recent(1150, Judgement.Lifetime) is [{ Branch: not null }] &&
            stats.Recent(100, Judgement.Lifetime).Length == 4, "可回拖的判定文字时间窗");
        var total = new PreviewCounts(2, 1, 1, 1, 2);
        var done = new PreviewCounts(1, 1, 0, 1, 1);
        check(done.Indicator(total, EditorComboIndicator.Combo) == 4 &&
            done.Indicator(total, EditorComboIndicator.ScoreDeluxe) == 12 &&
            done.Indicator(total, EditorComboIndicator.ScoreClassic) == 4600, "三种自动预览读数");
        check(done.Finale(total) == 51.11m && done.Deluxe(total) == 50.5m &&
            done.Indicator(total, EditorComboIndicator.AchievementDownDeluxe) == 100.5m &&
            Math.Round(done.Indicator(total, EditorComboIndicator.AchievementDownClassic), 2) == 101.11m,
            "倒扣从百分之百加已命中的 Break 奖励");
        check(done.Indicator(total, EditorComboIndicator.CScoreDedeluxe) == 4545 &&
            done.Indicator(total, EditorComboIndicator.CScoreDownDedeluxe) == 9045,
            "换算分数按 DX 达成率和五分精度计算");
        foreach (var option in AlphaArgument.Parse("<COMBODISPLAY*(Default)>")[0].Options)
        {
            var indicator = new AlphaScreen(Read($"(120){{4}}<COMBODISPLAY*({option})>1,E").Alpha!);
            indicator.Seek(0);
            AlphaCommandGrammar.TryParseComboMode(option, out int id);
            check((int)indicator.Display.Combo == id && done.Indicator(default, indicator.Display.Combo) >= 0, "圆心模式 " + option);
        }
        var dKey = hud.Notes.First(n => n.DKey);
        check(Math.Abs(Judgement.Head(dKey, 4.8f).Position.Y + 3.8f / 4.8f) < .0001f &&
            Math.Abs(Judgement.Head(dKey, -4.8f).Position.Y - 3.8f / 4.8f) < .0001f &&
            Math.Abs(Judgement.Head(hud.Notes.First(n => n.Zone == "C"), 0).Position.Y - 1 / 4.8f) < .0001f,
            "D 键、反向终点和中央触摸判定锚点");
        check(Judgement.Animate(0, false).Scale == 1.2f && Judgement.Animate(150, false) == (1, 1) &&
            Judgement.Animate(200, false).Alpha is > 0 and < 1 && Judgement.Animate(270, false).Alpha == 0,
            "判定贴图按音乐时钟缩放和淡出");
        check(Judgement.Animate(0, true).Alpha == 0 && Judgement.Animate(25, true).Alpha == .75f &&
            Judgement.Animate(270, true).Alpha == 1 && Judgement.Animate(350, true).Alpha == .5f &&
            Judgement.Animate(420, true).Alpha == 0, "Slide 末端在 2、17 和 25 帧切换淡入、停留和淡出");
        check(!Judgement.Flash(0, false) && Judgement.Flash(40, false) && !Judgement.Flash(80, false) &&
            Judgement.Flash(80, true) && !Judgement.Flash(110, true), "Break 文字闪层和 Slide 替换贴图相位相反");
        var slots = Geometry.Sensors().Select(z => Judgement.Slot(dKey with
            { Zone = z.zone, Lane = z.lane, Alpha = null })).ToHashSet();
        for (int lane = 1; lane <= 8; lane++)
        {
            slots.Add(Judgement.Slot(dKey with { Lane = lane }));
            slots.Add(Judgement.Slot(dKey with { Lane = lane, Alpha = null }));
        }
        check(slots.SetEquals(Enumerable.Range(0, 49)), "八外键、八 D 键及 33 个触区独立覆盖");
        check(HitAnimation.Tap(1000d * 5 / 60, false).Scale == .7f &&
            HitAnimation.Tap(440, false).Alpha == 0 && HitAnimation.Tap(440, true).Alpha > 0 &&
            HitAnimation.Tap(470, true).Alpha == 0, "普通命中和 Break 分别按 1 和 0.9 倍速播放");
        var burst = HitAnimation.Tap(250, false);
        check(Math.Abs(burst.Petal(0, burst.Turn).Offset.Length() / burst.Scale - .589f) < .005f &&
            burst.Petal(2, 0).Scale > burst.Petal(0, 0).Scale, "两组命中粒子依照动画关键帧收拢");
        check(HitAnimation.Touch(250) is { Inner: 1.5f, Outer: .2f } && HitAnimation.Touch(317) == default,
            "Touch 两层星圈交错收放，19 帧结束");
        check(HitAnimation.Hold(110, 1) == HitAnimation.Hold(410, 1) &&
            HitAnimation.Hold(50, 1).Alpha > .97f, "长按粒子的预热和循环");
        check(HitAnimation.Firework(0) is { Scale: 0, GlowAlpha: 1, BallAlpha: 1 } &&
            HitAnimation.Firework(500) is { Alpha: .589f, BallAlpha: 0 } && HitAnimation.Firework(1334) == default,
            "烟花按谱面时间从光球扩展并淡出");
        for (int ms = 0; ms <= 1400; ms += 5)
        {
            var hit = HitAnimation.Tap(ms, true);
            var fire = HitAnimation.Firework(ms);
            check(hit.Alpha is >= 0 and <= 1 && fire.Alpha is >= 0 and <= 1 && fire.GlowAlpha is >= 0 and <= 1 &&
                fire.BallAlpha is >= 0 and <= 1 && float.IsFinite(hit.Petal(3, 90).Offset.Length() + fire.Angle),
                "特效曲线数值边界 " + ms);
        }
        foreach (var (raw, art) in new[] { ("1-5[4:1]", "str_l"), ("1>3[4:1]", "curv_r"),
                     ("1<7[4:1]", "curv_l"), ("1w5[4:1]", "wifi_d"), ("5w1[4:1]", "wifi_u"),
                     ("A1-E3[4:1]", "str_r") })
        {
            var branch = Read("(120){4}" + raw + ",E").Notes[0].Slides.Single();
            var pose = Judgement.Tail(branch, new Geometry(branch));
            check(pose.Texture == "just_" + art && float.IsFinite(pose.Angle + pose.Position.Length()), "末段判定方向 " + raw);
        }

        const string sharedSource = "(120){4}1d,2,E";
        const string imageNote = "1~[skin/blue star.png]";
        var withSkin = SharedEdits.Apply(sharedSource, Read(sharedSource), 0, [new(0, imageNote, 0)]);
        check(withSkin.Chart.Notes[0].Raw == imageNote && withSkin.Chart.Notes.Count == 2, "协作物件保留贴图子路径");
        foreach (string invalid in new[] { "2/3", imageNote + "/3", "1~[../skin.png]", "1 / 2", "1~[a.png]\n2" })
        {
            bool caught = false;
            try { SharedEdits.Apply(sharedSource, Read(sharedSource), 0, [new(0, invalid, 0)]); }
            catch (FormatException) { caught = true; }
            check(caught, "拒绝无效协作物件 " + invalid);
        }
        const string editPath = "A1-B3-E5[4:1]";
        var editNodes = AlphaNodes.Read(editPath);
        check(AlphaNodes.WithoutPoint(editPath, editNodes[2]) == "A1-E5[4:1]" &&
            AlphaNodes.WithoutPoint(editPath, editNodes[0]) == null && AlphaNodes.WithoutPoint(editPath, editNodes[4]) == null,
            "删除中间节点并保留首尾与时长");
        const string editCode = "1A32B5K7[4:1]";
        check(AlphaNodes.WithoutPoint(editCode, AlphaNodes.Read(editCode).Single(p => p.Value == "5")) == "1A32K7[4:1]",
            "删除自由路径控制点时一同移除孤立的操作码");

        var changedMeter = Read("(120){8}\n@3/4\n1,2,3,4,5,6,7,\n@7/8\n1,2,3,4,5,6,7,8,E");
        var accents = BeatGrid.Between(changedMeter, 0, 3750, 4, 4).Where(t => t.Downbeat).ToArray();
        check(accents.Select(t => t.Time).SequenceEqual([0d, 1500, 1750, 3500]) &&
            accents.All(t => t.Style == BeatStyle.At(0, 4, 4)), "拍号切换立即重置小节首拍");
        var seven = BeatGrid.MeterAt(changedMeter, changedMeter.At(2000), 2000, 4);
        check(seven.Unit(500) == 250 && seven.Numerator == 7 && seven.Origin == 1750, "7/8 节拍器单位及相位");
        check(changedMeter.Notes[7].Time == 1750 && changedMeter.Notes[^1].Time == 3500, "拍号不改变谱面分拍时钟");

        // 同一时刻的主谱变速仅影响后面开始的流。空流与无变速流不能误读相邻流。
        const string gridSource = """
            (120){4}
            @{4}<TEXT*("A",4:1)>,(240)<TEXT*("B",4:1)>,,
            (150)@{4}<TEXT*("C",4:1)>
            @{4}
            @{4}(60)(100)<TEXT*("D",4:1)>,,
            <TEXT*("主谱",4:1)>,E
            """;
        var grids = Read(gridSource, 1234);
        var spans = AlphaClip.Read(grids);
        check(spans.Select(c => c.Caption).SequenceEqual(["A", "C", "D", "主谱", "B"]) &&
            spans.Zip(new double[] { 500, 400, 600, 400, 250 }).All(p => Math.Abs(p.First.Length - p.Second) < .001),
            "同拍不同流按源位置继承 BPM，局部连写变速以最后一条为准");
        foreach (var span in spans)
        {
            var grid = AlphaEditing.Stream(grids, span.Token.Stream);
            check(Math.Abs(span.Length - 60000 / grid.At(span.Start).Bpm) < .001, "事件时长与编辑网格一致 " + span.Caption);
        }
        check(AlphaEditing.Stream(grids, 3) is { Cells.Count: 0, Tempos: [{ Bpm: 150 }] } &&
            AlphaEditing.Stream(grids, 4).Cells is [{ Stream: 4 }, { Stream: 4 }], "空流和最后一流的拍格不越界");
        const int streamCount = 1024;
        string denseSource = "(120){4}\n" + string.Concat(Enumerable.Repeat(
            "@{16}<ROTATE*(Instant,30,8:1,True)>" + new string(',', 64) + "\n", streamCount)) + "E";
        var dense = codec.Parse(denseSource);
        var denseClips = AlphaClip.Read(dense);
        check(dense.Errors.Count == 0 && denseClips.Length == streamCount &&
            denseClips.Select((c, i) => c.Token.Stream == i + 1 && c.Length == 250).All(ok => ok) &&
            AlphaEditing.Stream(dense, streamCount).Cells.Count == 64, "千流同拍保留每条事件的顺序、时长及末流拍格");

        const string streams = """
            (120){4}
            @3/4
            @AB01EF
            @start
            @* {8}<FAKE*tap=True><HS*2>1,2,(240)3,4, *@
            @{16}<COLOR*00BBFF>5,6,7,
            <TEXT*("字幕, / > || 仍是正文",2,origin=Center)>1,|* ,,, *|2,
            @end
            @NULL
            E
            """;
        var map = Read(streams, 1250);
        var a = map.Alpha!;
        check(a.ClipStart == 1250 && a.ClipEnd == 2250 && a.OverlayCells.Count == 7 && map.Cells.Count == 2, "流与截取位置");
        check(a.OverlayTempos.Single().Bpm == 240 && map.Tempos.Single().Bpm == 120, "流隔离变速");
        check(a.Captions.Single().text == "字幕, / > || 仍是正文" && a.Colors.Single().streamIndex == 2, "字幕引号与独立流");
        check(map.Notes.Count == 9 && map.Notes.Where(n => n.Stream == 1).All(n => n.VisualOnly)
            && map.Notes.Where(n => n.Stream != 1).All(n => !n.VisualOnly), "FAKE 隔离");
        check(map.Notes.Single(n => n.Lane == 4).Time == 1875 && map.Notes.Single(n => n.Lane == 6).Time == 1375,
            "副流时间和偏移");
        const string lateFlow = "(120){#0.166667}1,@*{4},*@E";
        var lateMap = Read(lateFlow, 0);
        double lateStart = lateMap.Alpha!.Streams.Single().Time;
        bool beforeStartRejected = false;
        try { AlphaEditing.Write(lateFlow, lateMap, 125, 1, "2", isNote: true); }
        catch (FormatException) { beforeStartRejected = true; }
        string atStart = AlphaEditing.Write(lateFlow, lateMap, lateStart, 1, "2", isNote: true);
        var latePlaced = Read(atStart, 0).Notes.Single(n => n.Raw == "2");
        check(beforeStartRejected && latePlaced.Stream == 1 && Math.Abs(latePlaced.Time - lateStart) < .001,
            "Overlay notes cannot snap before a 166.67 ms flow start");
        foreach (var token in a.Tokens)
            check(streams[token.Position..token.End] == token.Raw, "保留指令位置");
        string edit = AlphaEditing.Write(streams, map, 1500, 1, "<COLOR*FF1166>");
        var after = Read(edit, 1250);
        check(after.Alpha!.Colors.Single(c => c.streamIndex == 1).time == 1.5 && after.Notes.Count == 9, "指令写入指定叠加流");
        var color = after.Alpha.Tokens.Single(t => t.Stream == 1 && t.Name == "COLOR");
        check(AlphaEditing.Write(edit, after, 1500, 1, "", color) == streams, "删除指令还原原文");
        string clip = AlphaEditing.Write(streams, map, 1375, 0, "@3/8");
        var split = Read(clip, 1250);
        check(split.Tempos.Count == 1 && split.Notes.Count == 9 && split.Alpha!.Tokens.Any(t =>
            t.Directive.numerator == 3 && t.Directive.denominator == 8 && t.Time == 1375), "格内拆拍新增拍号");
        var moved = Read(AlphaEditing.MoveGroup(streams, map, 1250, 1500, [map.Notes.Single(n => n.Lane == 5)]), 1250);
        check(moved.Notes.Count == 9 && moved.Notes.Single(n => n.Lane == 5) is { Time: 1500, Stream: 2 }, "仅移动叠加流目标物件");
        var changing = Read("(150){4}1,@*{4}2,,(180)3h[4:1],(200)4,*@{24},(300){8},(150){16}5,(90)6,,,,E", 250);
        var local = AlphaEditing.ForNotes(changing, 1);
        var ruler = AlphaEditing.Ruler(changing, local);
        check(ruler.Tempos.Select(t => t.Bpm).SequenceEqual([150d, 300, 150, 90, 180, 200]), "Inherit main markers only until the first local BPM");
        check(local.At(750).Bpm == 150 && ruler.At(750).Bpm == 300 && local.Notes[1].Time == 1450,
            "Ruler does not retime authored overlay commas");
        foreach (int division in new[] { 2, 3, 4, 6, 8, 12 })
        {
            var ticks = BeatGrid.Between(ruler, 250, 2400, division, 4).Select(m => m.Time).ToArray();
            foreach (var (left, right) in ticks.Zip(ticks.Skip(1)))
            {
                check(Math.Abs(BeatGrid.Step(ruler, left, division, 1) - right) < .00001 &&
                    Math.Abs(BeatGrid.Step(ruler, right, division, -1) - left) < .00001,
                    $"Bidirectional step at division {division}: {left:R} to {right:R}");
                check(Math.Abs(BeatGrid.Snap(ruler, left + .6 * (right - left), division) - right) < .00001,
                    "Snap to the closest tick even when a tempo truncates the beat");
            }
        }
        check(ReferenceEquals(AlphaEditing.ForNotes(map, 2).Notes[0], map.Notes.Single(n => n.Lane == 5)) &&
            AlphaEditing.ForNotes(map, 0).Notes.All(n => n.Stream == 0) && AlphaEditing.ForNotes(map, 1).At(1800).Bpm == 240,
            "标准编辑视图保留物件身份，独立节拍和选区");
        foreach (var sample in new[] { "@{8}", "@{8}1", "@{8}1 || 注释,1", "@* {8}1 *@", "@*{8}1, (240){16}<HS*2> *@", "@*{8}1,E *@" })
        {
            var original = "(120){4}4,\n" + sample + "\n@{4}1,1,\n1,2,E";
            var sheet = Read(original, 250);
            var prior = sheet.Notes.Where(n => n.Stream != 1).Select(n => (n.Raw, n.Time, n.Stream)).ToArray();
            foreach (var when in new[] { 750, 875, 1000, 1375, 3875 })
            {
                string changed = Edits.Insert(original, sheet, when, "B2", stream: 1);
                Chart restored = Read(changed, 250);
                check(restored.Notes.Count == sheet.Notes.Count + 1 &&
                    restored.Notes.Any(n => n.Stream == 1 && n.Raw == "B2" && n.Time == when) &&
                    restored.Notes.Where(n => n.Stream != 1).Select(n => (n.Raw, n.Time, n.Stream)).SequenceEqual(prior) &&
                    changed.EndsWith("\n@{4}1,1,\n1,2,E") && changed.StartsWith("(120){4}4,\n") &&
                    !changed.Contains("{#") && (!sample.Contains("||") || changed.Contains("|| 注释,1")), "空流、拆格、延长与尾注 " + sample);
            }
            try { Edits.Insert(original, sheet, 625, "1", stream: 1); check(false, "不可越过锚点"); }
            catch (FormatException) { check(true, "早于叠加流起点拒绝写入"); }
            var pasted = Read(Edits.InsertGroup(original, sheet, 875, prior.Take(3)
                .Select((p, i) => Codec.ParseNote(p.Raw, 0, 500 * i, 500)).ToArray(), 1), 250);
            check(pasted.Notes.Count == sheet.Notes.Count + 3 &&
                  pasted.Notes.Where(n => n.Stream == 1 && n.Time > 750).Select(n => n.Time).SequenceEqual([875d, 1375d, 1875d]),
                "跨流粘贴保持相对节奏");
        }
        const string emptyMain = "(150){4}\n@*{8}1,2,*@\nE";
        string filled = Edits.Insert(emptyMain, Read(emptyMain), 400, "5");
        check(filled.Contains("@*{8}1,2,*@") && Read(filled).Notes.Single(n => n.Stream == 0) is { Raw: "5", Time: 400 },
            "只有叠加流时向空主谱写入不丢失流");
        const string sameLane = "(120){4}@*{4}1,*@\n@{8}1,\n1,2,E";
        var mix = Read(sameLane);
        var batch = SharedEdits.Apply(sameLane, mix, 0, [new(-1, "1", 0), new(-1, "1", 0, Stream: 2)]);
        check(batch.Origins.SequenceEqual([0, ~1, 1, ~0, 2, 3]) && batch.Chart.Notes.Select(n => n.Stream).SequenceEqual([1,2,2,0,0,0]),
            "同拍同轨同内容的主谱与叠加流保留独立物件编号");
        var together = Read(AlphaEditing.MoveGroup(sameLane, mix, 0, 125, mix.Notes.Where(n => n.Time == 0).ToArray()));
        check(together.Notes.Count(n => n.Time == 125) == 3 &&
            together.Notes.Where(n => n.Time == 125).Select(n => n.Stream).Order().SequenceEqual([0, 1, 2]) &&
            together.Notes.Any(n => n.Stream == 0 && n.Raw == "2" && n.Time == 500),
            "全部模式混合选择后移动保留同轨物件各自所属流和其他主谱位置");
        string newLayer = AlphaEditing.Write("(150){4}1,2,E", Read("(150){4}1,2,E"), 200, 0, "@*{8},*@");
        var addedStream = Read(newLayer);
        check(addedStream.Alpha!.Streams is [{ Time: 200 }] && addedStream.Notes is [{ Time: 0 }, { Time: 400 }],
            "普通谱面在细分拍新建叠加流保持原有节奏");
        string timedLayer = Edits.Insert(newLayer, addedStream, 200, "(240)", true, 1);
        var faster = Read(timedLayer);
        check(AlphaEditing.Stream(faster, 1).Tempos is [{ Bpm: 240 }] && faster.At(200).Bpm == 150, "流起点只保留生效的一条 BPM 标签");
        var extended = Edits.Insert(timedLayer, faster, 700, "B2-B6[4:1]", stream: 1);
        var project = new Document("&title=流测试\r\n&first=0.875\r\n&inote_4=(104){8}1,2,E\r\n&inote_5=\r\n" +
            extended.ReplaceLineEndings("\r\n") + "\r\n&custom=保留\r\n");
        string file = Path.Combine(Path.GetTempPath(), "maieditor-stream-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            project.Save(file);
            var saved = Document.Open(file);
            check(saved.Text == project.Text && saved.Get("inote_4") == "(104){8}1,2,E" && saved.Get("custom") == "保留" &&
                saved.Read().Notes.Single(n => n.Stream == 1) is { Time: 1575, Slides: [{ Duration: 250 }] },
                "多难度和 Offset 叠加流写盘重开保留局部 BPM、扩展物件与未知字段");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
        var textField = AlphaArgument.Parse(a.Tokens.Single(t => t.Name == "TEXT").Raw);
        check(textField[0].Value.Contains("字幕, / > ||") && textField[2].Label == "原点", "命名参数、带引号的逗号");
        foreach (string bad in new[] { "<SV*nan>1,E", "<INVALID*1>1,E", "<COLOR*ZZ>1,E", "<TEXT*(\"不完整", "@*{4}1,E",
                     "1~[foo.png,E", "XJ1[8:1],E", "1d-5d,E", "<AUDIO*(True,../bad.ogg)>1,E", "1<SV*1>,E" })
            check(codec.Parse(bad).Errors.Count != 0, "不应静默接受 " + bad);
    }
}
