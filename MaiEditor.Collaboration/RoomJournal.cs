// 房主专用的本地快照和追加日志。不保存邀请、连接凭据、聊天或素材路径。
using System.Diagnostics;
using System.Text.Json;
namespace MaiEditor.Collaboration;

public sealed class RoomJournal(string file)
{
    sealed record Ack(Receipt Result, string Hash);
    sealed record Checkpoint(Sheet Snapshot, Ack[] Operations, int Version = 2);
    // Windows 扩展文件时还要同步更新文件长度。每次写快照时给后续短记录预留空间。
    // 空白区全为零，最后一个换行符仍是可恢复数据的边界，旧日志也遵循该规则。
    static readonly byte[] reserve = OperatingSystem.IsWindows() ? new byte[128 * 1024] : [];
    readonly List<Ack> operations = [];
    DateTime last = DateTime.UtcNow;
    long validBytes, observedBytes;
    bool partialTail, needsUpgrade;
    public TimeSpan LongestWrite { get; private set; }
    public string FileName { get; } = Path.GetFullPath(file);

    public Sheet Read() => Open(null, (_, _) => { });
    public string ReadSource() => Open(null, (_, _) => { }, sourceOnly: true).Source;

    internal Sheet Open(Sheet? initial, Action<Receipt, string> accepted, bool sourceOnly = false)
    {
        operations.Clear();
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        if (!File.Exists(FileName))
        {
            if (initial == null) throw new FileNotFoundException(Ui.Tr("未找到协作恢复记录"));
            SaveCheckpoint(initial);
            return initial;
        }
        if (new FileInfo(FileName).LinkTarget != null) throw new IOException(Ui.Tr("不能读取链接的恢复记录"));
        using var file = File.OpenRead(FileName);
        if (file.Length > 128L * 1024 * 1024) throw new FormatException(Ui.Tr("恢复记录过大"));
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        observedBytes = file.Length;
        // 断电写到一半的尾行没有换行符，不作为已经确认的事务。
        validBytes = Array.LastIndexOf(bytes, (byte)'\n') + 1;
        partialTail = bytes.AsSpan((int)validBytes).ContainsAnyExcept((byte)0);
        var lines = bytes.AsSpan(0, (int)validBytes);
        int first = lines.IndexOf((byte)'\n');
        if (first < 1) throw new FormatException(Ui.Tr("缺少可用的协作快照"));
        var checkpoint = Parse<Checkpoint>(lines[..first]);
        if (checkpoint.Snapshot == null || checkpoint.Operations == null || checkpoint.Operations.Length > RoomBoard.ReceiptWindow ||
            checkpoint.Operations.Length != Math.Min(checkpoint.Snapshot.Revision, RoomBoard.ReceiptWindow))
            throw new FormatException(Ui.Tr("缺少快照或操作记录"));
        if (checkpoint.Version is not (2 or 3)) throw new FormatException("Unsupported room journal version");
        needsUpgrade = checkpoint.Version == 2;
        var sheet = checkpoint.Snapshot;
        sheet.Validate(needsUpgrade);
        long revision = sheet.Revision - checkpoint.Operations.Length;
        var seen = new HashSet<Guid>();
        void Track(Ack? op)
        {
            if (op?.Result is not { Ok: true } receipt || receipt.Member == default || receipt.Id == default ||
                !seen.Add(receipt.Id) || receipt.Revision != ++revision ||
                op.Hash is not { Length: 64 } || !op.Hash.All(char.IsAsciiHexDigit))
                throw new FormatException(Ui.Tr("协作回执缺失或损坏"));
            operations.Add(op);
            // 保留与房主相同的去重窗口。
            if (operations.Count > RoomBoard.ReceiptWindow) seen.Remove(operations[operations.Count - RoomBoard.ReceiptWindow - 1].Result.Id);
        }
        foreach (var op in checkpoint.Operations) Track(op);
        lines = lines[(first + 1)..];
        int count = 0;
        while (!lines.IsEmpty)
        {
            int end = lines.IndexOf((byte)'\n');
            if (++count > 100 || end < 1) throw new FormatException(Ui.Tr("恢复增量数量异常"));
            var record = Parse<CommitRecord>(lines[..end]);
            if (record.Change == null || record.Result == null || record.Change.Member != record.Result.Member ||
                record.Change.Operation != record.Result.Id || record.Change.Revision != record.Result.Revision)
                throw new FormatException(Ui.Tr("协作恢复记录与回执不匹配"));
            Track(new(record.Result, record.RequestHash));
            sheet = sheet.Apply(record.Change, needsUpgrade);
            lines = lines[(end + 1)..];
        }
        if (needsUpgrade && !sourceOnly) sheet = ExpandKeys(sheet);
        foreach (var op in operations) accepted(op.Result, op.Hash);
        return sheet;
    }

    // Legacy deltas address whole tokens, so expand only after verifying their original digests.
    static Sheet ExpandKeys(Sheet sheet)
    {
        var used = sheet.Levels.SelectMany(m => m.Keys).Select(k => k.Id).ToHashSet();
        var levels = sheet.Levels.ToArray();
        for (int level = 1; level <= levels.Length; level++)
        {
            var map = sheet.Map(level);
            var notes = Sheet.Read(sheet.Source, level).Notes;
            var keys = new List<NoteKey>(map.Keys.Length);
            int next = 30000;
            for (int i = 0; i < notes.Count; i++)
            {
                var key = map.Keys[i];
                keys.Add(key);
                int count = notes[i].Slides.Count < 2 ? 1 : Edits.VisualNotes(notes[i]).Count;
                for (int j = 1; j < count; j++)
                {
                    long id;
                    do id = Sheet.Identity(level, sheet.Revision, next++); while (!used.Add(id));
                    keys.Add(key with { Id = id });
                }
            }
            levels[level - 1] = map with { Keys = keys.ToArray() };
        }
        var result = Sheet.Pack(sheet.Revision, sheet.Source, levels);
        result.Validate();
        return result;
    }

    static T Parse<T>(ReadOnlySpan<byte> bytes) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(bytes, Wire.Json) ?? throw new FormatException(Ui.Tr("恢复记录为空")); }
        catch (JsonException ex) { throw new FormatException(Ui.Tr("协作恢复记录损坏"), ex); }
    }

    void CheckPosition(FileStream stream)
    {
        // 预留空间允许写入后文件总长不变。另一写入者占用了下一条记录的位置时也要拒绝。
        if (stream.Length == observedBytes)
        {
            stream.Position = validBytes;
            if (partialTail || validBytes == observedBytes || stream.ReadByte() == 0) return;
        }
        throw new IOException(Ui.Tr("协作日志被外部修改"));
    }

    internal void Write(Sheet next, CommitRecord entry)
    {
        long stamp = Stopwatch.GetTimestamp();
        operations.Add(new(entry.Result, entry.RequestHash));
        try
        {
            // 读到未完成的尾记录后，第一次提交用新快照替换，避免残片混入下一条记录。
            if (needsUpgrade || partialTail || next.Revision % 100 == 0 || validBytes > 16 * 1024 * 1024 || (DateTime.UtcNow - last).TotalSeconds >= 60)
            {
                SaveCheckpoint(next);
                return;
            }
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(entry, Wire.Json);
            // Windows 在每次写入时请求直写，回执仍要等数据写完。其他系统保留显式刷盘。
            bool writeThrough = OperatingSystem.IsWindows();
            using var stream = new FileStream(FileName, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 4096,
                writeThrough ? FileOptions.WriteThrough : FileOptions.None);
            CheckPosition(stream);
            stream.Position = validBytes;
            stream.Write(data);
            stream.WriteByte((byte)'\n');
            stream.Flush(!writeThrough);
            validBytes = stream.Position;
            observedBytes = Math.Max(observedBytes, validBytes);
        }
        catch
        {
            operations.RemoveAt(operations.Count - 1);
            throw;
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(stamp);
            if (elapsed > LongestWrite) LongestWrite = elapsed;
        }
    }

    void SaveCheckpoint(Sheet sheet)
    {
        var name = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            long size;
            using (var stream = new FileStream(name, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new Checkpoint(sheet, operations.TakeLast(RoomBoard.ReceiptWindow).ToArray(), 3), Wire.Json);
                stream.WriteByte((byte)'\n');
                size = stream.Position;
                stream.Write(reserve);
                stream.Flush(true);
            }
            if (observedBytes != 0)
            {
                using var previous = File.OpenRead(FileName);
                CheckPosition(previous);
            }
            File.Move(name, FileName, observedBytes != 0);
            if (operations.Count > RoomBoard.ReceiptWindow) operations.RemoveRange(0, operations.Count - RoomBoard.ReceiptWindow);
            validBytes = size;
            observedBytes = size + reserve.Length;
            partialTail = false;
            needsUpgrade = false;
            last = DateTime.UtcNow;
        }
        finally
        {
            if (File.Exists(name)) File.Delete(name);
        }
    }
}
