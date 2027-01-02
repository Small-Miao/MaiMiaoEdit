using MaiEditor;

static class LayerTests
{
    public static void Run(Action<bool, string> check)
    {
        Chart Read(string text)
        {
            var map = new Codec().Parse(text, 0);
            check(map.Errors.Count == 0, "图层语法 " + string.Join(" ", map.Errors.Select(e => e.DisplayMessage)));
            return map;
        }
        void Reject(Action action, string name)
        {
            try { action(); }
            catch (FormatException) { check(true, name); return; }
            check(false, name);
        }

        var layers = new StreamLayers();
        layers.Reset(2);
        check(layers.Count == 3 && layers.Target == 0 && !layers.Filtered && !layers.HasLocks &&
            Enumerable.Range(0, 3).All(layers.Editable), "默认显示全部，写入主谱");
        layers.Select(2);
        layers.ToggleVisible(1);
        layers.ToggleLock(0);
        check(layers.Target == 2 && layers.Visible(0) && !layers.Editable(0) && !layers.Visible(1) && layers.Editable(2), "显示与锁定分离");
        layers.ToggleSolo(1);
        check(layers.Solo == 1 && layers.Target == 1 && layers.Visible(1) && !layers.Visible(0) && !layers.Visible(2), "从隐藏层开始独显");
        layers.ToggleSolo(0);
        layers.ToggleSolo(0);
        check(layers.Solo == null && layers.Target == 2 && !layers.Visible(1) && layers.Locked(0), "切换独显后恢复组合、锁定和目标");
        layers.ToggleSolo(2);
        layers.ToggleVisible(0);
        check(layers.Solo == null && layers.Visible(0) && !layers.Visible(1) && layers.Visible(2), "独显时打开另一层");
        layers.ShowAll();
        check(!layers.Filtered && layers.Locked(0) && layers.Target == 2, "全部显示保留写入目标与锁");
        Reject(() => layers.Select(3), "拒绝过期编号");

        const string source = """
            (120){4}<JLINE*FFFFFF><TEXT*("主谱",4:1)>1,
            @{4}(240)<TEXT*("字幕",4:1)><JLINE*FF0000><JUDGELINE*2><ROTATE*(True,25)><NEON*(0.1,0.3,0.15,1)><AUDIO*(True,x.wav)>2,3,
            @* |* 备注 } *| {8}(180)<TEXT*("另一个",4:1)>4,5,*@
            6,7,E
            """;
        var map = Read(source);
        var alpha = map.Alpha!;
        layers.ToggleVisible(1);
        var visible = AlphaEditing.ForNotes(map, 2, layers.Visible);
        check(visible.Notes.Count == 5 && visible.Notes.All(n => n.Stream != 1 && map.Notes.Any(m => ReferenceEquals(m, n))) &&
            visible.At(500).Bpm == 180 && map.At(500).Bpm == 120, "可见物件共用原始位置，采用写入图层的拍格");
        var speedMap = Read("(120){4}<SV*0.5>,1,<SV*2>@*{4}(240)2,*@3,E");
        var otherGrid = AlphaEditing.ForNotes(speedMap, 1, _ => true);
        var early = speedMap.Notes.First();
        var reference = new AlphaPlayback(speedMap);
        var switched = new AlphaPlayback(otherGrid);
        check(otherGrid.Tempos[0].Time == 1000 && early.Time == 500 &&
            switched.Position(early, 450) == reference.Position(early, 450),
            "写入层起点晚于主谱变速，切换拍格不改变主谱物件位置");
        var scene = alpha.VisibleScene(layers.Visible);
        check(scene.Captions.Count == 2 && scene.Captions.All(c => c.text != "字幕") &&
            scene.Displays.Count == 0 && scene.Effects.Count == 0 && scene.Clips == null &&
            scene.Tokens.All(t => t.Stream != 1), "隐藏层的全局镜头、字幕、滤镜、音频和标记均消失");
        var solo = alpha.VisibleScene(id => id == 1);
        check(solo.Colors is [{ streamIndex: 1 }] && scene.Colors is [{ streamIndex: 0 }], "判定线颜色按图层过滤");
        check(solo.Captions is [{ text: "字幕" }], "独显可恢复字幕");
        check(solo.Displays.Count > 0 && solo.Displays.SequenceEqual(alpha.Displays), "独显可恢复判定线样式");
        check(solo.Effects.Count > 0 && solo.Effects.SequenceEqual(alpha.Effects), "独显可恢复滤镜");
        check(solo.Clips != null && solo.Media.SequenceEqual(alpha.Media), "独显可恢复媒体");
        check(alpha.Captions.Count == 3 && map.Notes.Count == 7, "原谱面不受影响");

        var inheritedRulerMap = Read("(120){4}@*{4}1,2,3,4,*@1,2,(240)3,4,5,6,E");
        var inheritedGrid = AlphaEditing.Stream(inheritedRulerMap, 1);
        var designRuler = AlphaEditing.Ruler(inheritedRulerMap, inheritedGrid);
        double probe = 1060;
        double localSnap = BeatGrid.Snap(inheritedGrid, probe, 4);
        double designSnap = BeatGrid.Snap(designRuler, probe, 4);
        double actualTime = Math.Max(inheritedGrid.Tempos[0].Time, BeatGrid.Snap(designRuler, probe, 4));
        check(inheritedGrid.Tempos is [{ Bpm: 120 }] && designRuler.Tempos.Any(t => t.Bpm == 240) &&
            actualTime == designSnap && designSnap == 1062.5,
            "Design ruler snap follows main BPM changes inherited by an overlay");

        var overview = Read("""
            (120){4}1,
            @*{8}3h[4:3],*@
            @{4}<TEXT*("字幕",4:4)>
            2,3,4,
            @*{4}5,*@
            6,E
            """);
        var streams = overview.Alpha!.Streams;
        var bands = StreamOverview.Project(overview, streams, 4000, 40);
        check(bands.SequenceEqual([new StreamBand(1, 0, 5, 20), new(2, 1, 5, 25), new(3, 0, 20, 25)]),
            "按主谱时间投影，长按与字幕延伸到结束，同拍分行且相邻区间可复用行");
        check(StreamOverview.Project(overview, [streams[1]], 1000, 10) is [{ Stream: 2, Row: 0, Left: 5, Right: 10 }],
            "隐藏层不留空行，可见层超出音频部分裁掉");
        check(StreamOverview.Project(overview, streams, 500, 1) is [{ Left: 0, Right: 1 }, { Left: 0, Right: 1 }] &&
            StreamOverview.Project(overview, [], 4000, 40).Count == 0 &&
            StreamOverview.Project(overview, streams, 0, 40).Count == 0,
            "边界处留一像素，隐藏全部和零时长不绘制色带");
        var dense = Read("(120){4}" + string.Concat(Enumerable.Repeat("@*{4}1,*@", 1000)) + "2,E");
        var packed = StreamOverview.Project(dense, dense.Alpha!.Streams, 1000, 100);
        check(packed.Count == 1000 && packed.Max(b => b.Row) == StreamOverview.MaxRows - 1 &&
            packed.All(b => b is { Left: 0, Right: 50 }), "密集同拍分行数有界，持续时间保留");
        var shifted = new Codec().Parse("(120){4}@*{4}1,*@2,@*{4}3,*@4,E", -750);
        check(StreamOverview.Project(shifted, shifted.Alpha!.Streams, 1000, 100) is
            [{ Stream: 2, Row: 0, Left: 0, Right: 25 }], "负偏移时舍弃已结束的流，跨零的流从首像素开始");

        string named = source;
        string[] names = ["节奏", "单行 · 鼓点", "副旋律"];
        for (int i = 0; i < names.Length; i++)
        {
            var token = i == 0 ? null : Read(named).Alpha!.Streams[i - 1];
            named = LayerText.Rename(named, token, names[i]);
        }
        var renamed = Read(named);
        check(named.Contains("|* 备注 } *| {8}|*MaiEditor.Layer=副旋律*|") &&
            renamed.Notes.Select(n => (n.Raw, n.Stream, n.Time)).SequenceEqual(map.Notes.Select(n => (n.Raw, n.Stream, n.Time))),
            "名称保留前导注释与原物件");
        var doc = new Document("&inote_5=\n" + named);
        var reopened = new Document(doc.ExportText());
        var body = reopened.Get(reopened.Key);
        var saved = reopened.Read();
        check(saved.Errors.Count == 0 && saved.Notes.Count == 7 && LayerText.Name(body, null) == names[0] &&
            saved.Alpha!.Streams.Select(t => LayerText.Name(body, t)).SequenceEqual(names.Skip(1)), "保存重开仍有三层原名");
        string removed = LayerText.Rename(named, renamed.Alpha!.Streams[1], "");
        check(LayerText.Name(removed, Read(removed).Alpha!.Streams[1]) == "", "清空名称回到默认编号");
        foreach (string invalid in new[] { "x*|1", "|*", "*@", "x\n&inote_1=", new string('a', 33) })
            Reject(() => LayerText.Rename(named, null, invalid), "禁止名称破坏谱面结构");
        Reject(() => LayerText.Delete(source, renamed.Alpha.Streams[0]), "过期标记不允许删除");

        foreach (var token in renamed.Alpha.Streams)
        {
            string copy = LayerText.Duplicate(named, token);
            var copied = Read(copy).Alpha!;
            var clone = copied.Streams[token.Stream];
            check(copied.Streams.Length == 3 && clone.Time == token.Time && LayerText.Name(copy, clone) == "" &&
                LayerText.Name(copy, copied.Streams[token.Stream - 1]) == names[token.Stream], "复制层保留起点和原层名称");
            string deleted = LayerText.Delete(copy, clone);
            check(Read(deleted).Notes.Select(n => (n.Stream, n.Raw, n.Time)).SequenceEqual(renamed.Notes.Select(n => (n.Stream, n.Raw, n.Time))),
                "删除复制层不改变其他图层物件");
        }

        var prior = Read("(120){4}@*{8}1,*@@*{8}1,*@2,E").Alpha!.Streams;
        var after = Read("(120){4}@*{8}1,*@2,E").Alpha!.Streams;
        layers.Reset(2);
        layers.Select(2);
        layers.ToggleLock(2);
        layers.Rebind(prior, after, 1);
        check(layers.Locked(1) && layers.Target == 1, "删除内容相同的前层时跟随后层");
        layers.Rebind(after, prior, 1);
        check(layers.Locked(2) && !layers.Locked(1) && layers.Target == 2, "插入同内容前层时不继承锁");
        layers.ToggleSolo(1);
        layers.Rebind(prior, after, 1);
        check(layers.Solo == null && layers.Target == 1 && layers.Locked(1), "删除独显层后恢复幸存层目标");
    }
}
