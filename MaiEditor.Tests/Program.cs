// 无外部依赖的回归测试。任何失败立即返回非零退出码。
using MaiEditor;
using System.Numerics;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok)
        throw new Exception(name);
    passed++;
}
void Equal(double a, double b, string name) => Check(Math.Abs(a - b) < .0001, $"{name} {a} != {b}");
if (args is [] or ["--layers"])
{
    LayerTests.Run(Check);
    if (args is ["--layers"])
    {
        Console.WriteLine($"时间轴图层通过 {passed} 项断言");
        return;
    }
}
if (args is [] or ["--muri"])
{
    MuriTests.Run(Check);
    if (args is ["--muri"])
    {
        Console.WriteLine($"无理检测通过 {passed} 项断言");
        return;
    }
}
if (args is [] or ["--media-project"] or ["--package"])
{
    MediaProjectTests.Run(Check);
    if (args is ["--media-project"])
    {
        Console.WriteLine($"素材建谱测试通过 {passed} 项断言");
        return;
    }
}
if (args is ["--perf"] or ["--perf", _])
{
    PerformanceTests.Run(args.Length == 2 ? args[1] : null);
    return;
}
if (args is ["--room-write-probe", var probe])
{
    RoomTests.WriteProbe(Guid.ParseExact(probe, "N"));
    return;
}
if (args.FirstOrDefault() == "--room-load")
{
    await RoomLoad.Run(args.Length > 1 ? int.Parse(args[1]) : 1800);
    return;
}
if (args.Length == 0 || args[0] == "--updates")
{
    await UpdateTests.Run(Check);
    if (args.Length > 0)
    {
        Console.WriteLine($"更新器测试通过 {passed} 项断言");
        return;
    }
}
LocaleTests.Run(Check);
AlphaTests.Run(Check);
if (args.Contains("--alpha"))
{
    Console.WriteLine($"Alpha 测试通过 {passed} 项断言");
    return;
}
PackageTests.Run(Check);
if (args.Contains("--package"))
{
    Console.WriteLine($"谱面包测试通过 {passed} 项断言");
    return;
}
ReviewTests.Run(Check);
if (args.Contains("--review"))
{
    Console.WriteLine($"审阅测试通过 {passed} 项断言");
    return;
}
RoomTests.Run(Check);
LegacyJournalTests.Run(Check);
RoomNetworkTests.Run(Check).GetAwaiter().GetResult();
if (args.Contains("--rooms"))
{
    Console.WriteLine($"协同测试通过 {passed} 项断言");
    return;
}
EditingTests.Run(Check);
MergeTests.Run(Check);
ChartHealthTests.Run(Check);
ProjectOpeningTests.Run(Check);
for (int from = 1; from <= 8; from++)
    for (int to = 1; to <= 8; to++)
    {
        var arc = Geometry.EachArc(from, to);
        int gap = Math.Abs(from - to);
        Equal(arc.Sweep, Math.Min(gap, 8 - gap) / 8d, "同手线选取短弧");
        var start = Geometry.Polar(arc.Angle * Math.PI / 180);
        var end = Geometry.Polar(arc.Angle * Math.PI / 180 + arc.Sweep * Math.Tau);
        var p = Geometry.Key(from);
        var q = Geometry.Key(to);
        Check(Vector2.Distance(start, p) + Vector2.Distance(end, q) < .0001 || Vector2.Distance(start, q) + Vector2.Distance(end, p) < .0001, "同手线两端匹配按键");
    }
var textEdit = new SimaiBuffer("1,2,\r\n3/4,\r\nE", 6);
Check(textEdit.Text == "1,2,\n3/4,\nE" && textEdit.Row == 1 && textEdit.Column == 1, "多行输入换行和列");
textEdit.Move(textEdit.At(0, 2));
textEdit.Move(textEdit.At(1, 1), true);
Check(textEdit.Selection == "2,\n3", "跨行选择");
textEdit.Insert("5,\r\n6");
Check(textEdit.Text == "1,5,\n6/4,\nE" && textEdit.Row == 1 && textEdit.Column == 1, "跨行粘贴");
Check(textEdit.Find("5") && textEdit.Selection == "5", "查找回绕");
Check(textEdit.ReplaceAll(",", "/") == 3 && textEdit.Text == "1/5/\n6/4/\nE", "批量替换");
Check(textEdit.ReplaceAll("", "7") == 0 && !textEdit.Find(""), "空搜索保护");
textEdit.Move(0);
textEdit.Delete(true);
Check(textEdit.Text.StartsWith("1/"), "文首删除保护");
textEdit.Move(textEdit.At(1, 0));
textEdit.Delete(true);
Check(textEdit.Text == "1/5/6/4/\nE" && textEdit.Row == 0, "回删换行");
textEdit.Move(0);
textEdit.Move(textEdit.Text.Length, true);
textEdit.Insert("");
Check(textEdit.Text == "" && textEdit.Row == 0 && textEdit.Column == 0, "清空文本");
var history = new ProjectHistory();
var historyPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
try
{
    history.Read(historyPath);
    Check(history.Entries.Count == 0, "首次启动");
    for (int i = 0; i < 12; i++)
        history.Visit(Path.Combine("测试工程" + i, "maidata.txt"), "曲目 " + i, "作者");
    Check(history.Entries.Count == 8 && history.Entries[0].Title == "曲目 11", "最近项目上限与顺序");
    history.Visit(Path.Combine("测试工程8", "MAIDATA.txt"), "改名", "作者");
    Check(history.Entries.Count == 8 && history.Entries[0].Title == "改名" && history.Entries.Count(x => x.FileName.Contains("测试工程8")) == 1, "同一路径去重");
    history.Write(historyPath);
    var restored = new ProjectHistory();
    restored.Read(historyPath);
    Check(history.Entries.SequenceEqual(restored.Entries), "重启后保留项目");
    restored.Remove(restored.Entries[0]);
    restored.Write(historyPath);
    history.Read(historyPath);
    Check(history.Entries.Count == 7 && history.Entries.All(x => x.Title != "改名"), "移除历史不影响其他项目");
}
finally { File.Delete(historyPath); }
var releases = ReleaseNotes.All.Value;
Check(releases.First().Version == typeof(ReleaseNotes).Assembly.GetName().Version!.ToString(3), "内置日志与程序版本一致");
Check(releases.Count >= 10 && releases.Select(b => b.Version).Distinct().Count() == releases.Count, "版本历史完整且唯一");
Check(releases.All(b => b.Entries.All(e => e.Category != "其他" && e.Text.Length > 0)), "分类与内容完整");
Check(ReleaseNotes.Parse("## 1.0.0 · 2026-12-14\r\n### 编辑\r\n- 测试\r\n## 草稿\r\n- 忽略").Single().Entries.Single().Text == "测试", "跳过未发布段落");
var codec = new Codec();
Chart Parse(string s)
{
    var c = codec.Parse(s);
    Check(c.Errors.Count == 0, s + " " + string.Join(",", c.Errors));
    return c;
}
var demo = new Document(Document.Demo);
Check(demo.Read().Errors.Count == 0, "演示谱面");
{
    var browserDoc = new Document(Document.Empty);
    browserDoc.Set("title", "保存时");
    var snapshot = browserDoc.ExportText();
    browserDoc.Set("artist", "保存后");
    bool stale = false;
    try { browserDoc.AcceptExport(snapshot); }
    catch (InvalidOperationException) { stale = true; }
    Check(stale && browserDoc.Dirty && browserDoc.Get("artist") == "保存后", "迟到的写入结果不能覆盖新编辑");
    browserDoc.AcceptExport(browserDoc.ExportText());
    Check(!browserDoc.Dirty && browserDoc.Path == null, "浏览器确认保存无需本机路径");
    browserDoc.Undo();
    Check(browserDoc.Dirty && browserDoc.Text == snapshot, "保存后仍能撤销");
    var restored = Document.Recover(snapshot, Document.Demo);
    restored.Undo();
    Check(restored.Text == snapshot && restored.Dirty && restored.SavedText == Document.Demo, "恢复草稿后撤销不应跳回空谱");
    restored.Change(Document.Demo);
    Check(!restored.Dirty, "恢复后回到上次保存的版本时清除修改标记");
}
foreach (var raw in new[] { "1", "1b", "1x", "1bx", "1h[4:1]", "5hb[2:1]", "2h", "Ch", "Ch[2:1]", "B2h[#1.25]", "A1f", "D3", "E8", "C1", "C2", "1$", "2$$", "1@-5[4:1]", "1?-5[4:1]", "1!-5[4:1]", "15", "1/5", "1\u00602", "1-4[4:3]*-6[8:5]", "1-4q7-2[1:2]", "1-4[2:1]q7[2:1]-2[1:1]", "1b-4[4:1]b", "1-4[3##160#8:3]", "1-4[3##1.5]", "1-4[160#2]", "1-4[3##8:3]" })
{
    var c = Parse("(120){4}" + raw + ",E");
    Check(c.Notes.Count > 0, raw);
}
foreach (var shape in new[] { "-", "<", ">", "^", "v", "V3", "p", "q", "pp", "qq", "s", "z", "w" })
{
    int end = shape is "^" or "v" ? 4 : 5;
    var n = Codec.ParseNote("1" + shape + end + "[4:1]", 0, 0, 500);
    var g = new Geometry(n.Slides[0]);
    Check(g.Bars.Count > 0 && g.Bars.All(x => x.Progress >= 0 && x.Progress <= 1 && float.IsFinite(x.Angle)), shape + " 预制体");
    Check(Vector2.Distance(g.Point(0), Geometry.Key(1)) < .0001f, shape + " 起点");
    Check(Vector2.Distance(g.Point(1), Geometry.Key(end)) < .0001f, shape + " 终点");
    for (int i = 0; i <= 100; i++)
        Check(float.IsFinite(g.Point(i / 100d).X), shape);
}
var timedChain = Codec.ParseNote("2bxq8[4:1]-4[4:3]b*-6[8:1]", 0, 0, 500);
var changedSlide = SlideTiming.Change(timedChain, 0, 1, 250, 625, 500, 4, true, true);
Check(changedSlide == "2bxq8[0.25##4:1]-4[16:5]b*-6[8:1]", "分段等待及滑动局部改动");
var again = Codec.ParseNote(changedSlide, 0, 0, 500);
Equal(again.Slides[0].Delay, 250, "自定义起滑时间");
Equal(again.Slides[0].Duration, 1125, "分段总滑动时长");
Equal(again.Slides[1].Duration, 250, "其他分支不变");
var single = Codec.ParseNote("2q8[0.125##0.32]", 0, 0, 500);
var beatRaw = SlideTiming.Change(single, 0, 0, 500, 750, 500, 4, true, false);
Check(beatRaw == "2q8[16:6]", "滑动使用谱面拍长");
var fastSlide = Codec.ParseNote(beatRaw, 0, 0, 400).Slides[0];
Equal(fastSlide.Delay, 400, "默认等待随 BPM");
Equal(fastSlide.Duration, 600, "滑动随 BPM");
Check(SlideTiming.Change(single, 0, 0, 0, 357, 500, 4, false, false) == "2q8[0##0.357]", "零等待与精确毫秒时长");
var sharedTiming = Codec.ParseNote("1-4q6[8:3]*-5[4:1]", 0, 0, 500);
Check(SlideTiming.Change(sharedTiming, 0, 0, 125, 500, 500, 4, true, false) == "1-4q6[0.125##16:4]*-5[4:1]", "共用时长与分支");
var frame = new SlideFrame(1100, 1000, 250, 200);
Equal(frame.StarOpacity, .5, "到终点后的星星淡出");
Equal(frame.BarOpacity(.975), .5, "后置时间控制尾迹");
Check(frame.BarOpacity(.8) == 0 && !frame.Finished && (frame with { Elapsed = 1251 }).Finished, "尾迹回收");
Check(new SlideFrame(1001, 1000, 0, 0).Finished, "关闭拖尾");
Check(RingSnap.Nearest([new(200, 300), new(211, 200)], 209, 10)?.Time == 200, "最近的可见拍");
Check(RingSnap.Nearest([], 200, 10) == null && RingSnap.Nearest([new(200, 400)], 220, 10) == null, "超出吸附边界");
foreach (string token in new[] { "2q8", "2p8", "1pp5", "5qq1", "1z5", "1s5", "8-2", "4<5", "2^8", "4v1", "8V26" })
{
    var path = new Geometry(Codec.ParseNote(token + "[4:1]", 0, 0, 500).Slides[0]);
    foreach (var bar in path.Bars)
    {
        var angle = bar.Angle * MathF.PI / 180;
        var dir = Vector2.Normalize(path.Point(bar.Progress + .0001) - path.Point(bar.Progress - .0001));
        Check(Vector2.Dot(dir, new(-MathF.Cos(angle), -MathF.Sin(angle))) > .87f, token + " 箭头与实际切线一致");
    }
}
Check(SlideTiming.ResizeTail(timedChain, 0, -126, 500, 4) == "2bxq8[4:1]-4[16:11]b*-6[8:1]", "拖尾只缩短分段链的末段");
Check(SlideTiming.ResizeTail(timedChain, 1, -999, 500, 4) == "2bxq8[4:1]-4[4:3]b*-6[16:1]", "拖尾仅修改指定分支且至少留一格");
Check(SlideTiming.ResizeTail(sharedTiming, 0, 188, 500, 4) == "1-4q6[16:8]*-5[4:1]", "共用时长整条伸长");
Check(SlideTiming.ResizeTail(single, 0, 60, 500, 4) == "2q8[0.125##16:3]", "毫秒锚定节拍保留等待");
Check(SlideTiming.ResizeTail(single, 0, 0, 500, 4) == single.Raw, "点击不改精确时长");
Check(SlideTiming.ResizeTail(sharedTiming, 1, 2, 500, 4) == sharedTiming.Raw, "同一格不改写");
var tempoTail = Codec.ParseNote("2q8[240#4:2]", 0, 800, 500);
var tempoDrag = Codec.ParseNote(SlideTiming.ResizeTail(tempoTail, 0, 166, 500, 3), 0, 800, 500);
Equal(tempoDrag.Slides[0].Delay, 250, "保留分支独立 BPM 的等待");
Equal(tempoDrag.End, 1050 + 2000d / 3, "三连音拖尾");
Equal(SlideTiming.SnapDelay(single.Slides[0], -500, 500, 4), 0, "等待最短零拍");
Equal(SlideTiming.SnapDelay(single.Slides[0], 200, 500, 4), 375, "等待按细分吸附");
Check(SlideTiming.SetDelay(single, 0, 500, 500) == "2q8[#0.32]", "恢复一拍等待仍保留精确秒数");
Check(SlideTiming.SetDelay(timedChain, 0, 0, 500) == "2bxq8[0##4:1]-4[4:3]b*-6[8:1]", "零等待不改分段与其他分支");
Check(SlideTiming.SetDelay(sharedTiming, 1, 375, 500) == "1-4q6[8:3]*-5[0.375##4:1]", "分支独立等待");
var tempoWait = Codec.ParseNote(SlideTiming.SetDelay(tempoTail, 0, 500, 500), 0, 800, 500);
Equal(tempoWait.Slides[0].Delay, 500, "独立 BPM 更改等待");
Equal(tempoWait.Slides[0].Duration, 500, "独立 BPM 保留时长");
var summaryChart = new Codec().Parse("(120){4}1,(120)2,(180)3,(160)(180)4,(90)5,E");
Check(NoteTracks.TimingChanges(summaryChart).Select(t => Math.Round(t, 3)).SequenceEqual(new double[] { 1000, 1666.667 }), "仅显示实际 BPM 变化");
Check(NoteTracks.TimingChanges(new Codec().Parse("(150){4}1,2,3,E")).Length == 0, "恒速谱面无变速线");
var demoStats = new AutoPreview(new[] {
    Codec.ParseNote("1", 0, 0, 500),
    Codec.ParseNote("2bh[4:1]", 0, 100, 500),
    Codec.ParseNote("Ch[4:1]", 0, 200, 500),
    Codec.ParseNote("B3", 0, 400, 500),
    Codec.ParseNote("4-8[4:1]*q6[4:2]b", 0, 500, 500),
    Codec.ParseNote("5!-1[4:1]", 0, 700, 500)
});
Check(demoStats.Total == new PreviewCounts(2, 1, 2, 1, 2), "自动预览单星头、多分支、隐头、触摸长按和 Break 分类");
Check(demoStats.At(599).Total == 3 && demoStats.At(600).Break == 1, "长按在尾端结算");
Check(demoStats.At(2000) == demoStats.Total && demoStats.At(400).Total == 2, "回拖和循环按时间重算，不重复计数");
Check(demoStats.At(1500).Slide == 1 && demoStats.At(1690).Break == 1, "分支在各自终点结算");
Check(demoStats.Total.Deluxe(demoStats.Total) == 101m && demoStats.Total.Finale(demoStats.Total) == 101.9m, "自动演示达成率和 Break 加成");
Check(default(PreviewCounts).Finale(default) == 0 && default(PreviewCounts).Deluxe(default) == 0, "空谱达成率");
var shiftDoc = new Document("&first=0.30\n&first_5=0.48\n&inote_5=(120){4}1,2h[4:2],(180)4-8[4:2],E\n&inote_6=(150){8}1,E\n&artist=原作者\n");
var unshifted = shiftDoc.Text;
var beforeShift = shiftDoc.Read();
shiftDoc.ShiftOffset(1270, true);
Check(shiftDoc.FirstMilliseconds(5) == 1750 && shiftDoc.FirstMilliseconds(6) == 1570, "1.27 秒整体平移，保留各难度偏移差");
Check(!shiftDoc.Text.Contains("&first_6") && shiftDoc.Get("artist") == "原作者", "继承全局偏移且保留无关字段");
var shiftedChart = shiftDoc.Read();
Equal(shiftedChart.Notes.Last().End, beforeShift.Notes.Last().End + 1270, "滑动末端同步平移");
Equal(shiftedChart.Tempos.Last().Time, beforeShift.Tempos.Last().Time + 1270, "变速点同步平移");
Equal(shiftedChart.Notes[1].Hold, beforeShift.Notes[1].Hold, "长按持续时间不变");
shiftDoc.Undo();
Check(shiftDoc.Text == unshifted && !shiftDoc.Dirty, "整体平移单步撤销");
shiftDoc.Undo(true);
Check(shiftDoc.FirstMilliseconds(6) == 1570, "整体平移重做");
shiftDoc.Level = 6;
shiftDoc.ShiftOffset(-1600.5m, false);
Check(shiftDoc.FirstMilliseconds(6) == -30.5m && shiftDoc.FirstMilliseconds(5) == 1750 && shiftDoc.FirstMilliseconds() == 1570, "当前难度精确负偏移");
var missingFirst = new Document("&inote_5=(120){4}1,E\n");
missingFirst.ShiftOffset(1270, true);
Check(missingFirst.Get("first") == "1.27" && missingFirst.FirstMilliseconds(5) == 1270, "缺少 first 按零处理");
var invalidFirst = new Document("&first=1\n&first_7=abc\n&inote_5=(120){4}1,E\n");
try
{
    invalidFirst.ShiftOffset(10, true);
    Check(false, "无效难度偏移应报错");
}
catch (FormatException) { Check(!invalidFirst.Dirty && invalidFirst.Get("first") == "1", "无效难度偏移拒绝部分提交"); }
var headOnly = Parse("(120){4}1-5[4:1]/3,E").Notes;
Check(headOnly.All(n => n.Each) && !headOnly[0].Slides[0].Each, "黄星头与单轨");
var splitStar = Parse("1-4[4:1]*-6[8:3],E").Notes.Single();
Check(splitStar.DoubleStar && !splitStar.Each && splitStar.Slides.All(s => s.Each), "蓝双星头与黄轨");
var hiddenStar = Parse("1-4[4:1]/1?-6[8:3],E").Notes;
Check(hiddenStar[0].DoubleStar && hiddenStar.All(n => !n.Each && n.Slides[0].Each), "无头星合并");
var pairStars = Parse("1-5[4:1]/3-7[0.2##8:3],E").Notes;
Check(pairStars.All(n => n.Each && n.Slides[0].Each), "异时长双黄星");
Check(Parse("1$/3$$,E").Notes.All(n => n.Star && n.Each), "静止与旋转星");
Check(!Parse("1@-4[4:1]*-6[4:1],E").Notes.Single().DoubleStar, "Tap 星头");
var mineChart = Parse("1m/3?-7m[4:1],E");
Check(!mineChart.Notes.Any(n => n.Each) && SoundSchedule.Build(mineChart).Count == 0, "地雷无同押及自动音效");
var brTrack = Parse("1b-5b[4:1]*-7[4:1]b,E").Notes.Single();
Check(brTrack.Slides.All(s => s.Break && s.Each), "两种轨道 Break 写法");
Check(SlideTiming.Change(brTrack, 0, 0, 500, 500, 500, 1, true, false) == "1b-5[4:1]*-7[4:1]b", "取消分支 Break 保留星头和其他分支");
Check(SlideTiming.ResizeTail(brTrack, 0, 500, 500, 1) == "1b-5b[4:2]*-7[4:1]b", "改时长保留 b");
Check(SlideBrush.Recognize([Geometry.Key(1), Geometry.Key(1)], 1, 1, true).Length == 0, "单击不识别");
foreach (string gesture in new[] { "1-5", "8-2", "2p8", "2q8", "1pp5", "5qq1", "1z5", "1s5", "4>5", "2^8", "4v1", "8V26", "1>1", "7<7" })
{
    var penSlide = Codec.ParseNote(gesture + "[4:1]", 0, 0, 500).Slides.Single();
    var shape = penSlide.Parts[0];
    var geometry = new Geometry(penSlide);
    var pen = Enumerable.Range(0, 101).Select(i => geometry.Point(i * i / 10000d) +
        new Vector2(.022f * MathF.Sin(i * .3f), .03f * MathF.Cos(i * .23f))).ToArray();
    var matches = SlideBrush.Recognize(pen, shape.From, shape.To, true);
    Check(matches.Length > 0 && matches[0].Part.Shape == shape.Shape && matches[0].Part.Via == shape.Via,
        $"变速手绘 {gesture} -> {string.Join(' ', matches.Take(3).Select(m => SlideDraft.Token(m.Part)))}");
    foreach (var item in matches)
        Codec.ParseNote(shape.From + SlideDraft.Token(item.Part) + "[4:1]", 0, 0, 500);
    if (gesture == "1-5")
    {
        Check(matches.Any(m => m.Part.Shape == "w"), "直线可切到扇形");
        Check(!SlideBrush.Recognize(pen, 1, 5, false).Any(m => m.Part.Shape == "w"), "续画排除扇形");
    }
}
foreach (int lane in Enumerable.Range(1, 8))
{
    int opposite = (lane + 3) % 8 + 1;
    Vector2[] fanPen = [Geometry.Key(lane), Vector2.Zero, Geometry.Key(opposite - 1), Geometry.Key(opposite + 1), Geometry.Key(opposite)];
    Check(SlideBrush.Recognize(fanPen, lane, opposite, true)[0].Part.Shape == "w", $"手绘扇形 {lane}");
}
Sensor Zone(string name) => Sensor.All.Single(s => s.Name == name);
var detectedShapes = new HashSet<string>();
void CheckRoute(TouchRoute state)
{
    foreach (var cell in Sensor.All)
    {
        var suggestion = state.At(cell);
        var next = state.Through(cell);
        if (cell.Zone != "A")
        {
            if (suggestion == null && next == null)
                continue;
            Check(next != null && suggestion == next.Preview && next.Previous == state, "触摸区预览一致 " + cell.Name);
            Check(next!.At(cell) == null, "禁止相邻重复 " + cell.Name);
            CheckRoute(next);
        }
        else if (suggestion != null)
        {
            var raw = state.From + SlideDraft.Token(suggestion) + "[4:1]";
            var path = Codec.ParseNote(raw, 0, 0, 500).Slides.Single();
            Check(path.Parts[0].To == cell.Lane, "预览与写入终点一致 " + raw);
            detectedShapes.Add(suggestion.Shape);
        }
    }
}

for (int from = 1; from <= 8; from++)
{
    var pick = new TouchRoute(from, true);
    detectedShapes.Clear();
    CheckRoute(pick);
    Check(detectedShapes.Count == 13, $"从 A{from} 可选出全部 13 种滑型");
    int to = (from + 3) % 8 + 1;
    var opposite = Zone("A" + to);
    Check(pick.At(Zone("A" + from)) == null && pick.At(Zone("D" + to)) == null, "红区无响应");
    Check(pick.At(opposite)?.Shape == "-" && pick.At(Zone("A" + (from % 8 + 1)))?.Shape == "^", "两点直线与短弧");
    var central = pick.Through(Zone("C"))!;
    Check(central.Preview == pick.At(opposite), "过中心自动预览对径直线");
    var wingA = Zone("B" + ((to + 6) % 8 + 1));
    var wingB = Zone("B" + (to % 8 + 1));
    var fan = central.Through(wingA)!.Through(wingB)!;
    Check(fan.Preview?.Shape == "w" && fan.At(opposite) == fan.Preview, "扇形双翼");
    Check(new TouchRoute(from, false).Through(Zone("C"))!.Through(wingA)!.Through(wingB) == null, "续段排除扇形");
}
var draft = new SlideDraft();
draft.Add(1, "auto", 900);
draft.Add(4, "auto", 1500);
draft.Add(6, "q", 2000);
Check(draft.Build("x", "4:1") == "1x-4q6[4:1]", "连续绘制");
Check(draft.Time == 900, "绘制期间保留初始时间");
draft.Undo();
draft.Add(5, "auto", 2100);
Check(draft.Build("", "4:1") == "1-4^5[4:1]", "撤回并吸附相邻点");
draft.Clear();
draft.Add(1, "V", 0);
draft.Add(3, "V", 0);
Check(!draft.Complete && draft.Via == 3, "等待 V 终点");
draft.Add(5, "V", 0);
Check(draft.Build("", "4:1") == "1V35[4:1]", "折线");
Check(new Geometry(Codec.ParseNote("1v1[4:1]", 0, 0, 500).Slides[0]).Bars.Count == 20, "回到起点");
var shared = new Geometry(Codec.ParseNote("1-4[4:1]q6[4:3]", 0, 0, 500).Slides[0]);
Check(Vector2.Distance(shared.Point(.25), Geometry.Key(4)) < .0001, "分段时长");
Equal(PreviewSpeed.Units(7.5), 12.37250954, "流速换算");
Equal(PreviewSpeed.Lead(7.5, true), 468.566789, "Touch 提前量");
string[] quarterColours = ["FFFFFF", "66CCFF", "ED1121", "66CCFF"];
for (int i = 0; i < 4; i++)
    Check(BeatStyle.At(i, 4, 4).Colour == quarterColours[i], "osu! 四分细分颜色");
foreach (var (division, colour) in new[] { (3, "8866EE"), (6, "EEAA00"), (8, "FFCC22"), (12, "CC6600"), (16, "6644CC"), (5, "B3D944"), (7, "B3D944"), (9, "B3D944"), (11, "FF0000") })
    Check(BeatStyle.At(1, division, 4).Colour == colour, "osu! 细分颜色 " + division);
Check(BeatStyle.At(6, 12, 4).Colour == "ED1121" && BeatStyle.At(4, 12, 4).Colour == "8866EE", "复合细分使用约分后的颜色");
Check(BeatStyle.At(16, 4, 4).Width > BeatStyle.At(4, 4, 4).Width, "小节首拍加粗");
var edgeTime = 17021.73913043482;
var edgeNote = Codec.ParseNote("6", 0, edgeTime, 500);
var sameLane = Codec.ParseNote("A6", 0, edgeTime, 500);
var otherLane = Codec.ParseNote("3", 0, edgeTime, 500);
var layout = NoteTracks.Layout([edgeNote, otherLane, sameLane]);
Check(layout.Length == 3 && layout[0].Y != layout[1].Y, "第六轨同拍分行");
Check(layout.All(e => NoteTracks.At(e.Y) == NoteTracks.Lane(e.Note)), "分行后仍在原轨道");
Check(NoteTracks.Layout([]).Length == 0, "清空轨道");
var lanes = Parse("(120){4}1/2/3/4/5/6/7/8,C/A3/B4/E5/D6,8h[4:1],1-4[4:1],E");
for (int lane = 1; lane <= 8; lane++)
{
    Check(NoteTracks.At(NoteTracks.Y(lanes.Notes[lane - 1])) == lane, "键位轨道");
    Check(NoteTracks.At(NoteTracks.Centre(lane) - 8) == lane && NoteTracks.At(NoteTracks.Centre(lane) + 8) == lane, "轨道边缘");
}
Check(NoteTracks.At(NoteTracks.Top - 1) == 0 && NoteTracks.At(NoteTracks.Bottom) == 0, "轨道范围");
Check(lanes.Notes.Skip(8).Select(NoteTracks.Lane).SequenceEqual(new[] { 8, 3, 4, 5, 6, 8, 1 }), "触摸区与起始键映射");
foreach (double bpm in new[] { 60, 85.5, 120, 128, 133.33, 150, 175, 180, 220, 240 })
{
    var clicks = new BpmAnalyzer.Frame[30000 / BpmAnalyzer.FrameMs];
    for (int k = 0; ; k++)
    {
        int i = (int)Math.Round((375 + k * 60000 / bpm) / BpmAnalyzer.FrameMs);
        if (i >= clicks.Length)
            break;
        clicks[i] = new(k % 4 == 0 ? 1 : .8f, 0, 0);
    }
    var estimate = BpmAnalyzer.Estimate(clicks);
    Check(estimate.HasValue && Math.Abs(estimate.Value - bpm) < .1, $"带前奏与重拍的 {bpm} BPM 估算为 {estimate}");
    Check(BpmAnalyzer.Estimate(clicks.AsSpan(0, 3900 / BpmAnalyzer.FrameMs)) == null, "短于四秒不估算");
}
var signal = new BpmAnalyzer.Frame[12000 / BpmAnalyzer.FrameMs];
Check(BpmAnalyzer.Estimate(signal) == null, "静音不估算");
signal[200] = signal[300] = new(1, 0, 0);
Check(BpmAnalyzer.Estimate(signal) == null, "孤立响声不估算");
var noise = new Random(185);
for (int i = 0; i < signal.Length; i++)
    signal[i] = new(noise.NextSingle(), noise.NextSingle(), noise.NextSingle());
Check(BpmAnalyzer.Estimate(signal) == null, "无规律噪声不估算");
for (int i = 0; i < signal.Length; i++)
    signal[i] = new(.7f, i % 80 == 0 ? 1 : 0, i % 40 == 0 ? .15f : 0);
Check(BpmAnalyzer.Estimate(signal) == 150, "从稳定音量下的低频节拍和弱拍镲声估算速度");

foreach (int bpm in new[] { 40, 90, 120, 180, 240, 300 })
{
    var testSong = Parse("(" + bpm + "){4}1,2,3,4,E");
    var tempo = testSong.At(0);
    var travel = BeatPreview.Travel(tempo, 1, BeatDisplay.Adaptive);
    Equal(travel, BeatPreview.Travel(tempo, 20, BeatDisplay.Adaptive), "节奏线与物件流速独立");
    Check(travel >= 620 && travel <= 1150, "扩散时间");
    var preview = BeatPreview.Visible(testSong, 0, travel, 16, 4, BeatDisplay.Adaptive).ToList();
    Check(preview.Count <= 6 && preview[0].Style.Colour == "FFFFFF", "小节首拍白色且数量受限");
    Check(preview.Zip(preview.Skip(1), (a, b) => b.Time - a.Time).All(dt => dt >= 100 - .001), "节拍线最小间隔");
    Check(!BeatPreview.Visible(testSong, 0, travel, 4, 4, BeatDisplay.Off).Any(), "关闭圆环");
}
var transition = Parse("(60){4}1,(240)2,3,E");
double Remaining(double now) => BeatPreview.Remaining(transition, now, 1250, BeatPreview.Travel(transition.At(now), 7.5, BeatDisplay.Adaptive), BeatDisplay.Adaptive);
Check(Math.Abs(Remaining(999.99) - Remaining(1000.01)) < .0001, "变速时保持连续");
Equal(Remaining(1250), 0, "判定时刻到达外圈");
var marks = BeatGrid.Between(Parse("(120){4}1,2,(240)3,4,E"), 0, 1500, 4, 4).ToList();
Check(marks.Count == 16 && marks.Count(x => x.Downbeat) == 2 && marks[8].Time == 1000, "BPM 分界不重复出线");
var se = SoundSchedule.Build(Parse("(120){4}1/5,1bx,1h[4:1],,Chf[4:1],,1?-5[4:1]b,E"), 2);
bool At(double time, params string[] names) => se.Where(x => x.Time == time).Select(x => x.Name).Order().SequenceEqual(names.Order());
Check(At(0, "clock", "answer", "judge"), "同押合并");
Check(At(500, "clock", "answer", "break", "judge_break", "judge_ex"), "复合判定");
Check(At(1000, "answer", "judge") && At(1500, "answer", "judge"), "Hold 尾音");
Check(At(2000, "answer", "touch", SoundSchedule.Riser) && se.Single(x => x.Name == SoundSchedule.Riser).Until == 2500, "长触摸限时");
Check(At(2500, "answer", "hanabi"), "烟花尾音");
Check(At(3000) && At(3500, "break_slide_start") && At(4000, "break_slide", "judge_break_slide"), "无头星星及绝赞轨迹");
var splitText = "(120){4}1,2,3,E";
var insertedTempo = Edits.Insert(splitText, Parse(splitText), 250, "(120)", true);
var splitChart = Parse(insertedTempo);
Check(splitChart.Tempos.Count == 2 && splitChart.Tempos[1].Time == 250 && splitChart.Notes[1].Time == 500, "格内添加控制点");
Check(Parse(Edits.Insert(insertedTempo, splitChart, 250, "(140)", true)).Tempos.Count == 2, "同一位置只保留一个控制点");
var chain = Codec.ParseNote("1bx-4[4:1]q6[4:3]b*-5[4:2]", 0, 0, 500);
foreach (var shape in new[] { "z", "s", "p", "q", "pp", "qq", "w" })
{
    string raw = Codec.EditNode(chain, new(1, 0, NodeKind.Curve), 5, shape);
    Check(raw == "1bx-4[4:1]q6[4:3]b*" + shape + "5[4:2]", "选点切换 " + shape);
}
Check(Codec.EditNode(chain, new(0, 1, NodeKind.End), 7) == "1bx-4[4:1]q7[4:3]b*-5[4:2]", "编辑多段终点");
Check(Codec.EditNode(chain, new(0, 1, NodeKind.Curve), 6, "qq") == "1bx-4[4:1]qq6[4:3]b*-5[4:2]", "指定分支");
var zeroHold = Parse("(120){4}1h[1:0]/5h[1:0],E");
Check(zeroHold.Notes.All(n => n.IsHold && n.Hold == 0), "零时长长按");
// 裸 h 与显式 0 长度必须是同一个起音，不随 BPM 改变，也不生成触摸蓄力声。
foreach (int bpm in new[] { 60, 120, 240 })
{
    foreach (var (raw, tap) in new[] { ("1h", "1"), ("Ch", "C"), ("1h/5h", "1/5"), ("1bh", "1b"), ("1xh", "1x"), ("1h[1:0]", "1"), ("1h[#0]", "1") })
    {
        var instant = Parse($"({bpm}){{4}}{raw},E");
        var reference = Parse($"({bpm}){{4}}{tap},E");
        Check(SoundSchedule.Build(instant).SequenceEqual(SoundSchedule.Build(reference)), $"{bpm} BPM 的 {raw} 正解音与 {tap} 一致");
        Check(instant.Notes.All(n => n.IsHold && n.Hold == 0), $"{bpm} BPM 的 {raw} 仍为零时长长按");
    }
}
var instantAlpha = Parse("(120){4}<FAKE*False>1h,E");
Check(instantAlpha.Alpha != null && SoundSchedule.Build(instantAlpha).SequenceEqual(SoundSchedule.Build(zeroHold)),
    "标准和 Alpha 的零长 Hold 正解音一致");
var timedShortHold = SoundSchedule.Build(Parse("(120){4}1h[1280:1],E"));
Check(timedShortHold.Count(x => x.Name == "answer") == 2 && timedShortHold.Any(x => x.Time == 1.5625 && x.Name == "judge"),
    "显式短时值保留真实尾音，不扩大其他音符的合并窗口");
var clock = Parse("(120){16}1,2,(180){#0.35}3,4,E");
Equal(clock.Notes[1].Time, 125, "四分之一拍");
Equal(clock.Notes[3].Time, 600, "秒数");
Equal(clock.At(250).Bpm, 180, "变速");
Equal(Parse("(120){4}1\u00602,E").Notes[1].Time, 1, "伪 EACH");
var slide = Parse("(120){4}1-4[3##160#8:3],E").Notes[0].Slides[0];
Equal(slide.Delay, 3000, "等待");
Equal(slide.Duration, 562.5, "持续");
Equal(Parse("(150){4}<HS*2>1,<H0.5>2,E").Notes[1].Speed, .5, "流速");
string body = "(120){4}1,2h[4:1],3,4,|| 保留\n(180){8}5,6,E";
var before = Parse(body);
var changed = Parse(Edits.Timing(body, before, before.Tempos[0], 150, 0, true));
Equal(changed.Notes[1].Time, 400, "跟随节拍");
Equal(changed.Notes[4].Time, 2000, "下一段");
var fixedTime = Parse(Edits.Timing(body, before, before.Tempos[0], 150, 0, false));
Equal(fixedTime.Notes[1].Time, 500, "绝对时间");
Equal(fixedTime.Notes[1].Hold, 500, "绝对时长");
foreach (double t in new[] { 0d, 125, 500, 1583.333333, 2000, 60000 })
{
    var src = Edits.Insert(body, before, t, "8x");
    Check(src.Contains("|| 保留"), "注释");
    var c = Parse(src);
    Equal(c.Notes.Single(n => n.Raw == "8x").Time, t, "插入");
    Equal(c.Notes.Single(n => n.Raw == "6").Time, 2000 + 60000d / 360, "后续");
}
Check(Edits.Transform("1V35[8:1]", 1, false) == "2V46[8:1]", "旋转");
const string fractionalGap = "(140){#0.107142857142}1,2,3,E";
Check(Codec.StandardizeGaps(fractionalGap) == "(140){16}1,2,3,E", "140 BPM 十六分音符");
Check(Codec.StandardizeGaps("(120){#0.375}1,2,E") == "(120){16}1,,,2,,,E", "附点用空格表达");
Check(Codec.StandardizeGaps("(120){#0.123456789}1,2,E") == "(120){#0.123456789}1,2,E", "非拍格精确保留");
Check(Codec.StandardizeGaps("(120){#0.25}1,(240)2,(123)3,E") == "(120){8}1,(240){4}2,(123){#0.25}3,E", "跨 BPM 重新换算和恢复秒数");
Check(Codec.StandardizeGaps("(120){#0.25}1,|| {#0.375},\r\n<HS*2>2h[#0.25]/3-6[0.5##0.75],E")
    == "(120){8}1,|| {#0.375},\r\n<HS*2>2h[#0.25]/3-6[0.5##0.75],E", "保留注释、换行、流速、Hold 与 Slide 内部秒数");
Check(Codec.StandardizeGaps("(120){#0.25}1,,") == "(120){#0.25}1,,", "不改写未完成难度");
const string consecutive = "(128){#2.109375}{#0.234375}1,2,E";
Check(Codec.StandardizeGaps(consecutive) == "(128){8}1,2,E", "无逗号时只有最后一条指令生效");
const string separated = "(128){#2.109375}1,{#0.234375}2,E";
Check(Codec.StandardizeGaps(separated) == "(128){8}1,,,,,,,,,2,E", "有逗号时第一段保留九格");
Check(Codec.StandardizeGaps("(128){8}1,{#2.109375}|| 备注 {#3},\r\n(100){#0.234375}E")
    == "(128){8}1,|| 备注 {#3},\r\n(100)E", "去掉 E 前无效秒数但保留变速、注释与换行");
Check(Codec.StandardizeGaps("(128){#2.109375}<HS*2>{#0.234375}1,2,{#0.37}{16}3,E")
    == "(128)<HS*2>{8}1,2,{16}3,E", "保留流速和最后生效的普通拍格");
Check(Codec.StandardizeGaps("(128){#2.109375}{#0.123456789}1,{#0.123456789}2,E")
    == "(128){#0.123456789}1,2,E", "只合并无效或相同的自由间隔");
string longGrid = Codec.StandardizeGaps("(120){#2.109375}1,{#0.234375}2,E");
Check(!longGrid.Contains("{#") && Codec.StandardizeGaps(longGrid) == longGrid, "过长细分用整小节加余拍，重复保存不变");
var longChart = Parse(longGrid);
Equal(longChart.Notes[1].Time, 2109.375, "长间隔物件时间");
Equal(longChart.Cells[^1].Time + longChart.Cells[^1].Step, 2343.75, "包含末尾休止的总时长");
foreach (double bpm in new[] { 96d, 120, 128, 140, 150, 175.5, 240 })
{
    foreach (var (division, count) in new[] { (8, 1), (12, 5), (16, 9), (20, 7), (128, 135), (192, 31) })
    {
        double step = 240000 / bpm / division * count;
        string sample = "(" + Chart.Number(bpm) + "){#" + Chart.Number(step / 1000) + "}1h[4:1],2-5[8:1],<H2>C,E";
        string output = Codec.StandardizeGaps(sample);
        var formatted = Parse(output);
        Check(!output.Contains("{#") && output == Codec.StandardizeGaps(output), "标准拍格可重复保存 " + sample);
        Equal(formatted.Notes[1].Time, step, "不同 BPM 的标准间隔");
        Equal(formatted.Notes[2].Time, 2 * step, "不同 BPM 下重复间隔不漂移");
    }
}
string fromSeconds = Edits.Insert(separated, Parse(separated), 234.375, "3");
Check(!fromSeconds.Contains("{#") && Parse(fromSeconds).Notes.Count == 3, "插入后不恢复被下一拍覆盖的秒数");
Equal(Parse(fromSeconds).Notes[2].Time, 2109.375, "拆分秒数格保留下个物件时间");
const string annotated = "(128){#2.109375}1 || 保留, {#2}\r\n,2,3,E";
string annotatedSplit = Edits.Insert(annotated, Parse(annotated), 234.375, "4");
Check(annotatedSplit.Contains("|| 保留, {#2}\r\n,"), "拆格使用实际分隔符，不在注释的逗号后写入拍格");
Equal(Parse(annotatedSplit).Notes.Last().Time, 4218.75, "行尾逗号注释后恢复原始拍格");
const string atEnd = "(128){8}1 || 结束, 注释\r\n,E";
string extended = Edits.Insert(atEnd, Parse(atEnd), 468.75, "2");
Equal(Parse(extended).Notes.Single(n => n.Raw == "2").Time, 468.75, "注释后续写物件");
const string splitLong = "(120){#2.34375}1,2,E";
var combined = Parse(Edits.Insert(splitLong, Parse(splitLong), 2109.375, "3"));
Equal(combined.Notes[1].Time, 2109.375, "长间隔中插入物件");
Equal(combined.Notes[2].Time, 2343.75, "长间隔尾部接续正确的细分");
const string points = "(128){8}1,2,(128){8}3,4,E";
var pointsChart = Parse(points);
var movedPoint = Edits.Timing(points, pointsChart, pointsChart.Tempos[1], 128, -117.1875, false);
var movedChart = Parse(movedPoint);
Check(!movedPoint.Contains("{#") && movedChart.Tempos[1].Time == 351.5625, "提前 Timing 点使用标准细分");
Equal(movedChart.Notes[2].Time, 468.75, "提前 Timing 仍保持物件的绝对时刻");
const string spacedHold = "(128){#0.234375}1h [4:1], 2-5 [8:1],E";
var spacedChart = Parse(spacedHold);
string timedHold = Edits.Timing(spacedHold, spacedChart, spacedChart.Tempos[0], 256, 0, false);
Check(timedHold == "(256){4}1h[128#4:1], 2-5[128#8:1],E", "保持绝对时长时支持物件中的空白");
const int denseCount = 4096;
string dense = "(128){8}" + new string(',', denseCount) + "1,E";
var denseChart = Parse(dense);
var denseTimed = Edits.Timing(dense, denseChart, denseChart.Tempos[0], 256, 0, false);
Check(denseTimed == "(256){4}" + new string(',', denseCount) + "1,E", "整段保持绝对时间，数千格共用一条拍格指令");
string fixedGrid = Edits.Timing(body, before, before.Tempos[0], 150, 0, false);
Check(!fixedGrid.Contains("{#") && fixedGrid.Contains("2h[120#4:1]"), "保持绝对时间时，Timing 用标准格和原始长按时值");
string repeated = Edits.Timing(fixedGrid, fixedTime, fixedTime.Tempos[0], 150, 0, false);
Check(!repeated.Contains("{#") && Parse(repeated).Notes.Select(n => n.Time).SequenceEqual(before.Notes.Select(n => n.Time)),
    "连续调整 Timing 不堆叠秒数指令");
string splitGrid = Edits.Insert("(140){4}1,2,E", Parse("(140){4}1,2,E"), 60000d / 140 / 4, "8");
Check(splitGrid == "(140){16}1,8,,,{4}2,E", "标准拍格插入不使用秒数或重复指令");
Equal(Parse(splitGrid).Notes.Last().Time, 60000d / 140, "标准拍格拆分保持后续物件时间");
var testFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
try
{
    var multi = new Document("&title={#0.25}\r\n&inote_4=" + fractionalGap + "\r\n&inote_5=(120){#0.25}1,2,E\r\n&des=保留");
    string unformatted = multi.Text;
    multi.Save(testFile);
    Check(File.ReadAllText(testFile) == "&title={#0.25}\r\n&inote_4=(140){16}1,2,3,E\r\n&inote_5=(120){8}1,2,E\r\n&des=保留" && !multi.Dirty, "多难度导出与元数据保留");
    multi.Undo();
    Check(multi.Text == unformatted && multi.Dirty, "可撤销拍格规范化");
    File.Delete(testFile);
    var d = new Document("&title=曲目\r\n&custom=x\r\n&inote_4=(120){4}1,E\r\n&inote_5=" + body);
    string original = d.Text;
    d.Set(d.Key, "(160){8}2,E");
    d.Undo();
    Check(original == d.Text, "撤销");
    d.Undo(true);
    d.Save(testFile);
    var restored = Document.Open(testFile);
    Check(restored.Text == d.Text && restored.Get("inote_4") == "(120){4}1,E" && restored.Get("custom") == "x", "往返");
}
finally { File.Delete(testFile); }
foreach (string bad in new[] { "(0){4},E", "(120){0},E", "1-2[4:1],E", "1V26[4:1],E", "1w3[4:1],E", "1h[0:1],E", "1-5,E", "L8,E", "1,2," })
    Check(codec.Parse(bad).Errors.Count > 0, "应当报告错误 " + bad);
var big = Parse("(180){16}" + string.Concat(Enumerable.Repeat("1,2,3,4,", 2500)) + "E");
Equal(big.Notes[^1].Time, 9999 * 60000d / 720, "长谱误差");
foreach (var sensor in Sensor.All)
{
    Check(sensor.Contains(sensor.Centre), sensor.Name);
    Check(Sensor.At(Geometry.Key(sensor.Lane, sensor.Zone)) == sensor, sensor.Name + " 物件和感应区映射");
}
Check(Sensor.All.Length == 33, "触摸区域数量");
foreach (var arg in args.Where(a => a is not ("--collab-chart" or "--package-chart")))
{
    var file = Directory.Exists(arg) ? Path.Combine(arg, "maidata.txt") : arg;
    string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
    var song = Document.Open(file);
    bool invalid = false;
    for (int i = 1; i <= 7; i++)
    {
        song.Level = i;
        var text = song.Get(song.Key);
        if (text == "")
            continue;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var c = song.Read();
        watch.Stop();
        Console.WriteLine($"{i} / {song.Get("lv_" + i)}   物件 {c.Notes.Count}  轨迹 {c.Notes.Sum(n => n.Slides.Count)}  触摸 {c.Notes.Count(n => n.Touch)}  BPM {c.Tempos.Count}  末物件 {c.Notes.Select(n => n.End).DefaultIfEmpty().Max():F3} ms  耗时 {watch.Elapsed.TotalMilliseconds:F2} ms  错误 {c.Errors.Count}");
        foreach (var err in c.Errors.Take(10))
            Console.WriteLine($"  行 {1 + text[..err.Position].Count(x => x == '\n')}  {err.Message}");
        if (c.Errors.Count > 0)
        {
            invalid = true;
            continue;
        }
        if (c.Notes.Count == 0) continue;
        EditingTests.CheckChart(text, c, Check);
        foreach (var s in c.Notes.SelectMany(n => n.Slides))
        {
            var g = new Geometry(s);
            Check(g.Bars.Count > 0, "实谱轨迹采样");
            Check(float.IsFinite(g.Point(.5).Length()) && Vector2.Distance(g.Point(1), Geometry.Key(s.Parts[^1].To)) < .0001f, "轨迹 " + s.Parts[0].Shape);
        }
        string dest = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        try
        {
            var d = new Document(song.Text) { Level = i };
            var n = c.Notes[c.Notes.Count / 2];
            d.Set(d.Key, Edits.Insert(text, c, n.Time, "C"));
            var inserted = d.Read();
            Check(inserted.Errors.Count == 0 && inserted.Notes.Count == c.Notes.Count + 1, "插入");
            d.Undo();
            Check(d.Text == song.Text, "原文恢复");
            d.Set(d.Key, Edits.Replace(text, n, "A3f"));
            d.Save(dest);
            var reopened = Document.Open(dest);
            reopened.Level = i;
            Check(reopened.Text == d.Text, "重读验证");
            for (int j = 1; j <= 7; j++)
                if (j != i)
                    Check(song.Get("inote_" + j) == reopened.Get("inote_" + j), "其他难度保持");
            var after = reopened.Read();
            Check(after.Errors.Count == 0 && after.Notes.Count == c.Notes.Count, "替换");
            for (int k = 0; k < c.Notes.Count; k++)
                Equal(after.Notes[k].Time, c.Notes[k].Time, "时序");
        }
        finally { File.Delete(dest); }
    }
    if (args.Contains("--package-chart") && !invalid) PackageTests.CheckLocalChart(song, file, Check);
    if (args.Contains("--collab-chart") && !invalid)
        RoomTests.CheckLocalChart(song, Check);
    Check(hash == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))), "原文件未改变");
    Check(!invalid, "真实谱面存在语法错误");
}
Console.WriteLine($"通过 {passed} 项断言");
