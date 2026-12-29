using MaiEditor;
using MaiEditor.Collaboration;

internal static class ScriptRoomTests
{
    public static void Run(Action<bool, string> check)
    {
        const string text = "\n(120){4}1/2,3,4-7[8:1]*-6[8:1],,E";
        var board = new RoomBoard(Document.Set(Document.Empty, "inote_5", text));
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var replica = board.Current;
        var keys = replica.Map(5).Keys;
        string Body() => new Document(replica.Source).Get("inote_5");
        RoomEdit Script(string next) => new(Guid.NewGuid(), 5, replica.Map(5).Epoch, replica.Revision, 0,
            EditKind.Script, Script: ScriptChanges.Between(Body(), next));
        RoomEdit History(EditKind kind) => new(Guid.NewGuid(), 5, replica.Map(5).Epoch, replica.Revision, 0, kind);
        void Accept(Guid member, RoomEdit edit, RoomRole role = RoomRole.Editor)
        {
            var answer = board.Submit(member, role, edit);
            check(answer.Result.Ok && answer.Change != null, "正文事务成功 " + answer.Result.Error);
            replica = replica.Apply(answer.Change!);
            check(replica.Digest == board.Current.Digest, "客户端应用差异后摘要一致");
        }
        void Reject(RoomEdit edit, string label, RoomRole role = RoomRole.Editor)
        {
            var answer = board.Submit(a, role, edit);
            check(!answer.Result.Ok && answer.Change == null && board.Current.Digest == replica.Digest, label);
        }

        var old = Script(text.Replace(",3,", ",7,"));
        var vm = RoomTests.Make(replica, 2, "8", 500);
        board.Acquire(b, RoomRole.Editor, new(Guid.NewGuid(), 5, 0, 0, [keys[2]]));
        Reject(old, "正在拖动的物件不能被正文更改");
        string changed = text.Replace("1/2", "1b/2");
        var targets = ScriptChanges.Targets(new Codec().Parse(text, 0), new Codec().Parse(changed, 0), replica.Map(5));
        check(targets.SequenceEqual([keys[0]]), "只申请被修改的物件");
        var lease = Guid.NewGuid();
        board.Acquire(a, RoomRole.Editor, new(lease, 5, 0, 0, targets));
        Accept(a, Script(changed) with { Lease = lease });
        check(board.Occupied().Single().Member == b, "只释放本人的物件占用");
        check(Body() == text.Replace("1/2", "1b/2") && replica.Map(5).Epoch == 0 &&
            replica.Map(5).Keys[0] == keys[0] with { Version = 1 } && replica.Map(5).Keys.Skip(1).SequenceEqual(keys.Skip(1)),
            "精确保留文本、未变物件编号和版本");
        board.Release(b);
        Accept(b, vm);
        Reject(old, "过期差异不能写到新的正文坐标");
        Accept(a, History(EditKind.Undo));
        check(Body().Contains("1/2,8,"), "个人撤销保留其他成员的 VM 修改");
        Accept(a, History(EditKind.Redo));
        check(Body().Contains("1b/2,8,"), "个人重做保留其他成员的 VM 修改");
        Accept(a, Script(Body().Replace("-7[8:1]", "-1[8:1]")));
        check(replica.Map(5).Keys[4] == keys[4] && board.Link(5, keys[3].Id).Raw == "4-1[8:1]",
            "修改同头的一个分支不影响另一个分支");
        Accept(a, Script(Body().Replace(",8,", ",,")));
        Accept(a, History(EditKind.Undo));
        check(board.Link(5, keys[2].Id).Raw == "8", "撤销正文删除恢复原物件编号");
        Accept(a, Script(Body().Replace(",8,", ",8/3,")));
        check(replica.Map(5).Keys[2].Id == keys[2].Id && replica.Map(5).Keys.Length == 6, "新增同拍物件");
        Accept(a, History(EditKind.Undo));
        check(replica.Map(5).Keys.Length == 5, "撤销正文新增");
        string saved = Body();
        Accept(a, Script(saved.Replace(",8,", ",\n|| 副歌 🎵\n8,")));
        check(Body().Contains("|| 副歌 🎵"), "注释与换行原样同步");
        Accept(a, History(EditKind.Undo));
        check(Body() == saved, "正文格式可撤销");
        Reject(Script(Body() + "\n&title=bad"), "不允许越过当前难度注入字段");
        Reject(Script(Body().Replace(",8,", ",8-,")), "无效草稿不改变房间");
        Reject(Script(Body().Replace("120", "140")), "普通成员不能改 BPM");
        Reject(Script(Body().Replace(",8,", ",2,")), "旁观者不能改谱", RoomRole.Viewer);
        Reject(Script(saved) with { Script = new(int.MaxValue, 1, "") }, "差异坐标越界");
        Reject(Script(saved) with { Script = new(0, -1, "") }, "差异长度无效");
        Reject(Script(saved) with { Script = null }, "缺少正文差异");
        var stale = RoomTests.Make(replica, 1, "5");
        Accept(a, Script(Body().Replace("120", "140")), RoomRole.Host);
        Reject(stale, "Timing 改变后拒绝旧物件操作");

        var duplicates = new Codec().Parse("(120){4}1/1,2,E", 0);
        var changedDuplicate = new Codec().Parse("(120){4}2/1,2,E", 0);
        check(ScriptChanges.Targets(duplicates, changedDuplicate, new(0, 0, keys[..3])).SequenceEqual([keys[0]]),
            "同拍重复键保留未编辑的第二个物件");
        var tail = Script(Body().Replace(",,E", ",2,,E"));
        var retained = replica.Map(5).Keys[0];
        Accept(a, tail);
        check(replica.Map(5).Keys[0] == retained, "谱尾添加拍格不会重建前面的物件");
        var held = Guid.NewGuid();
        board.Acquire(a, RoomRole.Editor, new(held, 5, replica.Map(5).Epoch, replica.Revision, [retained]));
        Reject(Script(Body().Replace(",8,", ",3,")) with { Lease = held }, "占用一个物件不能授权修改另一个物件");
        check(board.Occupied().Length == 0, "拒绝后释放短时占用");

        check(ScriptChanges.TryMerge("1,2,3,E", "1-,2,3,E", "1,2,4,E", out string merged) &&
            merged == "1-,2,4,E", "合并远端修改并保留未写完的 Slide");
        check(ScriptChanges.TryMerge("1,2,3,E", "4,2,5,E", "1,6,3,E", out merged) && merged == "4,6,5,E",
            "合并交错的三处改动");
        check(ScriptChanges.TryMerge("1/2,E", "3/2,E", "1/4,E", out merged) && merged == "3/4,E",
            "合并同拍不同物件");
        check(!ScriptChanges.TryMerge("1,2,E", "1b,2,E", "3,2,E", out merged) && merged == "1b,2,E",
            "同一物件冲突保持本机草稿");
        check(!ScriptChanges.TryMerge("1,2,E", "||1,2,E", "1,3,E", out _), "不能用本地注释吞掉远端音符");
        check(!ScriptChanges.TryMerge("\"a,b\"", "\"x,b\"", "\"a,y\"", out _), "同一字幕内的逗号不能用作合并边界");
        check(ScriptChanges.Track("1,2,3", "1b,2,3x", 3) == 4, "光标跟随原拍格");
        check(ScriptChanges.Between("🎵", "🎶").Apply("🎵") == "🎶", "差异不截断代理对");
    }
}
