using MaiEditor;
using System.Numerics;

internal static class EditingTests
{
    static Note Parse(string text) => Codec.ParseNote(text, 12, 1600, 500);
    static SlideEditor Edit(string text) => new(Parse(text), 500, 4, part => new Geometry(new(0, [part], false, false)).Length);
    public static void Run(Action<bool, string> check)
    {
        void Same(double a, double b, string message) => check(Math.Abs(a - b) < 1e-6, message);
        void Refuses(Action action, string name)
        {
            try { action(); }
            catch (FormatException) { check(true, name); return; }
            check(false, name);
        }

        foreach (string centre in new[] { "C", "C1", "C2fh[8:1]", "Ch[#1.23]" })
            check(Edits.Transform(centre, 5, true) == centre, "中心触摸编号不随翻转改变");
        check(Edits.Transform("1V35[0.2##128#8:1]bm*pp2[16:1]", 0, true) == "8V64[0.2##128#8:1]bm*qq7[16:1]", "分支折返点与时值隔离");
        check(Edits.Transform("2>6<4[4:1]", 1, false) == "3<7>5[4:1]", "弧线跨半圆调整方向");
        check(Edits.Transform("1z5[8:1]*qq2[4:3]", 4, true) == "4s8[8:1]*pp3[4:3]", "上下翻转");
        check(Edits.Transform("D1h[4:1]", 0, true) == "D1h[4:1]", "顶部 D 区左右翻转");
        check(Edits.Transform("E1", 4, true) == "E5", "顶部 E 区上下翻转");
        foreach (var cell in Sensor.All)
        {
            var n = Parse(cell.Name);
            foreach (int turn in Enumerable.Range(0, 8))
                foreach (bool flip in new[] { false, true })
                {
                    var changed = Parse(Edits.Transform(n.Raw, turn, flip));
                    var p = Geometry.Key(n.Lane, n.Zone);
                    if (flip) p.X = -p.X;
                    p = Vector2.Transform(p, Matrix3x2.CreateRotation(turn * MathF.PI / 4));
                    check(Vector2.Distance(p, Geometry.Key(changed.Lane, changed.Zone)) < 1e-5, "触摸区几何变换");
                }
        }
        foreach (string token in new[] { "1-5", "1>6", "1<3", "2^3", "3v4", "4V61", "1s5", "1z5", "7p5", "8q4", "5pp1", "7qq3", "4w8" })
            foreach (int turn in Enumerable.Range(0, 8))
                foreach (bool flip in new[] { false, true })
                {
                    string raw = token + "[0.125##180#16:1]b";
                    var after = Edits.Transform(raw, turn, flip);
                    var decoded = Parse(after);
                    check(Edits.Transform(after, flip ? turn : -turn, flip) == raw, "方向和位置逆变换 " + raw);
                    Same(decoded.Slides[0].Delay, 125, "保留等待时间");
                    Same(decoded.Slides[0].Duration, 1000d / 12, "保留独立 BPM");
                }

        check(Codec.SetFlag(Parse("1-5[4:1]b"), 'b', true) == "1b-5[4:1]b", "星头 Break 与轨迹 Break 不冲突");
        check(Codec.SetFlag(Parse("C2fh[#1]"), 'b', true) == "C2fhb[#1]", "Touch Hold 标记保留");
        check(Codec.SetFlag(Parse("1$$"), '$', false) == "1", "移除双星");
        check(Codec.SetFlag(Parse("1"), 'f', true) == "1", "跳过不适用的修饰符");
        check(Codec.SetFlag(Parse("1?-5[4:1]"), '!', true) == "1!-5[4:1]", "隐藏头互斥");
        check(Codec.ConvertNote(Parse("Ch[120#4:3]"), false, true, "4:1") == "8h[120#4:3]", "转换长按保留时值");
        check(Codec.ConvertNote(Parse("4b?-8[4:1]"), true, false, "4:1") == "A4b", "Slide 转触摸");
        string rawBranches = "1b-5b[0.273##132#8:3]m*q3[16:8]b";
        check(Codec.SetPathFlag(Parse(rawBranches), 0, 'b', false) == "1b-5[0.273##132#8:3]m*q3[16:8]b",
            "滑轨 Break 不改变自定义 BPM 或星头");
        var branch = Edit(rawBranches);
        branch.SetUnified(false);
        check(!branch.Changed && !branch.Unified, "单段切换计时保留原始写法");
        branch.SetMine(false);
        check(branch.Current.Raw == "1b-5b[0.273##132#8:3]*q3[16:8]b", "只切换所选滑轨的 Mine");
        var circular = Edit("1>6[8:3]");
        circular.Split(4);
        check(circular.Current.Raw == "1>4<6[8:3]", "拆分弧线保持原来的顺时针方向");
        var proportional = Edit("1-5[4:1]-1[4:3]");
        proportional.SetDuration(8, true);
        Same(proportional.Path.Parts[0].Duration, 1000, "调整总长保持逐段时长比例");
        Same(proportional.Path.Parts[1].Duration, 3000, "逐段时长比例末段");

        const string text = "(120){4}12,,(240)4h[8:1],C,,E";
        var codec = new Codec();
        const string shared = "(120){16}1-3[8:1]*-5[8:1],,E";
        var branches = Edits.VisualNotes(codec.Parse(shared).Notes.Single());
        check(branches.Select(n => n.Raw).SequenceEqual(["1-3[8:1]", "1-5[8:1]"]), "Independent slide handles");
        var remaining = Edits.Replace(shared, branches[1], "");
        check(remaining == "(120){16}1-3[8:1],,E", "Remove just the second branch");
        var apart = Edits.InsertGroup(remaining, codec.Parse(remaining), 125, [branches[1]]);
        check(apart == "(120){16}1-3[8:1],1-5[8:1],E", "Move one slide by a sixteenth");
        var moved = codec.Parse(apart).Notes.Last();
        var cut = Edits.Replace(apart, moved, "");
        check(Edits.InsertGroup(cut, codec.Parse(cut), 0, [moved]) == shared, "Rejoin after moving back");
        foreach (var (head, path) in new[] { ("1@", "-5"), ("1bx", "V35"), ("B3", "-E5"), ("1d", "-5d"),
            ("1", "B3A5K7"), ("1", "Q85"), ("1", "rp5"), ("A1", ">>B4"), ("1~[skins/head.png]", "-5~[rail.png]") })
        {
            string first = $"{head}{path}[8:1]", last = $"{head}-7[4:1]";
            string start = $"(120){{16}}{first},E";
            string joined = Edits.Insert(start, codec.Parse(start), 0, last);
            var parsed = codec.Parse(joined);
            check(parsed.Errors.Count == 0 && parsed.Notes.Count == 1, "Round trip shared head: " + joined);
            var pair = Edits.VisualNotes(parsed.Notes.Single());
            check(pair.Select(n => n.Raw).SequenceEqual([first, last]), "Recover the full head: " + joined);
            check(Edits.Replace(joined, pair[0], "") == $"(120){{16}}{last},E", "Keep the second slide: " + joined);
            check(Edits.ReplaceGroup(joined, pair.Select(n => (n, ""))) == "(120){16},E", "Remove both slides: " + joined);
        }
        const string triple = "(120){16}1-3[8:1]*-5[8:1]*-7[4:1]/2,E";
        var three = Edits.VisualNotes(codec.Parse(triple).Notes.First());
        check(Edits.Replace(triple, three[1], "") == "(120){16}1-3[8:1]*-7[4:1]/2,E", "Remove middle branch");
        check(Edits.Replace(triple, three[1], "1@-5[8:1]") == "(120){16}1-3[8:1]*-7[4:1]/1@-5[8:1]/2,E", "Split on head change");
        const string different = "(120){16}1-3[8:1]/2/1@-5[8:1],E";
        var unlike = codec.Parse(different);
        check(Edits.ReplaceGroup(different, [(unlike.Notes.Last(), "1-5[8:1]")], unlike) ==
            "(120){16}1-3[8:1]*-5[8:1]/2,E", "Changing a head to match another joins their paths");
        check(AlphaEditing.Write(different, unlike, 0, 0, "1-5[8:1]", note: unlike.Notes.Last()) ==
            "(120){16}1-3[8:1]*-5[8:1]/2,E", "Workbench replacements follow the same head rules");
        var dest = codec.Parse(text, 100);
        var clip = codec.Parse("(120){8}3/4,1,2,,6,,E");
        string pasted = Edits.InsertGroup(text, dest, 100, clip.Notes);
        var result = codec.Parse(pasted, 100);
        check(result.Errors.Count == 0 && result.Notes.Count == dest.Notes.Count + clip.Notes.Count, "混合拍格粘贴");
        foreach (var n in dest.Notes)
            check(result.Notes.Any(p => p.Raw == n.Raw && Math.Abs(p.Time - n.Time) < .00001), "粘贴保留目标谱面时序");
        foreach (var n in clip.Notes)
            check(result.Notes.Any(p => p.Raw == n.Raw && Math.Abs(p.Time - 100 - n.Time) < .00001), "粘贴保留剪贴板相对时间");

        var e = Edit("1xb-5p8[0.25##8:3]bm*q4[180#4:1]");
        string before = e.Current.Raw;
        e.Insert(2, [SlideEditor.Connect(8, 3)]);
        check(e.Path.Parts.Count == 3 && e.Path.Parts[2].To == 3, "尾端追加");
        Same(e.Path.Duration, 750, "统一时长不变");
        Same(e.Path.Delay, 250, "统一等待不变");
        check(e.Current.Raw.EndsWith("[0.25##8:3]bm*q4[180#4:1]"), "相邻分支及标志不改写");
        e.Undo();
        check(!e.Changed && e.Current.Raw == before, "局部撤销还原完整词元");
        e.Undo(true);
        check(e.Path.Parts.Count == 3, "局部重做");
        e.Select(0, 1);
        e.Delete(true);
        check(e.Current.Raw == before, "移除尾段");
        e.SetUnified(false);
        check(e.Path.Parts.All(s => s.Duration > 0), "切换逐段模式");
        Same(e.Path.Duration, 750, "切换模式不漂移");
        e.SetDuration(1.1);
        Same(e.Section.Duration, 500, "单段时长吸附节拍");
        e.SetDelay(.62);
        Same(e.Path.Delay, 250, "等待时间吸附节拍");
        e.SetDuration(3, true);
        Same(e.Path.Duration, 1500, "调整全长");
        double total = e.Path.Duration;
        e.Split(2);
        Same(e.Path.Duration, total, "按比例拆分保持时长");
        check(e.Path.Parts.Count == 3 && e.Path.Parts[2].From == 2, "拆分接点");
        e.SetUnified(true);
        Same(e.Path.Duration, total, "合并计时");
        e.DuplicateBranch();
        check(e.Current.Slides.Count == 3 && e.Branch == 2, "复制分支并激活");
        e.DeleteBranch();
        e.AddBranch([SlideEditor.Connect(1, 6)]);
        check(e.Path.Parts.Single().To == 6 && e.Branch == 2, "新增独立分支");
        e.DeleteBranch();
        check(e.Current.Slides.Count == 2, "删除分支");
        e.Select(0);
        string original = e.Current.Raw;
        Refuses(() => e.Reverse(), "禁止改变其他分支起点");
        check(e.Current.Raw == original, "不合法修改无副作用");

        var chain = Edit("1-5[0.3##180#8:3]-3[6:1]q6[#0.11]m");
        chain.Delete();
        Same(chain.Path.Delay, 300, "首段删除后迁移等待前缀");
        Same(chain.Section.Duration, 1000d / 3, "删除首段保留后续段拍值");
        chain.Undo();
        chain.Select(0, 1);
        var copy = chain.CopyPart();
        chain.Insert(3, [copy.Curve], copy: copy);
        Same(chain.Path.Duration, chain.Original.Slides[0].Duration + 1000d / 3, "逐段计时复制增加时长");
        chain.Undo();
        chain.Reverse();
        Same(chain.Path.Delay, 300, "反转路径保留分支等待");
        Same(chain.Path.Parts[0].Duration, 110, "反转时绑定原段时长");
        chain.Reverse();
        Same(chain.Path.Duration, chain.Original.Slides[0].Duration, "反转两次不改变总时长");
        check(chain.Path.Mine && chain.Current.Lane == 1, "反转保留地雷与起点");

        foreach (string shape in new[] { "s", "z" })
        {
            var zigzag = Edit($"1{shape}5[4:1]");
            var forward = new Geometry(zigzag.Path);
            zigzag.Reverse();
            var backward = new Geometry(zigzag.Path);
            foreach (double t in new[] { .25, .75 })
                check(Vector2.Distance(forward.Point(t), backward.Point(1 - t)) < .03f, $"反转 {shape} 形沿原轨迹返回");
        }

        var conflict = Edit("1-5-8[4:2]");
        Refuses(() => conflict.Delete(), "拒绝非法连接");
        check(!conflict.Changed && !conflict.CanUndo, "非法连接不产生历史");
        conflict.Delete(bridge: SlideEditor.Connect(1, 8));
        check(conflict.Current.Raw == "1^8[4:2]", "显式重连");
        Refuses(() => conflict.DeleteBranch(), "最后一条分支保护");
        Refuses(() => conflict.ReplaceRaw("1"), "草稿保护");
        conflict.ReplaceRaw("2-6[4:2]");
        conflict.SetUnified(false);
        conflict.Insert(1, [SlideEditor.Connect(6, 2)]);
        Same(conflict.Path.Duration, 1500, "单段先切逐段再续画");
        Refuses(() => conflict.SetDuration(-1), "拒绝负时长");
        var shortPath = Edit("1-5-1[#0.01]");
        shortPath.SetUnified(false);
        Same(shortPath.Path.Duration, 10, "极短时值分配无损");
        var wifi = Edit("1w5[4:1]");
        Refuses(() => wifi.Split(3), "扇形独立轨迹保护");
    }

    public static void CheckChart(string body, Chart chart, Action<bool, string> check)
    {
        var start = chart.Cells.FirstOrDefault()?.Time ?? 0;
        var duplicate = Edits.InsertGroup(body, chart, chart.Notes.Min(n => n.Time), chart.Notes);
        var twice = new Codec().Parse(duplicate, start);
        var original = chart.Notes.SelectMany(Edits.VisualNotes).ToArray();
        var pasted = twice.Notes.SelectMany(Edits.VisualNotes).ToArray();
        check(twice.Errors.Count == 0 && pasted.Length == original.Length * 2, "实谱整批粘贴");
        var grouped = pasted.GroupBy(n => (Math.Round(n.Time, 4), n.Raw)).ToDictionary(g => g.Key, g => g.Count());
        foreach (var g in original.GroupBy(n => (Math.Round(n.Time, 4), n.Raw)))
            check(grouped.GetValueOrDefault(g.Key) == 2 * g.Count(), "实谱粘贴后物件时刻与内容一致");
        foreach (var n in chart.Notes)
        {
            string mirrored = Edits.Transform(n.Raw, 0, true);
            var result = Codec.ParseNote(mirrored, n.Position, n.Time, chart.At(n.Time).Beat);
            check(Math.Abs(n.End - result.End) < .00001 && Edits.Transform(mirrored, 0, true) == n.Raw, "实谱双重翻转保持词元");
            if (n.Slides.Count == 0)
                continue;
            var editor = new SlideEditor(n, chart.At(n.Time).Beat, 4, s => new Geometry(new(0, [s], false, false)).Length);
            editor.DuplicateBranch();
            editor.DeleteBranch();
            check(!editor.Changed, "实谱分支复制删除恢复原文");
        }
    }
}
