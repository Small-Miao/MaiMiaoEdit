// 每个房间只有一个提交队列。所有操作在当前副本上按物件版本校验，成功落盘后再对外可见。
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace MaiEditor.Collaboration;

public record Submission(Receipt Result, ChangeSet? Change = null);
public record CommitRecord(Receipt Result, string RequestHash, ChangeSet Change);
public sealed partial class RoomBoard
{
    sealed record Held(Reservation Request, Guid Member, long Until);
    readonly Dictionary<Guid, Held> leases = [];
    readonly Dictionary<Guid, (string Hash, Receipt Result)> completed = [];
    internal const int ReceiptWindow = 4096;
    readonly Queue<Guid> order = [];
    readonly Queue<ChangeSet> recent = [];
    readonly TimeProvider clock;
    readonly RoomJournal? journal;
    public Sheet Current { get; private set; }
    public long Music { get; private set; }
    public Action<Sheet, CommitRecord>? BeforePublish { get; set; }

    public RoomBoard(string source, TimeProvider? clock = null, RoomJournal? journal = null)
    {
        this.clock = clock ?? TimeProvider.System;
        this.journal = journal;
        Current = Sheet.Create(source);
        Current.Validate();
        if (journal != null)
            Current = journal.Open(Current, Remember);
    }

    long Now => clock.GetUtcNow().ToUnixTimeMilliseconds();

    public void Expire()
    {
        long now = Now;
        foreach (var key in leases.Where(p => p.Value.Until <= now).Select(p => p.Key).ToArray())
            leases.Remove(key);
    }
    public Occupancy[] Occupied()
    {
        Expire();
        return leases.Values.Select(l => new Occupancy(l.Member, l.Request.Level, l.Request.Targets.Select(t => t.Id).ToArray())).ToArray();
    }

    public void Release(Guid member, Guid lease = default)
    {
        if (leases.TryGetValue(member, out var held) && (lease == default || lease == held.Request.Id))
            leases.Remove(member);
    }

    public bool Renew(Guid member, Guid lease)
    {
        Expire();
        if (!leases.TryGetValue(member, out var current) || current.Request.Id != lease) return false;
        leases[member] = current with { Until = Now + 15000 };
        return true;
    }

    void CheckOccupied(Guid author, int level, HashSet<long>? targets)
    {
        Expire();
        foreach (var held in leases.Values)
        {
            if (held.Member == author) continue;
            var other = held.Request;
            if (level == 0 || other.Level == 0 ||
                level == other.Level && (targets == null || other.Targets.Length == 0 || other.Targets.Any(k => targets.Contains(k.Id))))
                throw new FormatException(Ui.Tr("目标已被其他成员占用，未提交任何改动"));
        }
    }

    public void Acquire(Guid author, RoomRole role, Reservation request)
    {
        if (role is not (RoomRole.Host or RoomRole.Editor) || request.Level is < 0 or > 7 ||
            request.Id == default || request.Targets == null || request.Targets.Length > 4096 ||
            request.Basis < 0 || request.Basis > Current.Revision)
            throw new FormatException(Ui.Tr("无权申请此占用"));
        var keys = request.Targets;
        if (request.Level == 0)
        {
            if (role != RoomRole.Host || keys.Length != 0 || request.Basis != Current.Revision)
                throw new FormatException(Ui.Tr("只有房主可锁定最新项目"));
        }
        else
        {
            var map = Current.Map(request.Level);
            if (map.Epoch != request.Epoch || keys.Length == 0 && map.LastEdit > request.Basis ||
                keys.Select(k => k.Id).Distinct().Count() != keys.Length || keys.Except(map.Keys).Any())
                throw new FormatException(Ui.Tr("目标版本已改变，请重新选择"));
        }
        CheckOccupied(author, request.Level, keys.Length == 0 ? null : keys.Select(k => k.Id).ToHashSet());
        if (leases.ContainsKey(author)) throw new FormatException(Ui.Tr("请先结束当前操作"));
        leases[author] = new(request, author, Now + 15000);
    }

    public void ReplaceMusic()
    {
        Expire();
        if (leases.Count > 0)
            throw new FormatException(Ui.Tr("请等成员完成正在编辑的物件后再换曲"));
        Music++;
    }

    void Remember(Receipt result, string hash)
    {
        completed[result.Id] = (hash, result);
        order.Enqueue(result.Id);
        if (order.Count > ReceiptWindow) completed.Remove(order.Dequeue());
    }

    internal void Forget(Guid member)
    {
        Release(member);
        histories.Remove(member);
    }

    public ChangeSet[]? Since(long revision)
    {
        if (revision == Current.Revision) return [];
        if (revision < 0 || revision > Current.Revision || Current.Revision - revision > recent.Count)
            return null;
        return recent.Where(d => d.Revision > revision).ToArray();
    }

    public Receipt? Result(Guid member, Guid id) =>
        completed.TryGetValue(id, out var cached) && cached.Result.Member == member ? cached.Result : null;

    public Submission Submit(Guid author, RoomRole role, RoomEdit edit)
    {
        Submission Reject(string message) => new(new(author, edit.Id, false, Current.Revision, message));
        if (role is not (RoomRole.Host or RoomRole.Editor) || edit.Id == default || !Enum.IsDefined(edit.Kind))
            return Reject(Ui.Tr("当前权限不能提交谱面"));
        string hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(edit, Wire.Json)));
        if (completed.TryGetValue(edit.Id, out var cached))
            return cached.Result.Member == author && hash == cached.Hash ? new(cached.Result) : Reject(Ui.Tr("操作编号已使用"));
        try
        {
            // 回执超过保留窗口后，早于窗口的请求只能重新取快照，不能作为新插入再次执行。
            if (edit.Basis < Current.Revision - ReceiptWindow) throw new FormatException(Ui.Tr("基线过旧，请刷新后重试"));
            if (edit.Music != Music || edit.Basis < 0 || edit.Basis > Current.Revision)
                throw new FormatException(Ui.Tr("时间源或基线已改变，请重新对齐"));
            Expire();
            var history = GetHistory(author);
            var stack = edit.Kind == EditKind.Undo ? history.Undo : history.Redo;
            bool reversing = edit.Kind is EditKind.Undo or EditKind.Redo;
            if (reversing && stack.Count == 0) throw new FormatException(Ui.Tr("没有可用的个人撤销或重做记录"));
            var reverse = reversing ? stack[^1] : null;
            if (reverse != null)
            {
                if (edit.Basis != Current.Revision || reverse.Music != Music)
                    throw new FormatException(Ui.Tr("请等同步完成再撤销"));
                edit = reverse.Edit with { Id = edit.Id };
            }
            var map = Current.Map(edit.Level);
            if (edit.Epoch != map.Epoch && edit.Kind != EditKind.Project)
                throw new FormatException(Ui.Tr("当前难度已重建，请重新选择"));
            var targets = edit.Kind == EditKind.Notes ?
                (edit.Changes ?? []).Where(n => n != null && n.Id > 0).Select(n => n.Id).ToHashSet() : null;
            int scope = edit.Kind == EditKind.Project ? 0 : edit.Level;
            // 正文的实际目标由房主解析后确定，不信任客户端提供的物件列表。
            if (edit.Kind != EditKind.Script) CheckOccupied(author, scope, targets);
            else if (edit.Changes != null || edit.Text != null)
                throw new FormatException(Ui.Tr("无效的正文操作"));
            if (edit.Lease != default)
            {
                if (!leases.TryGetValue(author, out var held) || held.Request.Id != edit.Lease ||
                    held.Request.Level != scope || edit.Kind != EditKind.Script && targets == null && held.Request.Targets.Length != 0 ||
                    targets != null && !targets.IsSubsetOf(held.Request.Targets.Select(k => k.Id)))
                    throw new FormatException(Ui.Tr("占用已失效，草稿不能覆盖其他人的修改"));
            }
            else if (leases.ContainsKey(author))
                throw new FormatException(Ui.Tr("请先完成已占用的编辑"));
            if (role != RoomRole.Host && (edit.Kind == EditKind.Project ||
                edit.Kind == EditKind.Level && !reversing && edit.Lease == default))
                throw new FormatException(Ui.Tr("没有项目权限或未取得难度独占"));

            var version = Current.Revision + 1;
            var update = edit.Kind switch
            {
                EditKind.Notes => EditNotes(edit, version, reverse?.Restore),
                EditKind.Script => EditScript(author, edit, version, role),
                _ => EditText(edit, version, role)
            };
            var change = Current.Difference(update.Sheet, author, edit.Id, update.Selection);
            var result = new Receipt(author, edit.Id, true, version);
            var record = new CommitRecord(result, hash, change);
            BeforePublish?.Invoke(update.Sheet, record);
            journal?.Write(update.Sheet, record);
            Current = update.Sheet;
            Remember(result, hash);
            recent.Enqueue(change);
            if (recent.Count > 128) recent.Dequeue();
            if (reversing)
            {
                stack.RemoveAt(stack.Count - 1);
                RebaseOwnHistory(stack, reverse!, update.Reverse);
            }
            else history.Redo.Clear();
            var target = reversing && reverse != null && stack == history.Undo ? history.Redo : history.Undo;
            target.Add(update.Reverse);
            while (target.Count > 64 || target.Count > 1 && target.Sum(x => x.Size) > 4000000)
                target.RemoveAt(0);
            return new(result, change);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or ArithmeticException)
        {
            return Reject(ex is FormatException && ex.Message.Length < 160 ? ex.Message : Ui.Tr("协作编辑校验失败"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Reject(Ui.Tr("房主恢复记录写入失败，未应用本次操作"));
        }
        finally
        {
            if (edit.Lease != default) Release(author, edit.Lease);
        }
    }
}
