// 按确定的物件编号模拟成员交错编辑、丢失回执、部分写入和个体撤销。
using System.Diagnostics;
using System.Reflection;
using MaiEditor;
using MaiEditor.Collaboration;

internal static class RoomTests
{
    internal sealed class Clock : TimeProvider
    {
        public DateTimeOffset Time = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Time;
    }
    internal static readonly string Source = Document.Set(Document.Empty, "inote_5",
        "\n(120){4}1/1,1-5p8[4:2]*q4[4:2],E3`B4,(180)4h[4:1],|| 原注释\n,E") + "&custom=练习 ⭐\n&inote_4=(120){4}5,E\n";

    internal static RoomEdit Make(Sheet sheet, int index, string raw, double time = 0, long music = 0)
    {
        var key = index < 0 ? default : sheet.Map(5).Keys[index];
        return new(Guid.NewGuid(), 5, sheet.Map(5).Epoch, sheet.Revision, music, EditKind.Notes,
            [new(key.Id, key.Version, raw, time)]);
    }

    static void BranchIdentities(Action<bool, string> check)
    {
        var board = new RoomBoard(Document.Set(Document.Empty, "inote_5", "(120){16}1-3[8:1]*-5[8:1]/2,,E"));
        var replica = board.Current;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var original = replica.Map(5).Keys;
        long[] Send(Guid who, RoomEdit edit)
        {
            var result = board.Submit(who, RoomRole.Editor, edit);
            check(result.Result.Ok, "Branch transaction: " + result.Result.Error);
            replica = replica.Apply(result.Change!);
            check(replica.Digest == board.Current.Digest, "Branch delta matches server");
            return result.Change!.Selection;
        }
        RoomEdit History(EditKind kind) => new(Guid.NewGuid(), 5, 0, replica.Revision, 0, kind);
        var duplicate = Make(replica, 0, "1-3[8:1]");
        long copy = Send(alice, duplicate with { Changes = [duplicate.Changes![0] with { Duplicate = true }] }).Single();
        check(replica.Map(5).Keys.Select(k => k.Id).SequenceEqual([original[0].Id, copy, original[1].Id, original[2].Id]),
            "Identical duplicates retain separate IDs");
        Send(bob, Make(replica, 0, "1-7[8:1]"));
        Send(alice, History(EditKind.Undo));
        check(replica.Source.Contains("1-7[8:1]*-5[8:1]/2") && replica.Map(5).Keys[1] == original[1], "Undo removes only the copy");
        Send(alice, History(EditKind.Redo));
        check(board.Link(5, copy).Raw == "1-3[8:1]" && board.Link(5, original[0].Id).Raw == "1-7[8:1]", "Redo keeps peer edit and copy ID");
        var before = board.Current;
        var invalid = board.Submit(alice, RoomRole.Editor, Make(replica, -1, "1-3[8:1]*-5[8:1]"));
        check(!invalid.Result.Ok && board.Current == before, "One mutation cannot introduce two branch IDs");
        Send(bob, Make(replica, 1, "1@-5[8:1]"));
        check(board.Link(5, original[1].Id).Raw == "1@-5[8:1]" && board.Link(5, copy).Raw == "1-3[8:1]", "Head split preserves the other branches");
        Send(bob, History(EditKind.Undo));
        check(board.Link(5, original[1].Id).Raw == "1-5[8:1]" && replica.Source.Contains("1-7[8:1]*-3[8:1]*-5[8:1]"), "Undo rejoins the same branch");
    }

    public static void Run(Action<bool, string> check)
    {
        ScriptRoomTests.Run(check);
        BranchIdentities(check);
        var clock = new Clock();
        var board = new RoomBoard(Source, clock);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var start = board.Current;
        var keys = start.Map(5).Keys;
        check(keys.Length == 7 && board.Link(5, keys[3].Id).Raw == "1q4[4:2]", "Shared slide branches need separate room keys");
        var replica = start;
        Submission Send(Guid who, RoomEdit edit, bool ok = true, RoomRole role = RoomRole.Editor)
        {
            var result = board.Submit(who, role, edit);
            check(result.Result.Ok == ok, $"协同事务 {edit.Kind} {result.Result.Error}");
            if (result.Change != null) replica = replica.Apply(result.Change);
            check(replica.Digest == board.Current.Digest, "客户端与权威端摘要相同");
            return result;
        }
        void Refuse(Action call, string name)
        {
            try { call(); }
            catch (FormatException) { check(true, name); return; }
            check(false, name);
        }
        RoomEdit Undo(bool redo = false) => new(Guid.NewGuid(), 5, 0, board.Current.Revision, 0, redo ? EditKind.Redo : EditKind.Undo);
        var layered = new RoomBoard(Document.Set(Document.Empty, "inote_5", "(120){4}\n@{8}1,\n1,2,E"), clock);
        void LayerEdit(RoomEdit edit, bool accepted = true)
        {
            var outcome = layered.Submit(a, RoomRole.Editor, edit);
            check(outcome.Result.Ok == accepted, $"叠加流事务 {edit.Kind} {outcome.Result.Error}");
        }
        void LayerUndo(bool redo = false) => LayerEdit(new(Guid.NewGuid(), 5, 0, layered.Current.Revision, 0, redo ? EditKind.Redo : EditKind.Undo));
        var identities = layered.Current.Map(5).Keys;
        LayerEdit(Make(layered.Current, -1, "1") with { Changes = [new(0, 0, "1", 0, Stream: 2)] }, false);
        LayerEdit(Make(layered.Current, -1, "1") with { Changes = [new(0, 0, "1", 0, Stream: 1)] });
        var written = layered.Current.Map(5).Keys[0];
        check(layered.Current.Map(5).Keys.Skip(1).SequenceEqual(identities), "协作叠加流添加不抢用同拍同轨主谱编号");
        LayerEdit(Make(layered.Current, 0, "1", 375));
        check(new Document(layered.Current.Source).Read().Notes.Any(n => n.Time == 375 && n.Stream == 1) &&
            layered.Current.Map(5).Keys[2].Id == written.Id, "协作拖出原流末尾保留所属流和编号");
        LayerEdit(Make(layered.Current, 2, ""));
        LayerUndo();
        check(new Document(layered.Current.Source).Read().Notes.Any(n => n.Time == 375 && n.Stream == 1) &&
            layered.Current.Map(5).Keys[2].Id == written.Id, "撤销删除回到原叠加流");
        LayerUndo(true);
        check(layered.Current.Map(5).Keys.Select(k => k.Id).SequenceEqual(identities.Select(k => k.Id)), "个人重做沿用原流身份");
        var indexed = new Document("&first=0.2\n&INOTE_5=(120){4}1,E   \r\n&inote_5=(120){4}2,E\n&empty=  \n");
        var copy = new Document(indexed.Text);
        check(indexed.Get("empty", "缺失") == "" && indexed.Get("inote_5") == "(120){4}1,E", "字段索引保留空值和首个同名字段");
        indexed.ShiftOffset(1270, false);
        check(!indexed.SameDifficulty(copy, 5) && indexed.SameDifficulty(copy, 4), "单难度 Offset 触发对应变化");
        indexed.Undo();
        check(indexed.SameDifficulty(copy, 5), "撤销使字段索引失效");
        Refuse(() => (start with { Levels = null! }).Validate(), "缺失物件映射的快照");
        var insert = Make(start, -1, "A1");
        var first = Send(a, insert);
        var delta = first.Change!;
        Refuse(() => start.Apply(delta with { Maps = [delta.Maps.Single(), delta.Maps.Single()] }), "同一难度不接受重复索引");
        Refuse(() => start.Apply(delta with { Maps = [null!] }), "不接受缺失的索引补丁");
        var duplicate = Send(a, insert);
        check(first.Result == duplicate.Result && duplicate.Change == null && replica.Revision == 1, "丢失确认后相同操作只执行一次");
        Send(b, insert, false);
        Send(a, insert with { Changes = [new(0, 0, "4", 0)] }, false);
        Send(a, Make(start, 1, "2"));
        Send(b, Make(start, 0, "3"));
        check(replica.Map(5).Keys[1].Id == keys[0].Id && replica.Map(5).Keys[2].Id == keys[1].Id &&
              replica.Source.Contains("A1/3/2") && replica.Source.Contains("|| 原注释") && replica.Source.Contains("&custom=练习 ⭐"),
            "完全相同的同轨物件分别操作并保留注释字段");
        Send(a, Make(start, 0, "4"), false);
        Send(a, Undo());
        check(replica.Source.Contains("A1/3/1"), "撤销不会删除他人的改动");
        Send(b, Make(replica, 2, "7"));
        Send(a, Undo(true), false);
        var lease = new Reservation(Guid.NewGuid(), 5, 0, replica.Revision, [keys[2]]);
        board.Acquire(a, RoomRole.Editor, lease);
        Refuse(() => board.Acquire(b, RoomRole.Editor, lease with { Id = Guid.NewGuid() }), "另一分支也不能占用同一条 Slide");
        var x = Make(replica, 3, "4-8[4:1]", 500);
        Send(b, x, false);
        var y = Make(replica, 2, "2");
        Send(b, y with { Changes = [y.Changes![0], x.Changes![0]] }, false);
        check(replica.Source.Contains("A1/3/7"), "多选要么全部提交要么全部不改");
        Send(b, y);
        clock.Time += TimeSpan.FromSeconds(16);
        Send(a, x with { Lease = lease.Id }, false);
        check(board.Occupied().Length == 0, "过期凭据不能提交");
        Send(a, x);
        var old = board.Link(5, keys[2].Id);
        Send(a, Make(replica, 3, "4-8[4:1]", 250));
        check(old.Time == 500 && board.Link(5, old.Id).Time == 250, "聊天分享可跟踪换时物件");
        Send(a, Make(replica, 3, "", 250));
        Refuse(() => board.Link(5, old.Id), "已删除的分享拒绝替代物件");
        Send(a, Undo());
        check(board.Link(5, old.Id).Time == 250, "删除撤销恢复原编号");
        Send(a, Undo());
        check(board.Link(5, old.Id).Time == 500, "连续撤销恢复移动时间");
        var level = new Reservation(Guid.NewGuid(), 5, 0, replica.Revision, []);
        board.Acquire(a, RoomRole.Editor, level);
        Send(b, Make(replica, -1, "A2"), false);
        Send(b, new(Guid.NewGuid(), 4, 0, replica.Revision, 0, EditKind.Notes, [new(0, 0, "8", 0)]));
        var whole = new RoomEdit(Guid.NewGuid(), 5, 0, level.Basis, 0, EditKind.Level,
            Text: new Document(replica.Source).Get("inote_5").Replace("A1", "A2"), Lease: level.Id);
        Send(a, whole);
        check(replica.Source.Contains("8/5") && replica.Source.Contains("A2"), "文本独占不覆盖其他难度");
        Send(b, Make(start, -1, "A1"), false);
        Send(b, Make(replica, -1, "5"), false, RoomRole.Viewer);
        Send(b, whole with { Id = Guid.NewGuid(), Kind = EditKind.Project, Text = Source }, false);
        var reset = new RoomEdit(Guid.NewGuid(), 5, replica.Map(5).Epoch, replica.Revision, 0, EditKind.Project,
            Text: Document.Set(replica.Source, "title", "舞台 🎵"));
        Send(a, reset, true, RoomRole.Host);
        var before = replica;
        Send(a, reset with { Id = Guid.NewGuid(), Basis = replica.Revision, Text = Document.Set(replica.Source, "title", "舞台 🎶") }, true, RoomRole.Host);
        check(replica.Digest == before.Apply(board.Since(before.Revision)!.Single()).Digest, "增量变更不截断代理对");
        Refuse(() => start.Apply(board.Since(before.Revision)!.Single()), "拒绝缺失版本");
        board.ReplaceMusic();
        Send(a, Make(replica, -1, "B4"), false);
        TestTiming(check, a, b);
        TestJournal(check, a);
        TestProcessExit(check);
        Interleave(check);
    }

    static void TestTiming(Action<bool, string> check, Guid host, Guid guest)
    {
        var board = new RoomBoard(Source);
        var original = board.Current;
        var doc = new Document(Source);
        var stale = Make(original, 0, "4");
        string replacement = doc.Get(doc.Key).Replace("(120)", "(144)");
        var lease = Guid.NewGuid();
        board.Acquire(guest, RoomRole.Editor, new(lease, 5, 0, 0, []));
        var timing = new RoomEdit(Guid.NewGuid(), 5, 0, 0, 0, EditKind.Level, Text: replacement, Lease: lease);
        check(!board.Submit(guest, RoomRole.Editor, timing).Result.Ok, "编辑者不能从文本修改 Timing");
        var change = board.Submit(host, RoomRole.Host, timing with { Lease = default });
        check(change.Result.Ok && original.Apply(change.Change!).Digest == board.Current.Digest &&
            !board.Submit(guest, RoomRole.Editor, stale).Result.Ok, "房主变更 BPM 后拒绝原拍点提交");
        var shifted = new Document(board.Current.Source);
        shifted.ShiftOffset(1270, true);
        var edit = new RoomEdit(Guid.NewGuid(), 5, 1, 1, 0, EditKind.Project, Text: shifted.Text);
        check(!board.Submit(guest, RoomRole.Editor, edit).Result.Ok, "普通成员不能修改项目偏移");
        Sheet prior = board.Current;
        var all = board.Submit(host, RoomRole.Host, edit);
        var result = new Document(prior.Apply(all.Change!).Source);
        check(result.FirstMilliseconds(5) == 1270 && result.FirstMilliseconds(4) == 1270 && result.Get("first_4") == "",
            "整体 Offset 保持其他难度的继承");
        result.Level = 4;
        result.ShiftOffset(-270, false);
        prior = board.Current;
        var local = board.Submit(host, RoomRole.Host, edit with { Id = Guid.NewGuid(), Basis = prior.Revision, Text = result.Text });
        var single = new Document(prior.Apply(local.Change!).Source);
        check(single.FirstMilliseconds(5) == 1270 && single.FirstMilliseconds(4) == 1000, "单难度 Offset 独立提交");
        single.Set("inote_6", "(140){4}6,E");
        check(board.Submit(host, RoomRole.Host, edit with { Id = Guid.NewGuid(), Basis = board.Current.Revision, Text = single.Text }).Result.Ok &&
            board.Current.Map(6).Keys.Length == 1, "房主创建难度");
        single.Set("inote_6", "(140){4}6/2,E");
        check(board.Submit(host, RoomRole.Host, edit with { Id = Guid.NewGuid(), Basis = board.Current.Revision, Text = single.Text }).Result.Ok &&
            board.Current.Map(6).Keys.Length == 2, "房主覆盖难度并重建编号");
    }

    // 只使用内存中的权威副本和增量回放，实谱不会传给网络测试或写回文件。
    public static void CheckLocalChart(Document song, Action<bool, string> check)
    {
        var board = new RoomBoard(song.Text);
        var replica = board.Current;
        var author = Guid.NewGuid();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int count = 0;
        for (int level = 1; level <= 7; level++)
        {
            var map = replica.Map(level);
            if (map.Keys.Length == 0) continue;
            var note = new Document(replica.Source) { Level = level }.Read().Notes[0];
            var key = map.Keys[0];
            var edit = new RoomEdit(Guid.NewGuid(), level, map.Epoch, replica.Revision, 0, EditKind.Notes,
                [new(key.Id, key.Version, note.Raw == "A1" ? "B2" : "A1", note.Time)]);
            var response = board.Submit(author, RoomRole.Editor, edit);
            check(response.Result.Ok, $"实谱难度 {level} 单项提交 {response.Result.Error}");
            replica = replica.Apply(response.Change!);
            check(replica.Map(level).Keys[0].Id == key.Id && replica.Digest == board.Current.Digest, "增量保留物件编号");
            var back = board.Submit(author, RoomRole.Editor, edit with
            {
                Id = Guid.NewGuid(), Basis = replica.Revision, Kind = EditKind.Undo, Changes = null
            });
            check(back.Result.Ok && (replica = replica.Apply(back.Change!)).Source == song.Text, "个人撤销后实谱不变");
            count++;
        }
        Console.WriteLine($"离线验证 {count} 个难度的增量与撤销，共 {watch.Elapsed.TotalMilliseconds:F1} ms");
    }

    static void TestJournal(Action<bool, string> check, Guid author)
    {
        var file = Path.Combine(Path.GetTempPath(), $"MaiEditor-{Guid.NewGuid():N}.room");
        try
        {
            var board = new RoomBoard(Source, journal: new RoomJournal(file));
            RoomEdit? last = null;
            for (int i = 0; i < 104; i++)
            {
                last = Make(board.Current, 0, i % 2 == 0 ? "2" : "1");
                check(board.Submit(author, RoomRole.Host, last).Result.Ok, "写入确认记录");
            }
            var stale = new RoomBoard(Source, journal: new RoomJournal(file));
            var writer = Make(board.Current, 0, "5");
            check(board.Submit(author, RoomRole.Host, writer).Result.Ok &&
                !stale.Submit(author, RoomRole.Host, Make(stale.Current, 0, "6")).Result.Ok &&
                new RoomJournal(file).Read().Digest == board.Current.Digest, "即使文件长度不变也不能覆盖已写入的恢复记录");
            byte[] bytes = File.ReadAllBytes(file);
            int end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            using (var interrupted = File.OpenWrite(file))
            {
                interrupted.Position = end;
                interrupted.Write("{\"Change\":"u8);
            }
            var restored = new RoomBoard(Source, journal: new RoomJournal(file));
            check(restored.Current.Digest == board.Current.Digest && restored.Result(author, last!.Id)?.Revision == 104, "不完整尾记录之前的快照、增量与回执恢复");
            var next = Make(restored.Current, 0, "4");
            restored.BeforePublish = (_, _) => throw new IOException("模拟磁盘满");
            check(!restored.Submit(author, RoomRole.Host, next).Result.Ok && restored.Current.Revision == 105, "日志失败禁止广播");
            restored.BeforePublish = null;
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                check(!restored.Submit(author, RoomRole.Host, next).Result.Ok && restored.Current.Revision == 105,
                    "独占恢复记录期间写入失败不应变更房间");
            check(restored.Submit(author, RoomRole.Host, next).Result.Ok && new RoomJournal(file).Read().Revision == 106, "可从最后完整日志继续");
            // 去掉预留空间模拟旧格式恢复文件，下次追加与新版使用同一条路径。
            bytes = File.ReadAllBytes(file);
            using (var legacy = File.OpenWrite(file)) legacy.SetLength(Array.LastIndexOf(bytes, (byte)'\n') + 1);
            restored = new RoomBoard(Source, journal: new RoomJournal(file));
            check(restored.Submit(author, RoomRole.Host, Make(restored.Current, 0, "7")).Result.Ok &&
                new RoomJournal(file).Read().Digest == restored.Current.Digest, "兼容没有预留区的旧恢复文件");
            File.AppendAllText(file, "{}\n");
            check(!restored.Submit(author, RoomRole.Host, Make(restored.Current, 0, "8")).Result.Ok &&
                File.ReadAllText(file).EndsWith("{}\n"), "不覆盖被外部追加的内容");
            bool rejected = false;
            try { new RoomJournal(file).Read(); } catch (FormatException) { rejected = true; }
            check(rejected, "拒绝损坏的完整日志行");
        }
        finally { File.Delete(file); }
    }

    static string ProbeFile(Guid id) => Path.Combine(Path.GetTempPath(), $"MaiEditor-Probe-{id:N}.mjr");

    // 仅在专用子进程中执行。模拟房主在日志落盘后、回执发出前退出。
    public static void WriteProbe(Guid id)
    {
        string file = ProbeFile(id);
        if (id == default || File.Exists(file)) throw new InvalidOperationException("测试记录已存在");
        var board = new RoomBoard(Source, journal: new RoomJournal(file));
        var operation = Make(board.Current, -1, "A2") with { Id = id };
        if (!board.Submit(id, RoomRole.Host, operation).Result.Ok) throw new Exception("写入恢复记录失败");
        Environment.Exit(82);
    }

    static void TestProcessExit(Action<bool, string> check)
    {
        var id = Guid.NewGuid();
        string file = ProbeFile(id);
        var options = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        options.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        options.ArgumentList.Add("--room-write-probe");
        options.ArgumentList.Add(id.ToString("N"));
        try
        {
            using var child = Process.Start(options) ?? throw new Exception("未能启动恢复测试");
            check(child.WaitForExit(30000) && child.ExitCode == 82, "测试房主在发出回执前退出");
            var board = new RoomBoard(Source, journal: new RoomJournal(file));
            var replay = Make(Sheet.Create(Source), -1, "A2") with { Id = id };
            var retried = board.Submit(id, RoomRole.Host, replay);
            check(retried.Result.Ok && retried.Change == null && board.Current.Revision == 1 &&
                board.Current.Map(5).Keys.Length == Sheet.Create(Source).Map(5).Keys.Length + 1 && board.Occupied().Length == 0,
                "新进程恢复后丢回执的物件不重复，旧占用不恢复");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    static void Interleave(Action<bool, string> check)
    {
        const int seed = 724918;
        var random = new Random(seed);
        var board = new RoomBoard(Document.Set(Document.Empty, "inote_5", "(120){4}1/2/3/4,E"));
        var members = Enumerable.Range(0, 4).Select(i => Guid.NewGuid()).ToArray();
        var replicas = members.Select(_ => board.Current).ToArray();
        for (int i = 0; i < 10000; i++)
        {
            int slot = random.Next(4);
            var old = board.Link(5, board.Current.Map(5).Keys[slot].Id);
            var command = Make(replicas[slot], slot, (old.Lane % 8 + 1).ToString());
            var batch = board.Submit(members[slot], RoomRole.Editor, command);
            if (!batch.Result.Ok) throw new Exception($"种子 {seed} 在 {i} 失败 {batch.Result.Error}");
            if (i % 10 == 0) check(board.Submit(members[slot], RoomRole.Editor, command).Change == null, "重复回执");
            if (i % 7 == 0)
                for (int m = 0; m < members.Length; m++)
                    foreach (var delta in board.Since(replicas[m].Revision)!) replicas[m] = replicas[m].Apply(delta);
            else
                foreach (var delta in board.Since(replicas[slot].Revision)!) replicas[slot] = replicas[slot].Apply(delta);
        }
        foreach (var client in replicas)
            check(board.Since(client.Revision)!.Aggregate(client, (s, delta) => s.Apply(delta)).Digest == board.Current.Digest,
                $"四客户端一万次操作一致，种子 {seed}");
        check(board.Since(0) == null, "超过增量窗口返回快照");
    }
}
