// 收到变更后先验证父版本和摘要。重连只查询未确认的操作，不盲目重发写入。
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
namespace MaiEditor.Collaboration;

public sealed partial class RoomClient
{
    async Task ConnectLoop()
    {
        int retry = 0;
        bool retriedHandshake = false;
        try
        {
            while (!exit.IsCancellationRequested)
            {
                using var socket = new ClientWebSocket();
                using var connection = CancellationTokenSource.CreateLinkedTokenSource(exit.Token);
                var cancel = connection.Token;
                var queue = Channel.CreateBounded<Packet>(64);
                Task? writer = null;
                bool opened = false;
                try
                {
                    lock (gate) { active = socket; outgoing = queue; }
                    socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(5);
                    socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(15);
                    // 限制整个升级握手，避免隧道已接受 TCP 但没有再转发时一直等待。
                    using (var opening = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                    {
                        opening.CancelAfter(TimeSpan.FromSeconds(8));
                        await socket.ConnectAsync(endpoint, http, opening.Token);
                    }
                    opened = true;
                    await Transport.Send(socket, new(Event.Hello)
                    {
                        Text = name, Room = Room, Key = token ?? invite.Ticket, Revision = current?.Revision ?? -1,
                        Digest = current?.Digest, Id = pending
                    }, cancel);
                    writer = WriteLoop(socket, queue.Reader, cancel);
                    while (true)
                    {
                        var p = await Transport.Receive(socket, 12 * 1024 * 1024, cancel);
                        if (p.Kind == Event.End)
                        {
                            status = p.Text ?? Ui.Tr("房间已关闭");
                            return;
                        }
                        if (p.Kind == Event.Review) ReceiveReview(p);
                        else lock (gate) Receive(p);
                        if (p.Kind == Event.Welcome) retry = 0;
                    }
                }
                catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or HttpRequestException or ObjectDisposedException)
                {
                    if (exit.IsCancellationRequested) return;
                    if (wrongIdentity) { status = Ui.Tr("房间证书不匹配，请向房主重新核对邀请"); return; }
                    // 一次性邀请只在握手成功后发送。进入提交阶段就不能自动重发申请。
                    if (token == null)
                    {
                        if (opened || retriedHandshake)
                        {
                            status = opened ? Ui.Tr("申请连接已中断，请向房主核实并获取新邀请")
                                : Ui.Tr("连接握手失败，请检查房间地址、端口和隧道");
                            return;
                        }
                        retriedHandshake = true;
                        status = Ui.Tr("连接未建立，正在重试");
                    }
                    else
                    {
                        if (retry++ >= 90) { status = Ui.Tr("重连超时，请重新加入房间"); return; }
                        Interlocked.Increment(ref reconnects);
                        status = Ui.Tr("已断线，正在重连，暂时只读");
                        state = JoinState.Reconnecting;
                    }
                }
                finally
                {
                    lock (gate)
                    {
                        held = default;
                        outgoing = null;
                        active = null;
                        fetching = null;
                        pointerQueued = false;
                        pointer = null;
                    }
                    queue.Writer.TryComplete();
                    await connection.CancelAsync();
                    if (writer != null)
                        try { await writer; } catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException) { }
                }
                await Task.Delay(token == null ? 300 : Math.Min(5000, 450 * retry), exit.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            status = ex is FormatException ? ex.Message : Ui.Tr("连接中止，房间协议或数据无效");
        }
        finally { state = JoinState.Ended; }
    }

    async Task WriteLoop(ClientWebSocket socket, ChannelReader<Packet> packets, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var pulse = CancellationTokenSource.CreateLinkedTokenSource(token);
                pulse.CancelAfter(1000);
                try
                {
                    if (!await packets.WaitToReadAsync(pulse.Token)) break;
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                while (packets.TryRead(out var packet))
                {
                    if (packet.Kind == Event.Presence)
                    {
                        lock (gate)
                        {
                            packet = packet with { Pointer = pointer };
                            pointerQueued = false;
                        }
                    }
                    await Transport.Send(socket, packet, token);
                }
                Guid renew = default;
                lock (gate)
                    if (held != default && DateTime.UtcNow - renewed >= TimeSpan.FromSeconds(5))
                    {
                        renew = held;
                        renewed = DateTime.UtcNow;
                    }
                if (renew != default) await Transport.Send(socket, new(Event.Renew) { Id = renew }, token);
            }
        }
        finally { socket.Abort(); }
    }

    static bool NameValid(string? s) => s is { Length: > 0 and <= 24 } && !s.Any(char.IsControl);

    static ChatLine[] CheckMessages(ChatLine[] chat)
    {
        if (chat.Length > 100 || chat.Any(m => m == null || !NameValid(m.Name) || m.Member == default ||
                m.Text == null || m.Text.Length > 320 || m.Text.Any(char.IsControl) ||
                m.Sent is < 0 or > 253402214400000 || m.Serial < 1 ||
                m.Review is { } r && (r.Id == default || r.Level is < 1 or > 7 || r.Count is < 0 or > 2000 ||
                    r.Revision < 0 || m.Link != null) ||
                m.Link is { } n && (n.Level is < 1 or > 7 || n.Lane is < 1 or > 8 || n.Id <= 0 ||
                    !double.IsFinite(n.Time) || Math.Abs(n.Time) > 86400000 ||
                    n.Raw is not { Length: > 0 and <= 44 } || !NameValid(n.Kind))))
            throw new FormatException(Ui.Tr("聊天消息或物件链接无效"));
        return chat;
    }

    void TakeLobby(Lobby next, bool manifest)
    {
        if (next.Members is not { Length: > 0 and <= 8 } || !next.Members.Any(m => m?.Id == member) ||
            next.Media is not { Length: <= 3 } || next.Locks is not { Length: <= 8 } ||
            next.Locks.Any(l => l == null || l.Level is < 0 or > 7 || l.Targets is not { Length: <= 4096 }) ||
            next.Members.Any(m => m == null || m.Id == default || !NameValid(m.Name) || !Enum.IsDefined(m.Role) ||
                m.Cursor is { } p && !p.Valid) || next.Members.Select(m => m.Id).Distinct().Count() != next.Members.Length)
            throw new FormatException(Ui.Tr("房间成员或素材数量异常"));
        if (manifest)
        {
            foreach (var asset in next.Media) (asset ?? throw new FormatException(Ui.Tr("无效的素材"))).Validate();
            if (next.Media.Select(m => m.Slot).Distinct().Count() != next.Media.Length)
                throw new FormatException(Ui.Tr("重复的素材槽位"));
        }
        else if (lobby != null)
            next = next with { Media = lobby.Media };
        lobby = next;
        if (Self is { Role: RoomRole.Viewer } || !next.Locks.Any(l => l.Member == member)) held = default;
    }

    void Complete(Receipt? result)
    {
        if (pending == default || result != null && result.Id != pending) return;
        if (result == null || !result.Ok)
            Notice(new(result?.Error ?? Ui.Tr("操作未确认，请核对房间内容并恢复草稿"), true, pending));
        else
            Notice(new(Ui.F($"已同步 r{result.Revision}"), false, pending));
        pending = default;
    }

    void Receive(Packet packet)
    {
        switch (packet.Kind)
        {
            case Event.Pending:
                status = Ui.Tr("等待房主批准");
                state = JoinState.Approval;
                break;
            case Event.Welcome:
                if (packet.Key is not { Length: 64 } || packet.Room == default || packet.Id == default || packet.Lobby == null ||
                    room != default && packet.Room != room)
                    throw new FormatException(Ui.Tr("房间身份已改变"));
                room = packet.Room;
                member = packet.Id;
                token = packet.Key;
                TakeLobby(packet.Lobby, true);
                lines = CheckMessages(packet.Messages ?? []);
                if (packet.Snapshot != null) LoadSnapshot(packet.Snapshot);
                else if (current != null && packet.Missed != null)
                {
                    try
                    {
                        var updated = packet.Missed.Aggregate(current, (s, change) => s.Apply(change));
                        if (packet.Digest != updated.Digest) throw new FormatException();
                        current = updated;
                    }
                    catch (FormatException) { Resync(); break; }
                }
                else throw new FormatException(Ui.Tr("缺少谱面快照"));
                Complete(packet.Receipt);
                status = Ui.Tr("已连接");
                state = JoinState.Online;
                break;
            case Event.Snapshot when packet.Snapshot != null:
                LoadSnapshot(packet.Snapshot);
                Complete(packet.Receipt);
                status = Ui.Tr("已连接");
                state = JoinState.Online;
                break;
            case Event.State when packet.Lobby != null:
                TakeLobby(packet.Lobby, packet.Revision == 1);
                break;
            case Event.Occupied:
                held = packet.Id;
                renewed = DateTime.UtcNow;
                break;
            case Event.Delta when packet.Change is { } change && current != null && Online:
                try
                {
                    current = current.Apply(change);
                    if (change.Member == member)
                        Notice(new("", false, change.Operation, change.Selection));
                }
                catch (FormatException) { Resync(); }
                break;
            case Event.Result when Online:
                Complete(packet.Receipt);
                break;
            case Event.Chat when packet.Messages is { Length: 1 } incoming:
                if (lines.Length == 0 || lines[^1].Serial < incoming[0].Serial)
                    lines = lines.Append(CheckMessages(incoming)[0]).TakeLast(100).ToArray();
                break;
            case Event.Error:
                if (fetching?.Id == packet.Id) fetching = null;
                if (packet.Id == held) held = default;
                if (packet.Id == pending) pending = default;
                Notice(new(packet.Text ?? Ui.Tr("操作被拒绝"), true, packet.Id));
                break;
        }
    }
    void Resync()
    {
        state = JoinState.Reconnecting;
        Interlocked.Increment(ref resyncs);
        status = Ui.Tr("正在重新核对谱面");
        if (outgoing?.Writer.TryWrite(new(Event.Snapshot) { Id = pending }) != true)
            throw new IOException(Ui.Tr("重同步失败"));
    }
    void LoadSnapshot(Sheet sheet)
    {
        sheet.Validate();
        current = sheet;
    }
}
