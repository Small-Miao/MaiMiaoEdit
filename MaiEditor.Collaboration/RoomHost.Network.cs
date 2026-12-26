// 房间入口、成员审批、消息校验和只读素材响应。
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
namespace MaiEditor.Collaboration;

public sealed partial class RoomHost
{
    async Task<Peer> Admit(Packet hello, WebSocket socket, bool local, CancellationToken token)
    {
        if (hello.Kind != Event.Hello || hello.Key is not { Length: 64 } || hello.Text is not { Length: > 0 and <= 24 } ||
            hello.Text.Any(char.IsControl) || string.IsNullOrWhiteSpace(hello.Text))
            throw new FormatException(Ui.Tr("邀请或昵称格式错误"));
        string name = hello.Text.Trim();
        JoinRequest request;
        TaskCompletionSource<bool> decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (closing) throw new FormatException(Ui.Tr("房间已关闭"));
            if (hello.Room != default)
            {
                var existing = members.Values.FirstOrDefault(m => m.Key == hello.Key);
                if (hello.Room != RoomId || existing == null) throw new FormatException(Ui.Tr("重连凭据已失效，请重新申请邀请"));
                return existing;
            }
            if (local && !hostUsed && hello.Key == hostKey)
            {
                hostUsed = true;
                return new(name, RoomRole.Host) { Ready = true };
            }
            if (!invitations.Remove(hello.Key, out var invite) || invite.Until <= DateTime.UtcNow)
                throw new FormatException(Ui.Tr("邀请已过期或已使用"));
            if (members.Count + waiting.Count >= 8) throw new FormatException(Ui.Tr("房间已满"));
            if (members.Values.Any(m => m.Name == name) || waiting.Values.Any(w => w.Request.Name == name))
                throw new FormatException(Ui.Tr("该昵称已使用"));
            request = new(Guid.NewGuid(), name, invite.Role);
            waiting.Add(request.Id, (request, decision));
        }
        try
        {
            await Transport.Send(socket, new(Event.Pending), token);
            if (!await decision.Task.WaitAsync(TimeSpan.FromSeconds(90), token))
                throw new FormatException(Ui.Tr("房主未同意加入"));
            lock (gate) return new(name, request.Role) { Ready = Music == null };
        }
        catch (TimeoutException) { throw new FormatException(Ui.Tr("等待房主确认超时")); }
        finally { lock (gate) waiting.Remove(request.Id); }
    }

    async Task HandleSocket(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest || context.Request.Headers.ContainsKey("Origin") ||
            context.Request.QueryString.HasValue)
        {
            context.Response.StatusCode = 400;
            return;
        }
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, shutdown.Token);
        var token = stop.Token;
        var link = new Connection(socket);
        Peer? peer = null;
        Task? sending = null;
        try
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                var hello = await Transport.Receive(socket, 4096, timeout.Token);
                peer = await Admit(hello, socket, context.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip), token);
                lock (gate)
                {
                    if (closing || peer.Removed.IsCancellationRequested || members.Count >= 8 && !members.ContainsKey(peer.Id))
                        throw new FormatException(Ui.Tr("房间已关闭或已满"));
                    members[peer.Id] = peer;
                    peer.Link?.Send(new(Event.End) { Text = Ui.Tr("已重新连接") });
                    peer.Link = link;
                    board.Release(peer.Id);
                    var current = board.Current;
                    var missed = hello.Room != default && hello.Revision >= 0 ? board.Since(hello.Revision) : null;
                    if (missed != null && (missed.Length > 32 ||
                        missed.Sum(d => (long)d.Text.Text.Length + d.Maps.Sum(m => (long)m.Keys.Length * 24)) > 384000 ||
                        missed.Length == 0 && current.Digest != hello.Digest))
                        missed = null;
                    link.Send(new(Event.Welcome)
                    {
                        Id = peer.Id, Key = peer.Key, Room = RoomId, Lobby = Status(peer, true),
                        Snapshot = missed == null ? current : null, Missed = missed, Digest = current.Digest,
                        Messages = messages.ToArray(), Receipt = board.Result(peer.Id, hello.Id)
                    });
                    dirty = true;
                }
            }
            catch (Exception e) when (e is FormatException or JsonException)
            {
                await Transport.Send(socket, new(Event.End) { Text = e is FormatException ? e.Message : Ui.Tr("协议不兼容") }, token);
                return;
            }

            sending = link.Run(token);
            DateTime window = DateTime.UtcNow;
            int count = 0;
            while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var request = await Transport.Receive(socket, peer.Role == RoomRole.Viewer ? 8192 : 5 * 1024 * 1024, token);
                if ((DateTime.UtcNow - window).TotalSeconds >= 1) { window = DateTime.UtcNow; count = 0; }
                if (++count > 48) break;
                if (request.Kind == Event.ShareReview)
                {
                    // 谱面解析可能耗时。先检查邀请持有者的权限，校验后在锁内再次核实连接和版本。
                    try
                    {
                        lock (gate)
                        {
                            if (closing || peer.Link != link || !members.ContainsKey(peer.Id)) return;
                            CheckShare(peer, request);
                            if ((DateTime.UtcNow - peer.SharedAt).TotalSeconds < 5) throw new FormatException(Ui.Tr("请稍后再分享审阅"));
                            peer.SharedAt = DateTime.UtcNow;
                        }
                        ReviewTransfer.Validate(request.Review!);
                    }
                    catch (FormatException ex)
                    {
                        link.Send(new(Event.Error) { Text = ex.Message, Id = request.Id });
                        continue;
                    }
                }
                lock (gate)
                {
                    if (closing || peer.Link != link || !members.ContainsKey(peer.Id)) return;
                    if (request.Kind == Event.Leave)
                    {
                        if (peer.Role != RoomRole.Host) Moderate(peer.Id, null);
                        break;
                    }
                    try { Handle(peer, request); }
                    catch (FormatException ex) { link.Send(new(Event.Error) { Text = ex.Message, Id = request.Id }); }
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or JsonException or WebSocketException or FormatException) { }
        finally
        {
            lock (gate)
                if (peer != null && peer.Link == link)
                {
                    board.Release(peer.Id);
                    peer.Link = null;
                    peer.Cursor = null;
                    peer.Last = DateTime.UtcNow;
                    dirty = true;
                }
            link.Queue.Writer.TryComplete();
            await stop.CancelAsync();
            if (sending != null)
                try { await sending; } catch (Exception ex) when (ex is OperationCanceledException or IOException or WebSocketException) { }
        }
    }

    void Handle(Peer peer, Packet request)
    {
        var link = peer.Link!;
        switch (request.Kind)
        {
            case Event.Snapshot:
                link.Send(new(Event.Snapshot) { Snapshot = board.Current, Receipt = board.Result(peer.Id, request.Id) });
                return;
            case Event.Presence when request.Pointer is { } p:
                if (!p.Valid) throw new FormatException(Ui.Tr("无效的光标"));
                peer.Cursor = p;
                break;
            case Event.Presence:
                peer.Cursor = null;
                break;
            case Event.Ready:
                peer.Ready = Music == null || request.Revision == board.Music && request.Digest == Music.Hash;
                if (!peer.Ready) throw new FormatException(Ui.Tr("音乐与房主不一致"));
                break;
            case Event.Release:
                board.Release(peer.Id, request.Id);
                break;
            case Event.Renew:
                if (!board.Renew(peer.Id, request.Id)) throw new FormatException(Ui.Tr("占用已过期，请重新选择"));
                break;
            case Event.Acquire when request.Lock is { } hold && hold.Id == request.Id:
                if (!peer.Ready || request.Revision != board.Music) throw new FormatException(Ui.Tr("请先同步音乐"));
                board.Acquire(peer.Id, peer.Role, hold);
                link.Send(new(Event.Occupied) { Id = hold.Id });
                break;
            case Event.Submit when request.Edit is { } edit && request.Id == edit.Id:
                if (!peer.Ready) throw new FormatException(Ui.Tr("请先同步音乐"));
                var submission = board.Submit(peer.Id, peer.Role, edit);
                if (submission.Change is { } update)
                    Broadcast(new(Event.Delta) { Change = update });
                link.Send(new(Event.Result) { Receipt = submission.Result });
                break;
            case Event.ShareReview:
                ShareReview(peer, request);
                return;
            case Event.FetchReview:
                FetchReview(peer, request.Id);
                return;
            case Event.Chat:
                Chat(peer, request);
                return;
            default: throw new FormatException(Ui.Tr("未知的房间命令"));
        }
        dirty = true;
    }

    void Chat(Peer peer, Packet packet, ReviewLink? review = null)
    {
        DateTime now = DateTime.UtcNow;
        while (peer.ChatTimes.TryPeek(out var t) && (now - t).TotalSeconds > 5)
            peer.ChatTimes.Dequeue();
        if (peer.ChatTimes.Count >= 6) throw new FormatException(Ui.Tr("发送频率过高，请稍后再试"));
        string text = (packet.Text ?? "").Trim();
        if (text.Length > 320 || text.Any(char.IsControl) || text.Length == 0 && packet.Note == 0 && review == null)
            throw new FormatException(Ui.Tr("聊天请使用 1 至 320 个字符的单行消息"));
        peer.ChatTimes.Enqueue(now);
        var note = packet.Note == 0 ? null : board.Link(packet.Level, packet.Note);
        var line = new ChatLine(++serial, peer.Id, peer.Name, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), text, note, review);
        messages.Add(line);
        if (messages.Count > 100)
        {
            if (messages[0].Review is { } expired) reviews.Remove(expired.Id);
            messages.RemoveAt(0);
        }
        Broadcast(new(Event.Chat) { Messages = [line] });
    }
}
