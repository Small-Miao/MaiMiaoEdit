using MaiEditor;
using MaiEditor.Collaboration;

internal static class AutomationTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        BeatDurationMoves(check, codec);
        AuthorReviewMoves(check, codec);
        Chart Read(string source)
        {
            var chart = codec.Parse(source, 0);
            check(chart.Errors.Count == 0 && chart.Alpha != null, "自动化产物可重读 " + source);
            return chart;
        }
        foreach (var preset in new[] { AutomationCurve.Linear, AutomationCurve.In, AutomationCurve.Out, AutomationCurve.InOut })
        {
            var values = Enumerable.Range(0, 9).Select(i => preset.Evaluate(i / 8d)).ToArray();
            check(values[0] == 0 && values[^1] == 1 && values.SequenceEqual(values.Order()), "贝塞尔端点与单调性");
            check(AutomationCurve.Fit(values) == preset, "预设曲线能由原始点识别");
        }
        check(AutomationCurve.In.Evaluate(.25) < .25 && AutomationCurve.Out.Evaluate(.25) > .25, "按时间反解贝塞尔横轴");
        const string motion = "(120){4}<ROTATE*(True,30,0.25,True)>1,2,3,4,E";
        var map = Read(motion);
        var model = new AlphaAutomation(map, map.Alpha!.Tokens[0]);
        check(model.CanClose && model.Stop == null && model.ParseDuration("4:1") == 500, "关闭时间独立于过渡时长");
        string closed = model.Prepare(new(1000, true)).Apply(motion, 0);
        check(closed.Contains("<ROTATE*(False,True)>3") && closed.Contains("<ROTATE*(True,30,0.25,True)>"), "自动关闭保留视频开关");
        map = Read(closed);
        var pair = AlphaAutomation.Recognize(map).Single();
        check(pair.IsPair && pair.EventCount == 2 && pair.Duration == 1000 && pair.Stop == map.Alpha!.Tokens[1],
            "没有数值曲线的开启与自动关闭也折叠为一个事件");
        var paired = new AlphaAutomation(map, pair.Anchor, pair.Target, pair);
        var longerPair = paired.Retime(1500);
        var stretchedPair = AlphaAutomation.Recognize(Read(longerPair.Apply(closed, 0))).Single();
        check(!longerPair.NeedsConfirmation && stretchedPair.IsPair && stretchedPair.Duration == 1500 &&
            stretchedPair.Anchor.Raw == pair.Anchor.Raw && stretchedPair.Stop?.Raw == pair.Stop?.Raw,
            "拖尾只移动配对关闭点，保留开启过渡和作用范围");
        var disable = paired.Prepare(new(500, false));
        check(paired.Duration == 1000 && disable.NeedsConfirmation, "已有关闭点需确认");
        check(disable.Apply(closed, 0, true) == motion, "取消自动关闭只移除配对点");

        var straight = new AutomationRequest(1000, true, new("角度", 0, 80), AutomationCurve.Linear);
        var line = model.Prepare(straight);
        check(model.SegmentCount(straight) == 1 && line.Output.Length == 3,
            "直线自动化只需起点、一段原生过渡与关闭");
        var one = AlphaAutomation.Recognize(Read(line.Apply(motion, 0))).Single();
        check(!one.IsPair && one.Values.SequenceEqual([0d, 80d]) && one.Stop != null && one.Duration == 1000,
            "同拍起点和一段状态过渡也可折叠和再次编辑");
        var curved = straight with { Curve = AutomationCurve.InOut };
        int auto = model.SegmentCount(curved);
        check(auto > 2 && auto <= AlphaAutomation.MaxSteps && model.Prepare(curved).Output.Length == auto + 2,
            "自动分段检测曲线两侧，预览和写入段数一致");
        check(model.SegmentCount(curved with { Duration = 10 }) == 2 &&
            model.SegmentCount(curved with { Duration = 1 }) == 1 &&
            model.SegmentCount(curved with { Steps = 7 }) == 7 &&
            model.SegmentCount(curved with { Field = new("角度", 45, 45) }) == 1,
            "短时长限制密度，可手动调整，常量不重复");
        foreach (int bad in new[] { 0, -1, 65 })
        {
            bool rejected = false;
            try { model.Prepare(curved with { Steps = bad }); }
            catch (FormatException) { rejected = true; }
            check(rejected, "不把错误的手动段数当作自动值 " + bad);
        }
        var plan = model.Prepare(new(1000, true, new("角度", 0, 80), AutomationCurve.Linear, 8));
        check(plan.Output.Length == 10 && !plan.NeedsConfirmation, "开启点、八段过渡与关闭点");
        string raw = plan.Apply(motion, 0);
        var rebuilt = Read(raw);
        var run = AlphaAutomation.Recognize(rebuilt).Single();
        check(run.Points.Length == 9 && run.Stop != null && run.Values[^1] == 80 &&
            !raw.Contains("||") && run.Members.Count() == rebuilt.Alpha!.Tokens.Count, "原文无注释，重读保留全部采样点");
        var replay = new AlphaScreen(rebuilt.Alpha!);
        replay.Seek(500);
        check(Math.Abs(replay.Value("Rotate") - 40) < .001, "同拍先给起点再向下个值过渡");
        replay.Seek(1001);
        check(replay.Value("Rotate") == 0, "持续结束时立即关闭");
        var edit = new AlphaAutomation(rebuilt, run.Anchor, run.Target, run);
        var stretched = edit.Retime(1500);
        var longMap = Read(stretched.Apply(raw, 0));
        var longRun = AlphaAutomation.Recognize(longMap).Single();
        check(longRun.Stop?.Time == 1500 && longRun.Duration == 1500 && run.Values.SequenceEqual(longRun.Values) &&
            longRun.EventCount == run.EventCount && longRun.Points[1].Time == longRun.Anchor.Time &&
            longRun.Points[2].Time == 187.5, "状态曲线等比例延长，联动关闭并保留同拍起点");
        var replayLong = new AlphaScreen(longMap.Alpha!);
        replayLong.Seek(750);
        check(Math.Abs(replayLong.Value("Rotate") - 40) < .001, "延长曲线按新时长插值");
        var replacement = edit.Prepare(new(500, false, new("角度", 80, 0), AutomationCurve.In, 4));
        check(replacement.NeedsConfirmation && replacement.Conflicts.Length == 0, "重写识别曲线需确认且不误报自身");
        check(Read(replacement.Apply(raw, 0, true)).Alpha!.Tokens.Count == 5, "缩短曲线不留下旧尾点");

        const string multi = "(120){4}\n@{4}<SV*tap=2>1,2,\n<SV*tap=1,hold=3>1,<SV*tap=5,hold=4>2,<SV*hold=6>3,4,E";
        map = Read(multi);
        var sv = new AlphaAutomation(map, map.Alpha!.Tokens.First(t => t.Name == "SV" && t.Stream == 0), "tap");
        var change = sv.Prepare(new(1000, false, new("倍率", 1, 2), AutomationCurve.InOut, 4));
        check(change.NeedsConfirmation && change.Conflicts is [{ Stream: 0, Time: 500 }], "只提示同流同对象冲突");
        bool refused = false;
        try { change.Apply(multi, 0); }
        catch (InvalidOperationException) { refused = true; }
        check(refused, "未确认不能覆盖手写事件");
        string modified = change.Apply(multi, 0, true);
        check(modified.Contains("@{4}<SV*tap=2>1,2,") && modified.Contains("<SV*hold=3>") &&
            modified.Contains("<SV*hold=4>") && modified.Contains("<SV*hold=6>"), "保留其他目标与叠加流");
        var multiple = Read(modified);
        check(multiple.Notes.Count == 6, "叠加流与主谱均不丢失音符");
        var tap = AlphaAutomation.Recognize(multiple).Single(r => r.Target == "tap");
        check(tap.Anchor.Stream == 0 && tap.Values.Length == 5 && tap.Members.All(t => !t.Raw.Contains("hold")),
            "拆出同指令的其他作用对象后，自动化仍只占一行");
        var removed = AlphaEditing.EditEvents(modified, multiple, 0, tap.Members.ToArray(), remove: true);
        check(removed.Contains("<SV*hold=3>") && removed.Contains("<SV*hold=4>") && removed.Contains("<SV*hold=6>") &&
            removed.Contains("@{4}<SV*tap=2>") && Read(removed).Notes.Count == 6, "删除整组保留交错的其他对象与叠加流");
        var alternate = Read("(120){8}<HS*tap=1>,<HS*hold=4>,<HS*tap=2>,<HS*hold=3>,<HS*tap=3>,<HS*hold=2>,E");
        var alternating = AlphaAutomation.Recognize(alternate);
        check(alternating.Count == 2 && alternating[0].Target == "tap" && alternating[1].Target == "hold" &&
            alternating.All(r => r.Points.Length == 3) && alternating.SelectMany(r => r.Members).Distinct().Count() == 6,
            "交错的两组同类指令各自折叠，成员互不重叠");
        var parallel = Read("(120){4}<FAKE*tap=1><FAKE*hold=True>,<FAKE*tap=0>,<FAKE*hold=False>,E");
        var flags = AlphaAutomation.Recognize(parallel);
        check(flags.Count == 2 && flags.All(r => r.IsPair) && flags[0].Duration == 500 && flags[1].Duration == 1000,
            "同拍开启的多个对象分别配对关闭事件");
        var unchanged = model.Prepare(new(1000, true, new("角度", 25, 25), AutomationCurve.InOut, 16));
        check(unchanged.Output.Length == 2 && AlphaAutomation.Recognize(Read(unchanged.Apply(motion, 0))).Single().IsPair,
            "起止值相同时不写入重复采样点");

        const string layered = "(120){4}\n@{8}<ALPHA*tap=0.2>1,2,3,4,\n1,2,3,E";
        map = Read(layered);
        var opacity = new AlphaAutomation(map, map.Alpha!.Tokens.Single(t => t.Name == "ALPHA"), "tap");
        var tween = opacity.Prepare(new(500, false, new("不透明度", .2, .8), AutomationCurve.Out, 4));
        var group = AlphaAutomation.Recognize(Read(tween.Apply(layered, 0))).Single();
        check(group.Target == "tap" && group.Anchor.Stream == 1 && group.Points.Length == 4 && group.Duration == 500,
            "副流使用本流时间写入线性分段，支持无注释回读");

        // 140 BPM 的一拍取七位小数，旧版在第三、四个采样点多写了两个纳秒级拍格。
        foreach (string duration in new[] { "0.4285714", "0.4285715", "4:1" })
        foreach (bool overlay in new[] { false, true })
        {
            const string sequence = "{16}<SV*1>1,2,3,4,5,";
            string source = "(140)" + (overlay ? "@*" + sequence + "*@{4}8," : sequence) + "E";
            var before = Read(source);
            var anchor = before.Alpha!.Tokens.Single(t => t.Name == "SV");
            var tool = new AlphaAutomation(before, anchor);
            var curvePlan = tool.Prepare(new(tool.ParseDuration(duration), false, new("倍率", 1, 2), AutomationCurve.InOut, 4));
            var applied = curvePlan.Apply(source, 0, out var after);
            var stream = AlphaEditing.Stream(after, anchor.Stream);
            check(stream.Cells.Count == 5 && !applied.Contains("{#") && after.Alpha!.Tokens.Count(t => t.Name == "SV") == 4 &&
                before.Notes.Select(n => (n.Stream, n.Raw, n.Time)).SequenceEqual(after.Notes.Select(n => (n.Stream, n.Raw, n.Time))),
                "曲线与已有格线双向吸附，不产生碎格 " + duration);
        }

        const string grid = "(120){4}<ALPHAV*1>1,2,E";
        var preciseGrid = Read(grid);
        var copied = preciseGrid.Alpha!.Tokens.Single();
        foreach (double nearEnd in new[] { 999.995, 1000.005 })
        {
            var tail = Read(AlphaEditing.PasteEvents(grid, preciseGrid, 0, [copied], nearEnd));
            check(tail.Cells.Count == 3 && tail.Alpha!.Tokens.Last().Time == 1000, "曲线在流尾两侧都不产生碎格");
        }
        foreach (double edge in new[] { .01, 499.99, 500.01 })
        {
            var legal = Read(AlphaEditing.PasteEvents(grid, preciseGrid, 0, [copied], edge));
            check(legal.Cells.Count == 3 && legal.Cells.Any(c => c.Step == .01), "恰好达到下限的拍格保留");
        }

        // 三连拍和秒数不应在分界处生成额外的极短空格。拆格不能移动变速点及后续物件。
        const string dense = "(180){4}<ALPHAV*0>1,2,(150)3,4,5,6,7,8,E";
        var initial = Read(dense);
        var many = new AlphaAutomation(initial, initial.Alpha!.Tokens[0]);
        check(Math.Abs(many.ParseDuration("12:1") - 240000d / 180 / 12) < 1e-9 &&
            Math.Abs(many.ParseDuration("0.7") - 700) < 1e-9, "秒数与三连拍使用时间轴精度");
        var custom = new AutomationCurve(.22, .05, .47, .91);
        var single = many.Prepare(new(700, false, new("不透明度", 0, 1), AutomationCurve.Linear));
        var scalar = Read(single.Apply(dense, 0));
        var linear = new AlphaAutomation(scalar, scalar.Alpha!.Tokens.Single());
        check(single.Output.Length == 1 && linear.Duration == 700 && linear.Fields.Single() is { Start: 0, End: 1 },
            "可插值标量写为一条原生指令并保留起止值与时长");
        var samples = many.Prepare(new(1600, false, new("不透明度", 0, 1), custom, AlphaAutomation.MaxSteps));
        string formatted = SimaiFormatter.ByMeasure(samples.Apply(dense, 0));
        var reopened = Read(formatted);
        var saved = AlphaAutomation.Recognize(reopened).Single();
        check(saved.Points.Length == AlphaAutomation.MaxSteps && saved.EventCount == 64 && saved.Values.Length == 65 &&
            Math.Abs(saved.Duration - 1600) < .001 && reopened.Notes.Count == 8 && !formatted.Contains("||"),
            "自定义曲线在跨变速点拆格、小节格式化并重开后仍为一组");
        check(initial.Notes.Zip(reopened.Notes).All(p => p.First.Raw == p.Second.Raw && Math.Abs(p.First.Time - p.Second.Time) < .001)
            && initial.Tempos.Zip(reopened.Tempos).All(p => Math.Abs(p.First.Time - p.Second.Time) < .001),
            "跨拍格批量插入保持音符及 BPM 位置");
        var moved = Read(AlphaEditing.EditEvents(formatted, reopened, 0, saved.Members.ToArray(), 150));
        var relocated = AlphaAutomation.Recognize(moved).Single();
        check(Math.Abs(relocated.Anchor.Time - 150) < .001 && saved.Members.Select(p => p.Raw)
            .SequenceEqual(relocated.Members.Select(p => p.Raw)), "整组平移不拟合也不重采样");
        var clip = AlphaClip.Read(reopened).First(c => c.Token == saved.Anchor).Fold(saved);
        check(clip.Automation == saved && clip.Start == saved.Anchor.Time && clip.Length == saved.Duration && clip.Resizable,
            "顶部单个片段覆盖整条曲线，避免误改首段时长");

        GeneratedMoves(check, codec);
        MovedCurveEditing(check, codec);
        SharedCurveMoves(check, codec);
        SampledCurveMoves(check, codec);
        CurveMoveRoundTrips(check, codec);
        SampledStreamTransfer(check, codec);
        CutPasteAtTrailingTempo(check, codec);
        ResizeOnRuler(check, codec);
        ResizeAtMinimum(check, codec);
        SampledRetimes(check, codec);
        SampledSeparateClose(check, codec);

        var shorterMap = Read(clip.Write(formatted, reopened, 0, clip.Start, 824, 4, true));
        var shortened = AlphaAutomation.Recognize(shorterMap).Single();
        check(Math.Abs(shortened.Duration - (2 * 60000d / 180 + 2 * 15000d / 150)) < .001 && saved.Values.SequenceEqual(shortened.Values) &&
            saved.Points.Length == shortened.Points.Length && shortened.Stop == null,
            "A 64-segment curve snaps across the tempo change without changing its values or segment count");
        double minLength = clip.SnapAutomationLength(reopened, clip.Start + 1, 192);
        check(minLength >= 64 && Math.Abs(minLength - 37 * (60000d / 180 / 192)) < .001,
            "The earliest legal subdivision keeps at least 1 ms per segment");
        const string points = "(120){8}<SV*-2>1,<SV*0>2,<SV*2>3,<SV*1>4,5,E";
        var pointMap = Read(points);
        var originalRun = AlphaAutomation.Recognize(pointMap).Single();
        var plain = new AlphaAutomation(pointMap, originalRun.Anchor, "", originalRun);
        var shrunk = plain.Retime(250);
        var newRun = AlphaAutomation.Recognize(Read(shrunk.Apply(points, 0))).Single();
        check(newRun.Duration == 250 && newRun.Points.Select(p => p.Raw).SequenceEqual(originalRun.Points.Select(p => p.Raw)),
            "手写连续 SV 拖尾不改采样值，不转换成过渡指令");
        var collide = plain.Retime(1000);
        check(collide.NeedsConfirmation && collide.Conflicts is [{ Raw: "<SV*1>" }], "拖尾跨越额外 SV 须确认");
        bool denied = false;
        try { collide.Apply(points, 0); }
        catch (InvalidOperationException) { denied = true; }
        check(denied && AlphaAutomation.Recognize(Read(collide.Apply(points, 0, true))).Single().Duration == 1000,
            "未经确认不修改原文，确认后覆盖目标内冲突");
        const string overlap = "(120){16}\n@{16}8,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,\n" +
            ",,,<SV*-2>,{4}{2}{4}<VIGNETTE*(False,8:1)>{16}<ALPHAV*0.99>,<SV*0>,{8}{16},<SV*2>," +
            "{8}{4}{16}<SV*1>2h[16:2]/1h[16:2],,,4/6,{4}{8},{8}2/1,3/4,5/7,4/8,E";
        var multiStream = codec.Parse(overlap, 11935.678);
        var simultaneous = AlphaAutomation.Recognize(multiStream).Single();
        var overlayEdit = new AlphaAutomation(multiStream, simultaneous.Anchor, "", simultaneous);
        var newSv = overlayEdit.Prepare(new(2026.53, false, new("倍率", -2, 2), AutomationCurve.InOut, 19));
        var checkedMap = codec.Parse(newSv.Apply(overlap, 11935.678, true), 11935.678);
        check(checkedMap.Errors.Count == 0 && checkedMap.Notes.Count == multiStream.Notes.Count &&
            checkedMap.Notes.OrderBy(n => n.Position).Zip(multiStream.Notes.OrderBy(n => n.Position)).All(p =>
                p.First.Raw == p.Second.Raw && p.First.Stream == p.Second.Stream && Math.Abs(p.First.Time - p.Second.Time) <= .001),
            "分拍尾差造成同拍跨流排序变化时，按原文顺序核对，不误报音符改变");

        const string axis = "(120){4}<SIZE*tap=(1,0.5)>1,2,3,4,E";
        var originalScale = Read(axis);
        var scale = new AlphaAutomation(originalScale, originalScale.Alpha!.Tokens[0], "tap");
        var horizontal = scale.Fields.Single(f => f.Label.Trim() == "X 倍率");
        var scaled = scale.Prepare(new(500, false, horizontal with { End = 1.5 }, AutomationCurve.Out, 4));
        var scaleRun = AlphaAutomation.Recognize(Read(scaled.Apply(axis, 0))).Single();
        check(scaleRun.Label == horizontal.Label && scaleRun.Target == "tap" && scaleRun.Points.All(t => t.Raw.Contains(",0.5)")),
            "独立 X 轴缩放的折叠保留 Y 轴和作用对象");

        const string handmade = "(120){8}<HS*1>1,<HS*1.5>2,<HS*2>3,,<HS*3>4,E";
        var original = Read(handmade);
        var recognized = AlphaAutomation.Recognize(original).Single();
        check(recognized.Points.Length == 3 && original.Alpha!.Tokens.Count == 4, "等间隔手写点折叠，间隔断开不跨组");
        foreach (string text in new[] {
            "<HS*1>,<HS*2>,<HS*1>,", "<SV*tap=1>,<SV*hold=2>,<SV*tap=3>,",
            "<HS*tap=1>,<HS*tap=2,hold=3>,<HS*tap=3>,", "<FAKE*tap=True,hold=True>,<FAKE*tap=False>,",
            "<MOVE*(True,1,2)>,<MOVE*(True,2,3)>,<MOVE*(True,3,4)>,",
            "<ALPHA*0.2>,<ALPHA*0.4>,,<ALPHA*0.6>," })
            check(AlphaAutomation.Recognize(Read("(120){4}" + text + "E")).Count == 0, "不误合并 " + text);
    }

    static void BeatDurationMoves(Action<bool, string> check, Codec codec)
    {
        const string source = "(120){4}<SV*tap=(1,2,4:1,linear)>1,<SV*tap=(2,3,4:1,linear)>2,(240)3,4,5,6,7,8,E";
        var before = codec.Parse(source, 0);
        var run = AlphaAutomation.Recognize(before).Single();
        check(run.SegmentCount == 2 && run.Duration == 1000, "Beat-encoded transition fixture folds to 1000 ms");
        string moved = AlphaEditing.EditEvents(source, before, 0, run.Members.ToArray(), 500);
        var after = codec.Parse(moved, 0);
        var movedRun = AlphaAutomation.Recognize(after).SingleOrDefault();
        check(movedRun != null && Math.Abs(movedRun.Duration - 1000) < .001,
            $"Moving folded beat-encoded transitions across a tempo change preserves elapsed duration ({moved} / {movedRun?.Duration})");
        var reopened = new Document("&inote_4=" + moved) { Level = 4 }.Read(codec);
        var reopenedRun = AlphaAutomation.Recognize(reopened).SingleOrDefault();
        check(reopenedRun != null && Math.Abs(reopenedRun.Duration - 1000) < .001 &&
            reopened.Notes.Select(n => n.Time).SequenceEqual(after.Notes.Select(n => n.Time)) &&
            reopened.Tempos.Select(t => (t.Time, t.Bpm)).SequenceEqual(after.Tempos.Select(t => (t.Time, t.Bpm))),
            "Frozen folded transitions survive export/reopen without moving notes or tempos");

        var offGrid = "(120){4}<SV*tap=(1,2,4:1,linear)>1,<SV*tap=(2,3,4:1,linear)>{#0.500005}2,(240){4}3,4,5,6,7,8,E";
        var offGridMap = codec.Parse(offGrid, 0);
        var offGridRun = AlphaAutomation.Recognize(offGridMap).Single();
        var offGridText = AlphaEditing.EditEvents(offGrid, offGridMap, 0,
            offGridRun.Members.ToArray(), 500);
        var offGridAfter = codec.Parse(offGridText, 0);
        var offGridReopened = new Document("&inote_4=" + offGridText) { Level = 4 }.Read(codec);
        check(AlphaAutomation.Recognize(offGridAfter).SingleOrDefault()?.Duration == 1000 &&
            AlphaAutomation.Recognize(offGridReopened).SingleOrDefault()?.Duration == 1000,
            "Beat transition duration follows the actual reused cell across a BPM boundary after export/reopen");

        const string reverse = "(240){4}<SV*tap=(1,2,4:1,linear)>1,<SV*tap=(2,3,4:1,linear)>2,(120)3,4,5,6,7,8,E";
        var reverseMap = codec.Parse(reverse, 0);
        var reverseRun = AlphaAutomation.Recognize(reverseMap).Single();
        var reverseAfter = codec.Parse(AlphaEditing.EditEvents(reverse, reverseMap, 0, reverseRun.Members.ToArray(), 500), 0);
        check(AlphaAutomation.Recognize(reverseAfter).SingleOrDefault()?.Duration == 500,
            "Reverse tempo direction preserves the folded elapsed duration");

        var partialMap = codec.Parse(source, 0);
        var partial = AlphaAutomation.Recognize(partialMap).Single().Members.Last();
        var partialAfter = codec.Parse(AlphaEditing.EditEvents(source, partialMap, 0, [partial], 500), 0);
        var partialToken = partialAfter.Alpha!.Tokens.Single(t => t.Name == "SV" && t.Time == 1000);
        check(partialToken.Raw.Contains("0.5", StringComparison.Ordinal) && partialToken.Time == 1000,
            "Partial selection freezes only a moved folded member when its tempo context changes");

        string unchanged = AlphaEditing.EditEvents(source, partialMap, 0,
            AlphaAutomation.Recognize(partialMap).Single().Members.ToArray(), 100);
        check(unchanged.Contains("4:1", StringComparison.Ordinal),
            "Beat-encoded raw values remain unchanged when the move keeps their tempo context");
        const string standalone = "(120){4}<SV*tap=(1,2,4:1,linear)>1,(240)2,3,4,E";
        var standaloneMap = codec.Parse(standalone, 0);
        var standaloneToken = standaloneMap.Alpha!.Tokens.Single(t => t.Name == "SV");
        var standaloneAfter = codec.Parse(AlphaEditing.EditEvents(standalone, standaloneMap, 0,
            [standaloneToken], 500), 0);
        check(standaloneAfter.Alpha!.Tokens.Single(t => t.Name == "SV").Raw == standaloneToken.Raw,
            "Moving an ungrouped authored transition does not change its beat-encoded semantics");
        var single = codec.Parse(source, 0);
        var second = AlphaAutomation.Recognize(single).Single().Members.Last();
        string dragSingle = AlphaEditing.WritePlaced(source, single, 0, 1000, 0,
            second.Raw, second, out var singlePlacement);
        var dragSingleMap = codec.Parse(dragSingle, 0);
        check(singlePlacement.Position == second.Position && singlePlacement.Time == 1000 &&
            singlePlacement.Raw.Contains("0.5", StringComparison.Ordinal) &&
            dragSingleMap.Alpha!.Tokens.Any(t => t.Name == "SV" && t.Time == 0 &&
                t.Raw == AlphaAutomation.Recognize(single).Single().Anchor.Raw) &&
            AlphaClip.Read(dragSingleMap).Single(t => t.Token.Name == "SV" && t.Start == 1000).Length == 500 &&
            dragSingleMap.Alpha.Tokens.Any(t => t.Name == "SV" &&
                t.Time == singlePlacement.Time && t.Raw == singlePlacement.Raw),
            "Single-member drag resolves the rewritten selected placement at its actual destination");

        const string overlay = "(120){4}@*{4}<SV*tap=(1,2,4:1,linear)>1,<SV*tap=(2,3,4:1,linear)>2,*@1,2,(240)3,4,5,6,7,8,E";
        var overlayMap = codec.Parse(overlay, 0);
        var overlayRun = AlphaAutomation.Recognize(overlayMap).Single();
        var overlayAfter = codec.Parse(AlphaEditing.EditEvents(overlay, overlayMap, 0,
            overlayRun.Members.ToArray(), 500), 0);
        var overlayMoved = AlphaAutomation.Recognize(overlayAfter).SingleOrDefault();
        check(overlayMoved != null && overlayMoved.Anchor.Stream == overlayRun.Anchor.Stream &&
            Math.Abs(overlayMoved.Duration - overlayRun.Duration) < .001,
            "Overlay folded transitions preserve elapsed duration across inherited tempo changes");

        const string explicitOverlay = "(120){4}@*{4}<SV*tap=(1,2,4:1,linear)>1,{#0.500005}<SV*tap=(2,3,4:1,linear)>2,(240){4}3,4,5,6,*@1,2,3,4,5,6,7,E";
        var explicitMap = codec.Parse(explicitOverlay, 0);
        var explicitRun = AlphaAutomation.Recognize(explicitMap).Single();
        var explicitText = AlphaEditing.EditEvents(explicitOverlay, explicitMap, 0,
            explicitRun.Members.ToArray(), 500);
        var explicitAfter = codec.Parse(explicitText, 0);
        var explicitReopened = new Document("&inote_4=" + explicitText) { Level = 4 }.Read(codec);
        check(AlphaAutomation.Recognize(explicitAfter).SingleOrDefault()?.Duration == explicitRun.Duration &&
            AlphaAutomation.Recognize(explicitReopened).SingleOrDefault()?.Duration == explicitRun.Duration,
            "Explicit overlay BPM boundary uses the actual reused cell when freezing transition durations");

        const string rotation = "(120){4}<ROTATE*(True,0,0,True)><ROTATE*(True,30,0.5,True)>1,<ROTATE*(True,60,0.5,True)>2,<ROTATE*(False,4:1,True)>3,(240)4,5,6,7,8,E";
        var rotationMap = codec.Parse(rotation, 0);
        var rotationRun = AlphaAutomation.Recognize(rotationMap).Single();
        var rotationAfter = codec.Parse(AlphaEditing.EditEvents(rotation, rotationMap, 0,
            rotationRun.Members.ToArray(), 500), 0);
        var movedRotation = AlphaAutomation.Recognize(rotationAfter).SingleOrDefault();
        check(movedRotation != null && movedRotation.Stop?.Time == 1500 &&
            AlphaArgument.Parse(movedRotation.Stop.Raw).Any(a => a.Value == "0.5"),
            "Beat-written grouped closing transition remains folded and frozen in seconds");
        const string shake = "(120){4}<SHAKE*(True,0.5,1,30,0)>1,<SHAKE*(True,0.5,2,30,0)>2,<SHAKE*(True,0.5,3,30,0)><SHAKE*(False,4:1)>3,(240)4,5,6,7,8,E";
        var shakeMap = codec.Parse(shake, 0);
        var shakeRun = AlphaAutomation.Recognize(shakeMap).Single();
        var shakeAfter = codec.Parse(AlphaEditing.EditEvents(shake, shakeMap, 0,
            shakeRun.Members.ToArray(), 500), 0);
        var movedShake = AlphaAutomation.Recognize(shakeAfter).SingleOrDefault();
        check(movedShake != null && movedShake.SegmentCount == 2 && movedShake.Stop?.Time == 1500 &&
            AlphaArgument.Parse(movedShake.Stop.Raw).Any(a => a.Value == "0.5"),
            "Beat-written sampled SHAKE close remains folded and frozen in seconds");

        const string media = "(120){4}<PVOVERLAY*(True,media/a.png,4:1)>1,<PVOVERLAY*(False,4:1)>2,(240)3,4,5,6,7,8,E";
        var mediaMap = codec.Parse(media, 0);
        var mediaRun = AlphaAutomation.Recognize(mediaMap).Single();
        var mediaMembers = mediaRun.Members.ToArray();
        string mediaMoveHere = AlphaEditing.EditEvents(media, mediaMap, 0, mediaMembers, 500,
            out var mediaPlacements);
        var mediaAfter = codec.Parse(mediaMoveHere, 0);
        var mediaTokens = mediaAfter.Alpha!.Tokens.Where(t => t.Name == "PVOVERLAY").ToArray();
        var mediaClip = AlphaClip.Read(mediaMap).Single(c => c.MediaOn);
        string mediaDrag = mediaClip.Write(media, mediaMap, 0, 500, mediaClip.Length, 4, resize: false);
        var draggedMediaTokens = codec.Parse(mediaDrag, 0).Alpha!.Tokens.Where(t => t.Name == "PVOVERLAY").ToArray();
        check(mediaTokens.All(t => t.Raw.Contains("4:1", StringComparison.Ordinal)) &&
            draggedMediaTokens.All(t => t.Raw.Contains("4:1", StringComparison.Ordinal)) &&
            mediaPlacements.All(p => mediaTokens.Any(t => t.Raw == p.Raw && t.Stream == p.Stream && Math.Abs(t.Time - p.Time) < .01)),
            "Native media drag and Move Here preserve authored durations and commit placements");

        const string tail = "(120){4}<SV*1>1,<SV*2>2,<SV*3>3,4,5,6,(240)E";
        var tailMap = codec.Parse(tail, 0);
        var tailMembers = AlphaAutomation.Recognize(tailMap).Single().Members.ToArray();
        var tailAfter = codec.Parse(AlphaEditing.EditEvents(tail, tailMap, 0, tailMembers, 2500), 0);
        check(tailAfter.Alpha!.Tokens.Where(t => t.Name == "SV").Select(t => t.Time).Order()
                .SequenceEqual(new[] { 2500d, 3000d, 3500d }) && tailAfter.At(3000).Bpm == 240 &&
            tailAfter.Notes.Select(n => n.Time).SequenceEqual(tailMap.Notes.Select(n => n.Time)),
            "Batched tail move inserts after trailing tempo directives without changing timing");
        VerifyBatchedTail("(120){4}<SV*tap=(1,2,4:1,linear)>1,<SV*tap=(2,3,4:1,linear)>2,<SV*tap=(3,4,4:1,linear)>3,4,5,6,(240)E || END", "comments after the parsed E");
        VerifyBatchedTail("(120){4}<SV*1>1,<SV*2>2,<SV*3>3,4,5,6,(240)E || END", "sampled points before comments");
        VerifyBatchedTail("(120){4}<SV*tap=(1,2,4:1,linear)>1,<SV*tap=(2,3,4:1,linear)>2,<SV*tap=(3,4,4:1,linear)>3,4,5,6,{8}E", "trailing division");
        VerifyBatchedTail("(120){4}<SV*1>1,<SV*2>2,<SV*3>3,4,5,6,{8}E", "sampled points with trailing division");

        void VerifyBatchedTail(string text, string label)
        {
            try
            {
                var map = codec.Parse(text, 0);
                var members = AlphaAutomation.Recognize(map).Single().Members.ToArray();
                string movedText = AlphaEditing.EditEvents(text, map, 0, members, 2500, out var placements);
                var movedMap = codec.Parse(movedText, 0);
                var reopened = new Document("&inote_5=" + movedText) { Level = 5 }.Read(codec);
                double[] expected = [2500, 3000, 3500];
                bool Placed(Chart chart) => placements.All(p => chart.Alpha!.Tokens.Any(t => t.Raw == p.Raw &&
                    t.Stream == p.Stream && Math.Abs(t.Time - p.Time) < .01)) &&
                    chart.Alpha!.Tokens.Where(t => t.Name == "SV").Select(t => t.Time).Order().SequenceEqual(expected);
                check(Placed(movedMap) && Placed(reopened), $"Batched tail retains every member at {label} after export/reopen");
            }
            catch (FormatException)
            {
                check(false, $"Batched tail move is accepted with {label}");
            }
        }
    }

    static void GeneratedMoves(Action<bool, string> check, Codec codec)
    {
        const string rotate = "<ROTATE*(True,30,0.25,True)>";
        const double duration = 1999.992;
        foreach (var (source, steps, destination) in new[]
        {
            ($"(120){{4}}{rotate}1,2,(180)3,4,5,6,7,8,E", 8, 1250d),
            ($"(120){{4}}{rotate}1,2,(240)3,4,5,6,7,8,E", 32, 1062.5),
            ($"(120){{4}}\n@{{4}}{rotate}1,2,3,4,5,6,7,8,\n1,2,(240)3,4,5,6,7,8,E", 32, 1062.5),
            ($"(120){{4}}\n@{{4}}{rotate}1,2,(137)3,4,5,6,7,8,\n1,2,3,4,E", 32, 1000 + 15000d / 137),
        })
        {
            var before = codec.Parse(source, 0);
            string text = GenerateCurve(codec, source, "ROTATE", duration, steps, 0, 80);
            var map = codec.Parse(text, 0);
            var original = AlphaAutomation.Recognize(map).Single();
            var raw = original.Members.Select(t => t.Raw).ToArray();
            int stream = original.Anchor.Stream;
            foreach (double time in new[] { destination, 0, destination, 0 })
            {
                var run = AlphaAutomation.Recognize(map).Single(r => !r.IsPair);
                var clip = AlphaClip.Read(map).Single(c => c.Token == run.Anchor).Fold(run);
                if (original.Anchor.Stream == 0)
                    text = clip.Write(text, map, 0, time, clip.Length, 4, resize: false);
                else
                {
                    int target = time == 0 ? original.Anchor.Stream : 0;
                    text = AlphaEditing.EditEvents(text, map, 0, run.Members.ToArray(), time - run.Anchor.Time, destinationStream: target);
                    stream = target;
                }
                var document = new Document("&inote_4=" + text) { Level = 4 };
                Verify(new Document(document.ExportText()) { Level = 4 }.Read(codec), time);
                map = codec.Parse(text, 0);
                Verify(map, time);
            }

            void Verify(Chart after, double time)
            {
                var runs = AlphaAutomation.Recognize(after);
                var run = runs.SingleOrDefault();
                check(after.Errors.Count == 0 && run != null && run.Anchor.Stream == stream && run.SegmentCount == steps && run.Stop != null &&
                    run.Points[1].Time == run.Anchor.Time && run.Duration == original.Duration &&
                    run.Values.SequenceEqual(original.Values) && run.Members.Select(t => t.Raw).SequenceEqual(raw),
                    $"Moving the {steps}-segment rotation to {time} preserves every member and the close");
                check(run!.Members.Select((t, i) => Math.Abs(t.Time - (time + Math.Max(0, i - 1) * duration / steps)))
                    .All(error => error < .010001), "Moved members keep their elapsed offsets within the cell minimum");
                check(SameMoveTiming(before, after), "Rotation moves keep legal cells, notes and tempos");
            }
        }

        // Each start is individually close to the encoded schedule, but the offsets
        // cannot all come from rounding one elapsed-time curve at cell boundaries.
        const string separate = "(120){#0.500015}<SV*tap=(1,2,0.5,linear)>,{#0.49997}<SV*tap=(2,3,0.5,linear)>,<SV*tap=(3,4,0.5,linear)>,E";
        var independent = codec.Parse(separate, 0);
        check(independent.Errors.Count == 0 && AlphaAutomation.Recognize(independent).All(r => r.SegmentCount < 3),
            "Independent transitions with incompatible offsets do not fold together");
    }

    static void MovedCurveEditing(Action<bool, string> check, Codec codec)
    {
        const string rotate = "<ROTATE*(True,30,0.25,True)>";
        const int steps = 32;
        Document Export(string source) => new(new Document("&inote_4=" + source) { Level = 4 }.ExportText()) { Level = 4 };
        string mixedSource = $"(120){{4}}{rotate}1,<SV*1>2,(240)3,4,5,6,7,8,1,2,3,4,E";
        const double mixedDuration = 1999.986;
        string generated = GenerateCurve(codec, mixedSource, "ROTATE", mixedDuration, steps, 0, 80);
        var initial = codec.Parse(generated, 0);
        var original = AlphaAutomation.Recognize(initial).Single();
        var sv = initial.Alpha!.Tokens.Single(t => t.Name == "SV");
        int coincident = Array.FindIndex(original.Points, t => t.Time == sv.Time);
        double[] destinations = [1062.5, 1125, 1062.5, 0];
        var curveOnlyTimes = new double[destinations.Length][];
        foreach (bool mixed in new[] { false, true })
        {
            string text = generated;
            var chart = initial;
            for (int i = 0; i < destinations.Length; i++)
            {
                double destination = destinations[i];
                var run = AlphaAutomation.Recognize(chart).Single();
                var selected = mixed ? chart.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent) : run.Members;
                text = AlphaEditing.EditEvents(text, chart, 0, selected.ToArray(), destination - run.Anchor.Time);
                chart = codec.Parse(text, 0);
                foreach (var after in new[] { chart, Export(text).Read(codec) })
                {
                    check(SameMoveTiming(initial, after), "Mixed moves keep legal cells, notes and tempos");
                    var runs = AlphaAutomation.Recognize(after);
                    check(runs is [{ SegmentCount: steps, Stop: not null }], "Repeated mixed and curve-only moves keep the whole rotation folded");
                    var moved = runs.Single();
                    var times = moved.Members.Select(t => t.Time).ToArray();
                    check(moved.Members.Select(t => t.Raw).SequenceEqual(original.Members.Select(t => t.Raw)) &&
                        times.Select((time, member) => Math.Abs(time - destination - Math.Max(0, member - 1) * mixedDuration / steps))
                            .All(error => error < .010001), "Mixed moves preserve the encoded elapsed schedule and all raw commands");
                    if (!mixed) curveOnlyTimes[i] = times;
                    else check(times.Zip(curveOnlyTimes[i]).All(p => Math.Abs(p.First - p.Second) < .001),
                        "Including a coincident SV does not shift the curve relative to moving it alone");
                    var movedSv = after.Alpha!.Tokens.Single(t => t.Name == "SV");
                    check(movedSv.Raw == sv.Raw && movedSv.Time == (mixed ? times[coincident] : sv.Time) &&
                        (!mixed || (movedSv.Position < moved.Points[coincident].Position) ==
                            (sv.Position < original.Points[coincident].Position)), "Only a selected SV moves, staying coincident and in source order");
                }
            }
        }

        string source = $"(120){{4}}{rotate}1,2,(240)3,4,5,6,7,8,1,2,{{16}}3,4,E";
        string created = GenerateCurve(codec, source, "ROTATE", 1999.992, steps, 0, 80);
        var beforeMove = codec.Parse(created, 0);
        var toMove = AlphaAutomation.Recognize(beforeMove).Single();
        string movedText = AlphaEditing.EditEvents(created, beforeMove, 0, toMove.Members.ToArray(), 1062.5);
        var document = Export(movedText);
        var reopened = document.Read(codec);
        var pair = AlphaAutomation.Recognize(reopened).Single();
        var model = new AlphaAutomation(reopened, pair.Anchor, pair.Target, pair);
        check(pair.Stop != null && Math.Abs(pair.Stop.Time - pair.Anchor.Time - pair.Duration) > Cell.MinimumStepMs &&
            model.Stop == pair.Stop, "The reopened editor owns the close even when head and tail rounded apart");
        foreach (bool close in new[] { false, true })
        foreach (double duration in new[] { pair.Duration, 1500d })
        {
            var plan = model.Prepare(new(duration, close, model.Fields[0], AutomationCurve.InOut, steps));
            check(plan.NeedsConfirmation && plan.Conflicts.Length == 0, "Rewriting a rounded pair does not report the old close as a conflict");
            var edited = Export(plan.Apply(document.Get(document.Key), 0, true)).Read(codec);
            check(SameMoveTiming(beforeMove, edited), "Rewriting the moved curve keeps legal cells, notes and tempos");
            var result = AlphaAutomation.Recognize(edited).Single();
            var stops = edited.Alpha!.Tokens.Where(t => t.Raw.StartsWith("<ROTATE*(False", StringComparison.Ordinal)).ToArray();
            check(result.SegmentCount == steps && (close
                ? stops is [var stop] && stop == result.Stop && stop.Raw == pair.Stop!.Raw &&
                    Math.Abs(stop.Time - (result.Anchor.Time + duration)) < .010001
                : stops.Length == 0 && result.Stop == null), "Rewriting replaces or removes the old close without leaving an extra command");
        }
    }

    static void SharedCurveMoves(Action<bool, string> check, Codec codec)
    {
        const string source = "(120){4}<ROTATE*(True,30,0.25,True)><SV*tap=1>1,2,(240)3,4,5,6,7,8,1,2,3,4,E";
        string Generate(double rotation, double sv, int steps) => GenerateCurve(codec,
            GenerateCurve(codec, source, "ROTATE", rotation, 32, 80, 0), "SV", sv, steps, 1, 3, close: false);

        double[] repeated = [1062.5, 1125, 1062.5, 0];
        foreach (var (rotationDuration, duration, steps, targets) in new[] {
            (1999.986, 1999.986, 8, repeated), (1999.986, 1999.992, 32, repeated), (1999.986, 2000d, 4, repeated),
            (2000d, 1999.984, 8, new[] { 1062.5, 0d, 1062.5, 0d }),
            (2000.008, 1999.986, 16, new[] { 1062.5, 1125d }),
            (1999.978, 1999.995, 2, new[] { 125d, 0d, 62.5, 0d }) })
        {
            string text = Generate(rotationDuration, duration, steps);
            var chart = codec.Parse(text, 0);
            check(AlphaAutomation.Recognize(chart) is { Count: 2 } runs &&
                runs.Any(r => r.Anchor.Name == "ROTATE" && r.SegmentCount == 32 && r.Stop != null) &&
                runs.Any(r => r.Anchor.Name == "SV" && r.SegmentCount == steps && r.Stop == null),
                "Generated ROTATE and SV start fully folded");
            if (steps == 2)
                check(MoveBatches(chart).Count() == 34 && AlphaAutomation.Recognize(chart).Select(r => r.Anchor.Time).Distinct().Count() == 1,
                    "The two-segment regression starts with a shared head and distinct middle cells");
            CheckCurveMoves(check, codec, text, targets.Select(t => ((int?)null, (double?)t)));
        }

        string blocked = Generate(1999.986, 2000.008, 32);
        var grid = codec.Parse(blocked, 0);
        bool rejected = false;
        try { AlphaEditing.EditEvents(blocked, grid, 0, AlphaAutomation.Recognize(grid).SelectMany(r => r.Members).ToArray(), 1062.5); }
        catch (FormatException) { rejected = true; }
        check(rejected, "Reject a shared move when neither existing nor new cells fit both schedules");
    }

    static void ResizeOnRuler(Action<bool, string> check, Codec codec)
    {
        const string on = "<ROTATE*(True,30,0.25,True)>", off = "<ROTATE*(False,True)>";
        foreach (var (source, divisor, cursor, expected, label) in new[]
        {
            ($"(120){{4}}@*{{4}}{on},,{off},,,*@1,2,(240)3,4,5,6,E", 4, 1313d, 1312.5, "inherited overlay, speeding up"),
            ($"(120){{4}}@*{{4}}{on},,(240){off},,,*@1,2,3,4,5,6,E", 4, 1313d, 1312.5, "explicit overlay, speeding up"),
            ($"(120){{4}}@*{{#0.03}},{{4}}{on},,{off},,,*@1,2,(90)3,4,5,6,E", 3, 1223d, 1000 + 20000d / 90,
                "off-grid head, slowing down into a fractional subdivision"),
            ($"(150){{4}}@*{{4}}{on},,{off},,,*@1,{{24}},(300){{8}},{{4}}2,3,4,5,E", 4, 460d, 1400d / 3,
                "truncated subdivision at a tempo boundary"),
            ($"(120){{4}}@*{{#0.1245}},{{4}}{on},,{off},,,*@1,2,3,4,5,E", 4, -10d, 250d,
                "pair minimum skips a line less than 1 ms after the head"),
        })
        {
            var map = codec.Parse(source, 0);
            var run = AlphaAutomation.Recognize(map).Single();
            var clip = AlphaClip.Read(map).Single(c => c.Token == run.Anchor).Fold(run);
            var text = clip.Write(source, map, 0, clip.Start, cursor - clip.Start, divisor, true);
            var after = codec.Parse(text, 0);
            var resized = AlphaAutomation.Recognize(after).Single();
            check(after.Errors.Count == 0 && resized.IsPair && resized.Anchor.Time == clip.Start &&
                resized.Anchor.Raw == on && resized.Stop?.Raw == off && Math.Abs(resized.Stop.Time - expected) < .001 &&
                map.Notes.Select(n => (n.Stream, n.Time, n.Raw)).SequenceEqual(after.Notes.Select(n => (n.Stream, n.Time, n.Raw))),
                $"Folded resize follows the ruler ({label}): expected {expected} ms, got {resized.Stop?.Time} ms");
        }
    }

    static void ResizeAtMinimum(Action<bool, string> check, Codec codec)
    {
        const string on = "<ROTATE*(True,30,0.25,True)>", off = "<ROTATE*(False,True)>";
        foreach (var (source, cursor, expected, minimum, label) in new[]
        {
            ($"(180){{8}},{{#0.249}},{{4}}{on},,{off},,,E", 0d, 1250d / 3, 1, "fractional main tick"),
            ("(180){4}@*{8},{#0.248},{4}<SV*1>,<SV*2>,<SV*3>,,,*@1,2,3,4,E", 0d, 1250d / 3, 2, "fractional inherited tick"),
            ($"(120){{#1.0231}},{{#0.001}}{on},(180){{4}},,{off},,,E", 1024.1, 1024.1, 1, "tempo marker at the exact minimum"),
            ($"(120){{#0.124}},{{#0.000995}}{on},{{4}}1,,{off},,,E", 125d, 250d, 1, "adjacent note makes the pair too short"),
            ("(120){#0.123},{#0.001995}<SV*1>,{#0.498005}1,{4}<SV*2>,<SV*3>,,,E", 125d, 250d, 2, "adjacent note makes the sampled run too short"),
        })
        {
            var map = codec.Parse(source);
            var run = AlphaAutomation.Recognize(map).Single();
            var clip = AlphaClip.Read(map).Single(c => c.Token == run.Anchor).Fold(run);
            var ruler = AlphaEditing.Ruler(map, AlphaEditing.Stream(map, run.Anchor.Stream));
            check(clip.SnapAutomationLength(ruler, cursor, 4) == minimum, $"Normalize the nominal minimum: {label}");
            var text = clip.Write(source, map, 0, clip.Start, cursor - clip.Start, 4, true);
            var after = codec.Parse(text);
            var resized = AlphaAutomation.Recognize(after).Single();
            double tail = resized.Stop?.Time ?? resized.Points[^1].Time;
            check(Math.Abs(tail - expected) < .000001 && resized.Duration >= minimum - 1e-9 &&
                resized.Anchor.Time == clip.Start && resized.Values.SequenceEqual(run.Values) && resized.Stop?.Raw == run.Stop?.Raw &&
                map.Notes.Select(n => (n.Stream, n.Time, n.Raw)).SequenceEqual(after.Notes.Select(n => (n.Stream, n.Time, n.Raw))),
                $"Keep the first legal resize endpoint and preserve notes: {label}, expected {expected} ms, got {tail} ms");
        }
    }

    static void SampledRetimes(Action<bool, string> check, Codec codec)
    {
        const string source = "(120){8}<SV*1>1,<SV*2>2,<SV*3>3,<SV*4>4,(240)<SV*5>5,6,7,8,E";
        const string descending = "(120){4}\n@{#0.000995}<SV*tap=5>1,{#0.249005},{8}<SV*tap=4>2," +
            "<SV*tap=3>3,<SV*tap=2>4,(239.99)<SV*tap=1>5,6,7,8,\n1,2,(180)3,4,E";
        foreach (var (text, stream, target, durations) in new[]
        {
            (source, 0, "", new[] { 2000.024, 1000, 2000.024 }),
            (descending, 1, "tap", new[] { 4d, 2000.024, 4d }),
        })
        {
            string draft = text;
            var original = codec.Parse(draft, 0);
            var map = original;
            var run = AlphaAutomation.Recognize(map).Single();
            var commands = run.Points.Select(t => t.Raw).ToArray();
            foreach (double duration in durations)
            {
                var plan = new AlphaAutomation(map, run.Anchor, run.Target, run).Retime(duration);
                draft = plan.Apply(draft, 0, out var applied);
                var exported = new Document("&inote_4=" + draft) { Level = 4 }.ExportText();
                var reopened = new Document(exported) { Level = 4 };
                map = reopened.Read(codec);
                draft = reopened.Get("inote_4");
                foreach (var chart in new[] { applied, map })
                {
                    run = AlphaAutomation.Recognize(chart).Single();
                    check(chart.Errors.Count == 0 && run.SegmentCount == 4 && run.Anchor.Stream == stream &&
                        run.Target == target && run.Points.Select(t => t.Raw).SequenceEqual(commands) &&
                        (duration != 4 || run.Points[1].Time - run.Anchor.Time < 1) &&
                        Math.Abs(run.Duration - duration) <= Cell.MinimumStepMs &&
                        run.Points.Zip(plan.Output).All(p => Math.Abs(p.First.Time - p.Second.Time) <= Cell.MinimumStepMs),
                        $"Sampled retime retains the full fold and sample order at {duration} ms (stream {stream})");
                    check(AlphaEditing.Stream(chart, stream).Cells.All(c => c.Step >= Cell.MinimumStepMs) &&
                        chart.Notes.Count == original.Notes.Count && chart.Notes.OrderBy(n => n.Position)
                            .Zip(original.Notes.OrderBy(n => n.Position)).All(p => p.First.Raw == p.Second.Raw &&
                            p.First.Stream == p.Second.Stream && Math.Abs(p.First.Time - p.Second.Time) < .001) &&
                        chart.Tempos.Count == original.Tempos.Count && chart.Tempos.Zip(original.Tempos).All(p =>
                            p.First.Bpm == p.Second.Bpm && Math.Abs(p.First.Time - p.Second.Time) < .001),
                        "Retime and export keep legal cells, notes and tempos");
                }
            }
        }

        foreach (var (manual, segments) in new[]
        {
            ("(120){#0.1}<SV*1>,<SV*2>,{#0.100026}<SV*3>,{#0.1}<SV*4>,<SV*5>,E", 2),
            ("(120){#0.1}<SV*tap=1>,<SV*tap=2,hold=4>,<SV*tap=3>,<SV*hold=5>,E", 0),
            ("(120){#0.1}<SV*1>,<SV*2>,<SV*1>,E", 0),
            ("(120){#0.00098}<SV*1>,<SV*2>,<SV*3>,E", 0),
        })
        {
            var chart = codec.Parse(manual, 0);
            var runs = AlphaAutomation.Recognize(chart);
            check(chart.Errors.Count == 0 && (segments == 0 ? runs.Count == 0 : runs.Single().SegmentCount == segments),
                "Incompatible timing, multi-target edits, reversals and sub-minimum cadences remain boundaries");
        }
    }

    static void SampledSeparateClose(Action<bool, string> check, Codec codec)
    {
        const string off = "<SHAKE*(False)>";
        string draft = "(120.001){#0.25}<SHAKE*(True,0.5,1,30,0)>1,<SHAKE*(True,0.5,2,30,0)>2," +
            "<SHAKE*(True,0.5,3,30,0)>3,<SHAKE*(True,0.5,4,30,0)>4,5,6,7,8," + off + "1,2,E";
        var map = codec.Parse(draft, 0);
        foreach (var (length, expectedLength) in new[] { (2000d, 16 * 15000 / 120.001), (750d, 6 * 15000 / 120.001) })
        {
            var run = AlphaAutomation.Recognize(map).Single();
            var clip = AlphaClip.Read(map).Single(c => c.Token == run.Anchor).Fold(run);
            draft = clip.Write(draft, map, 0, 0, length, 4, true);
            var doc = new Document("&inote_4=" + draft) { Level = 4 };
            var reopened = new Document(doc.ExportText()) { Level = 4 };
            map = reopened.Read(codec);
            draft = reopened.Get("inote_4");
            var close = map.Alpha!.Tokens.Single(t => t.Raw == off);
            check(map.Errors.Count == 0 && close.Time == 2000 &&
                AlphaAutomation.Recognize(map) is [{ SegmentCount: 3, EventCount: 4, Stop: null } resized] &&
                Math.Abs(resized.Duration - expectedLength) <= Cell.MinimumStepMs &&
                close.Time - resized.Points[^1].Time >= Cell.MinimumStepMs,
                $"Folded SHAKE resize to {length} ms keeps the standalone close at 2000 ms after export");
        }
    }

    static void SampledCurveMoves(Action<bool, string> check, Codec codec)
    {
        const string shake = "<SHAKE*(True,0.5,12,30,0.25)>";
        const string rotate = "<ROTATE*(True,30,0.25,True)>";
        foreach (var (cells, steps, duration, rotation, rotationSteps, target, batchCount, anchor) in new[]
        {
            ("2,(180)3,4,5,6,7,8", 8, 1999.992, 0d, 0, 1250d, 9, (double?)null),
            ("2,(240)3,4,5,6,7,8", 32, 1999.992, 0d, 0, 1062.5, 33, null),
            ("2,(240)3,4,5,6,7,8", 16, 2000d, 1999.978, 32, 1062.5, 42, null),
            ("2,(180)3,4,5,6,7,8", 16, 1999.984, 0d, 0, 1000 + 15000d / 180, 17, null),
            ("2,3,4,5,(150.01){32}6,7,8", 16, 2400d, 0d, 0, 2500d, 17, null),
            ("2,3,4,5,(180){#0.1250000008}6,{#1.7500100052}7,{4}8", 16, 2000.0032, 0d, 0, 2500d, 17, null),
            ("2,3,4,5,(180){#1.999989}6,{#0.000017},{4}7,8", 16, 1999.992, 0d, 0, 2500d, 17, null),
            ("2,3,4,5,(150.002){32}6,7,8", 16, 2000d, 0d, 0, 2500 + 3750 / 150.002, 17, null),
            // Only ROTATE needs export-safe placement; SHAKE already has a viable shared head.
            ("2,3,4,(180){#0.500001}5,{#0.224988}6,{#0.00002},{#0.0249810002}7,{#0.1249999992}8,{#0.1250200004}1,{4}2,3,4,5,6",
                8, 1800d, 2000d, 8, 2500d, 17, 2500.001),
        })
        {
            string source = $"(120){{4}}{shake}{(rotation != 0 ? rotate : "")}1,{cells},1,2,3,4,E";
            string text = GenerateCurve(codec, source, "SHAKE", duration, steps, 1, 60);
            if (rotation != 0) text = GenerateCurve(codec, text, "ROTATE", rotation, rotationSteps, 0, 80);
            var chart = codec.Parse(text, 0);
            var runs = AlphaAutomation.Recognize(chart);
            check(MoveBatches(chart).Count() == batchCount && runs.Count == (rotation == 0 ? 1 : 2) &&
                runs.All(r => r.Stop != null && r.SegmentCount == (r.Anchor.Name == "SHAKE" ? steps : rotationSteps)),
                "Generated sampled move starts fully folded in the expected source cells");
            if (batchCount == 42)
            {
                var partial = DesignEvents(chart).Where(t => t.Name == "SHAKE").Take(2).ToArray();
                string removed = AlphaEditing.EditEvents(text, chart, 0, partial, remove: true);
                check(AlphaEditing.EditEvents(text, chart, 0, partial, target) ==
                    AlphaEditing.PasteEvents(removed, codec.Parse(removed, 0), 0, partial, target),
                    "A raw partial sampled selection still uses ordinary translation");
            }
            CheckCurveMoves(check, codec, text, new[] { target, 0, target, 0 }.Select(t => ((int?)null, (double?)t)), anchor);
        }

        string shared = $"(120){{4}}{shake}{rotate}1,2,3,4,(180){{#0.500004}}5,{{#0.25}}6,{{#0.1249930008}}7," +
            "{#0.1249999992}8,{#0.0000119998},(137){4}1,2,3,4,5,6,E";
        shared = GenerateCurve(codec, GenerateCurve(codec, shared, "SHAKE", 2000, 8, 1, 60), "ROTATE", 1999.996, 8, 0, 80);
        var sharedMap = codec.Parse(shared, 0);
        check(MoveBatches(sharedMap).Count() == 9 && AlphaAutomation.Recognize(sharedMap).ToArray() is
            [{ SegmentCount: 8, EventCount: 10, Stop: not null }, { SegmentCount: 8, EventCount: 10, Stop: not null }],
            "Both curves start fully folded, with all nine cells shared");
        CheckCurveMoves(check, codec, shared, [(null, BeatGrid.Snap(sharedMap, 2500, 4)), (null, 0d)]);
    }

    static void CurveMoveRoundTrips(Action<bool, string> check, Codec codec)
    {
        const string rotate = "<ROTATE*(True,30,0.25,True)>", sv = "<SV*tap=1>";
        foreach (var (source, stream, target, steps, duration, close) in new[]
        {
            ($"(120){{4}}{rotate}1,2,3,4,5,(180){{#0.2499900002}}6,{{#0.1249999992}}7,{{#0.1250200004}}8,{{4}}1,2,3,4,E", 0, 2500d, 8, 2000d, true),
            ($"(120){{4}}\n@{{4}}\n{rotate}1,2,(240)3,4,5,6,7,8,E", 1, 0d, 16, 1999.992, true),
            ($"(120){{4}}\n@*{{8}}*@\n{sv}1,2,(240)3,4,5,6,7,8,E", 1, 0d, 16, 1999.992, false),
        })
        {
            string text = GenerateCurve(codec, source, close ? "ROTATE" : "SV", duration, steps,
                close ? 0 : 1, close ? 80 : 3, close);
            check(AlphaAutomation.Recognize(codec.Parse(text, 0)) is [var run] && run.SegmentCount == steps &&
                (run.Stop != null) == close, "Round-trip fixture starts fully folded");
            CheckCurveMoves(check, codec, text, [(stream, target), (0, 0d)]);
        }
    }

    static void SampledStreamTransfer(Action<bool, string> check, Codec codec)
    {
        foreach (var (gap, width, next, anchor) in new[]
        {
            ("2.499991", "0.000018", "0.12498", 2500.009),
            ("2.499992", "0.000017", "0.12498", 2500.009),
            ("2.499991", "0.000017", "0.124983", 2499.991),
        })
        {
            string source = $"(120){{4}}\n@{{#{gap}}}1,{{#{width}}},{{#{next}}}2,{{#0.00002}},{{4}}3,4,5,6,7,8,\n" +
                "1,2,3,4,5,(180)<SHAKE*(True,0.5,12,30,0.25)>6,7,8,1,2,3,4,E";
            string text = GenerateCurve(codec, source, "SHAKE", 2000, 16, 1, 60);
            check(AlphaAutomation.Recognize(codec.Parse(text, 0)) is [{ SegmentCount: 16, EventCount: 18, Stop: not null }],
                "Transfer fixture starts with all 16 sampled segments and its close");
            CheckCurveMoves(check, codec, text, [(1, null), (0, null)], anchor);
        }
    }

    static string GenerateCurve(Codec codec, string text, string name, double duration, int steps,
        double start, double end, bool close = true)
    {
        var chart = codec.Parse(text, 0);
        var tool = new AlphaAutomation(chart, chart.Alpha!.Tokens.Single(t => t.Name == name));
        var field = name == "SHAKE" ? tool.Fields.Single(f => f.Label == "频率") : tool.Fields[0];
        return tool.Prepare(new(duration, close, field with { Start = start, End = end },
            AutomationCurve.InOut, steps)).Apply(text, 0);
    }

    static void CheckCurveMoves(Action<bool, string> check, Codec codec, string text,
        IEnumerable<(int? Stream, double? Time)> destinations, double? firstAnchor = null)
    {
        var before = codec.Parse(text, 0);
        var chart = before;
        var batches = MoveBatches(before).ToArray();
        foreach (var (stream, time) in destinations)
        {
            var runs = AlphaAutomation.Recognize(chart).OrderBy(r => r.Anchor.Name).ToArray();
            var members = runs.SelectMany(r => r.Members).Reverse().ToArray();
            double delta = time is double target ? target - runs.Min(r => r.Anchor.Time) : 0;
            text = AlphaEditing.EditEvents(text, chart, 0, members, delta, out var placed, destinationStream: stream);
            var reopened = new Document(new Document("&inote_4=" + text) { Level = 4 }.ExportText()) { Level = 4 };
            var exported = reopened.Read(codec);
            foreach (var map in new[] { codec.Parse(text, 0), exported })
            {
                check(SameMoveTiming(before, map) && MoveBatches(map).SequenceEqual(batches),
                    $"Move to {time} in stream {stream} keeps every ordered batch, legal cells, notes and tempos");
                var moved = AlphaAutomation.Recognize(map).OrderBy(r => r.Anchor.Name).ToArray();
                check(moved.Length == runs.Length, "Move retains all folds before and after export");
                foreach (var (old, run) in runs.Zip(moved))
                {
                    var anchor = placed.Single(t => t.Position == old.Anchor.Position);
                    bool sampled = old.Anchor.Name == "SHAKE";
                    check(run.SegmentCount == old.SegmentCount && run.EventCount == old.EventCount &&
                        (run.Stop != null) == (old.Stop != null) && run.Values.SequenceEqual(old.Values) &&
                        run.Anchor.Raw == anchor.Raw && run.Anchor.Stream == (stream ?? old.Anchor.Stream) &&
                        anchor.Stream == run.Anchor.Stream &&
                        Math.Abs(run.Anchor.Time - anchor.Time) < .001 &&
                        (firstAnchor is not double expected || Math.Abs(run.Anchor.Time - expected) < .000001) &&
                        Math.Abs(run.Duration - old.Duration) <= (sampled && firstAnchor == null ? Cell.MinimumStepMs * 2 : .000001),
                        "The placed anchor owns the original segments, values, duration and close");
                    check(run.Members.Zip(old.Members).Select((p, i) =>
                    {
                        double ideal = sampled ? p.Second.Time : old.Anchor.Time +
                            Math.Max(0, i + old.SegmentCount - old.Points.Length) * old.Duration / old.SegmentCount;
                        return p.First.Raw == p.Second.Raw && Math.Abs(p.First.Time - ideal - delta) <= Cell.MinimumStepMs + 1e-9;
                    }).All(ok => ok), "Move preserves raw members and their elapsed schedule");
                }
            }
            firstAnchor = null;
            text = reopened.Get(reopened.Key);
            chart = exported;
        }
    }

    static IEnumerable<AlphaToken> DesignEvents(Chart chart) =>
        chart.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent).OrderBy(t => t.Position);

    static IEnumerable<string> MoveBatches(Chart chart) => DesignEvents(chart).GroupBy(t => (t.Stream, t.Time))
        .Select(g => string.Concat(g.Select(t => t.Raw)));

    static void CutPasteAtTrailingTempo(Action<bool, string> check, Codec codec)
    {
        const string source = "(120){4}<SV*1>1,2,3,4,5,6,(240)E";
        var before = codec.Parse(source, 0);
        var cut = before.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent).ToArray();
        string text = AlphaEditing.EditEvents(source, before, 0, cut, remove: true);
        var plain = codec.Parse(text, 0);
        double at = BeatGrid.Snap(plain, 3500, 4);
        var pasted = codec.Parse(AlphaEditing.PasteEvents(text, plain, 0, cut, at - cut[0].Time), 0);
        check(plain.Alpha == null && at == 3500 && pasted.Errors.Count == 0 &&
            pasted.Alpha?.Tokens.Single(AlphaClip.IsDesignEvent) is { Raw: "<SV*1>", Stream: 0, Time: 3500 },
            "Cutting the only effect and pasting past a trailing BPM keeps the snapped Design time");
    }

    static bool SameMoveTiming(Chart before, Chart after) =>
        after.Errors.Count == 0 && after.Cells.Concat(after.Alpha!.OverlayCells).All(c => c.Step >= Cell.MinimumStepMs) &&
        before.Notes.Count == after.Notes.Count && before.Notes.OrderBy(n => n.Position).Zip(after.Notes.OrderBy(n => n.Position)).All(p =>
            p.First.Stream == p.Second.Stream && p.First.Raw == p.Second.Raw &&
            Math.Abs(p.First.Time - p.Second.Time) < .001 && Math.Abs(p.First.End - p.Second.End) < .001) &&
        SameTempos(before.Tempos, after.Tempos) && SameTempos(before.Alpha!.OverlayTempos, after.Alpha.OverlayTempos);

    static bool SameTempos(IReadOnlyList<Tempo> before, IReadOnlyList<Tempo> after) =>
        before.Count == after.Count && before.Zip(after).All(p => p.First.Bpm == p.Second.Bpm &&
            p.First.Stream == p.Second.Stream && Math.Abs(p.First.Time - p.Second.Time) < .001);

    static void AuthorReviewMoves(Action<bool, string> check, Codec codec)
    {
        // Synthetic review reproduction; preserving the reported 500 ms is inferred from the measured duration.
        const string transition = "<SV*tap=(1,2,4:1,linear)>";
        const string movedTransition = "<SV*tap=(1,2,0.5,linear)>";
        const string layered = "(120){4}\n@*{4}" + transition + "1,*@1,2,3,4,\n@*{4}(240)1,2,3,4,*@E";
        var original = codec.Parse(layered, 0);
        var token = original.Alpha!.Tokens.Single(t => t.Name == "SV");
        int destination = original.Alpha.Streams[^1].Stream;
        double destinationTime = original.Alpha.Streams[^1].Time;
        string moved = AlphaEditing.Write(layered, original, destinationTime, destination, token.Raw, token);
        var after = codec.Parse(moved, 0);
        var placed = after.Alpha!.Tokens.Single(t => t.Name == "SV");
        check(after.Errors.Count == 0 && placed.Stream == destination && Math.Abs(placed.Time - destinationTime) < .001,
            "Synthetic: expanded SV point moves to a later overlay stream with a different BPM");
        check(placed.Raw == movedTransition && Math.Abs(new AlphaAutomation(after, placed, "tap").ParseDuration("0.5") - 500) < .001,
            $"Synthetic: BPM change preserves the original 500 ms SV duration: raw={placed.Raw}");

        const string dense = "(120){4}<SV*0>1,<SV*1>2,<SV*2>3,<SV*3>4,5,6,7,8,E";
        var sampled = codec.Parse(dense, 0);
        var points = sampled.Alpha!.Tokens.Where(t => t.Name == "SV").Take(3).ToArray();
        bool accepted = true;
        string relocated = "";
        try { relocated = AlphaEditing.EditEvents(dense, sampled, 0, points, 250); }
        catch (FormatException) { accepted = false; }
        var relocatedChart = accepted ? codec.Parse(relocated, 0) : sampled;
        check(accepted && relocatedChart.Errors.Count == 0 && relocatedChart.Alpha!.Tokens.Where(t => t.Name == "SV")
            .OrderBy(t => t.Time).Take(3).Select(t => t.Raw).SequenceEqual(points.Select(t => t.Raw)) &&
            relocatedChart.Alpha.Tokens.Where(t => t.Name == "SV").OrderBy(t => t.Time).Take(3)
                .Select((t, i) => Math.Abs(t.Time - (250 + i * 500))).All(e => e < .001),
            "Synthetic: three 500 ms-spaced SV samples move before a following sample without short-cell rejection");
    }
}
