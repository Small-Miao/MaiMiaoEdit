using System.IO.Compression;
using MaiEditor;
using MaiEditor.Collaboration;

internal static class ReviewTests
{
    public static void Run(Action<bool, string> check)
    {
        string prior = Document.Set(Document.Empty, "inote_5", "\n(120){4}1/1/3h[4:1],2-6[4:2],B3,,4f,E");
        prior = prior.Replace("4f,E", "4,E") + "&inote_4=(150){8}5,6,E\n&extra=保留\n";
        string next = Document.Set(prior, "inote_5", "\n(120){4}1/1b/3h[4:2],2p6[4:2],,B3,8,6,E");
        var a = new Document(prior);
        var b = new Document(next);
        var changes = ChartComparison.Compare(a.Read(), b.Read());
        check(ChartComparison.Compare(a.Read(), a.Read()).Length == 0, "不变谱面没有差异");
        check(changes.Count(c => c.Before?.Raw == "1") == 1 && changes.Any(c =>
            c.Before?.Index == 1 && c.After?.Raw == "1b"), "同拍重复中仅一个 Tap 有变化");
        check(changes.Any(c => c.Kind == ChangeKind.Modified && c.After?.Raw == "3h[4:2]"), "检测 Hold 长度");
        check(changes.Any(c => c.Before?.Raw == "2-6[4:2]" && c.After?.Raw == "2p6[4:2]"), "Slide 路径差异");
        check(changes.Any(c => c.Kind == ChangeKind.Moved && c.Before?.Time == 1000 && c.After?.Time == 1500), "Touch 调时");
        check(changes.Any(c => c.Kind == ChangeKind.Modified && c.Before?.Raw == "4" && c.After?.Raw == "8"), "同拍换轨");
        check(changes.Any(c => c.Kind == ChangeKind.Added && c.After?.Raw == "6"), "记录新增");
        check(ChartComparison.Compare(b.Read(), a.Read()).Any(c => c.Kind == ChangeKind.Removed), "反向对照包含删除");
        foreach (var (source, draft) in new[] { (a, b), (b, a) })
        {
            var before = source.Read();
            var after = draft.Read();
            var steps = ChartComparison.Compare(before, after);
            foreach (var step in steps)
            {
                var edit = ChartComparison.Restore(before, after, step);
                check(edit != null, $"可单独还原 {step.Kind}");
                var result = SharedEdits.Apply(draft.Get(draft.Key), after, (double)draft.FirstMilliseconds(draft.Level), [edit!.Value]);
                check(ChartComparison.Compare(before, result.Chart).Length == steps.Length - 1, $"还原只影响选中的 {step.Kind}");
            }
        }
        var tempo = ChartComparison.Compare(a.Read(), new Document(prior.Replace("(120)", "(150)")).Read());
        check(tempo.Any(c => c.Kind == ChangeKind.Timing), "Timing 变更");
        check(ChartComparison.Fields(a, new Document(Document.Set(prior, "title", "新版")), 5).Count() == 1, "元数据变更");
        check(a.Text == prior && b.Text == next, "对照不会修改原始文本");
        var mark = new ReviewMark(Guid.NewGuid(), 5, 0, 1, "1", "试谱员", "同拍第二个物件 🎶", false, true, 1);
        var doc = new ReviewData(prior, next, [mark, mark with { Id = Guid.NewGuid(), Level = 4, Resolved = true }], 5, 1234.5);
        var dir = Directory.CreateTempSubdirectory("MaiEditor-ReviewTests-");
        string file = Path.Combine(dir.FullName, "compare.maireview");
        string wav = Path.Combine(dir.FullName, "本机音轨.wav");
        var data = new byte[1024];
        "RIFF0000WAVE"u8.CopyTo(data);
        File.WriteAllBytes(wav, data);
        void Reject(Action action, string name)
        {
            try { action(); }
            catch (Exception ex) when (ex is FormatException or InvalidDataException or IOException or System.Text.Json.JsonException)
            {
                check(true, name);
                return;
            }
            throw new Exception(name + " 未拒绝");
        }
        try
        {
            ReviewFile.Write(file, doc, wav, false);
            var saved = ReviewFile.Read(file);
            check(saved.Data.Marks.SequenceEqual(doc.Marks) && saved.Data.Position == 1234.5, "中文批注、重复次序和位置回读");
            check(saved.Data.Before == prior && saved.Data.After == next, "保留全部难度与未知字段");
            check(saved.Music?.Matches(wav) == true && !saved.Music.Included, "默认仅记录摘要");
            using (var zip = ZipFile.OpenRead(file))
            {
                check(zip.Entries.Count == 1, "默认不含音轨");
                using var reader = new StreamReader(zip.Entries[0].Open());
                string text = reader.ReadToEnd();
                check(!text.Contains(dir.FullName) && !text.Contains("MAI1|"), "审阅包不含本机目录和房间邀请");
            }
            Reject(() => ReviewFile.Write(file, doc with { Marks = [mark, mark] }, wav, true), "禁止重复批注");
            Reject(() => ReviewFile.Write(file, doc with { Position = double.NaN }, null, false), "禁止错误时间");
            Reject(() => ReviewFile.Write(file, doc with { Marks = [mark with { Text = new string('字', 481) }] }, null, false), "限制过长批注");
            check(ReviewFile.Read(file).Data.Marks.Length == 2, "写入被拒绝后原文件仍可用");
            var reply = new ReviewReply(Guid.NewGuid(), "谱师", "已改成双押", 123);
            Reject(() => ReviewFile.Write(file, doc with { Marks = [mark with { Replies = [reply, reply] }] }, null, false), "重复回复编号");
            Reject(() => ReviewFile.Write(file, doc with { Marks = [mark with { Replies = [reply with { Text = " " }] }] }, null, false), "空回复");
            Reject(() => ReviewFile.Write(file, doc with { Marks = [mark with { Created = -1 }] }, null, false), "异常时间戳");
            ReviewFile.Write(file, doc with { Marks = [mark with { Resolved = true, Replies = [reply] }] }, wav, true);
            var second = ReviewFile.Read(file);
            check(second.Data.Marks.Single().Replies?.Single() == reply, "批注线程与回复人保留");
            check(second.Data.Marks.Single().Resolved && dir.GetFiles("*.bak").Length == 1, "修改状态，替换保留备份");
            string cached = second.LoadMusic(file, dir.FullName);
            check(second.Music!.Included && File.ReadAllBytes(cached).SequenceEqual(data) && cached != wav, "受管缓存加载自带音轨");
            File.Delete(cached);
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
            {
                using var song = zip.GetEntry("music.wav")!.Open();
                song.Position = 512;
                song.WriteByte(100);
            }
            Reject(() => second.LoadMusic(file, dir.FullName), "损坏的音乐不能写入最终位置");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Update)) zip.CreateEntry("../outside.txt");
            Reject(() => ReviewFile.Read(file), "禁止额外条目与跨目录文件");
            File.WriteAllText(file, "invalid");
            Reject(() => ReviewFile.Read(file), "识别损坏的审阅文件");
        }
        finally
        {
            foreach (var item in dir.EnumerateFiles()) item.Delete();
            dir.Delete();
        }
    }
}
