// 客户端控制连接按顺序发送。只从固定证书的同一入口获取房间快照、聊天与媒体。
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Channels;
namespace MaiEditor.Collaboration;

public sealed partial class RoomClient : IAsyncDisposable
{
    readonly object gate = new();
    readonly CancellationTokenSource exit = new();
    readonly ConcurrentQueue<RoomNotice> notices = new();
    readonly Uri endpoint;
    readonly HttpClient http;
    readonly Task worker;
    readonly string name;
    readonly RoomInvitation invite;
    Guid member, room, pending, held;
    DateTime renewed;
    string? token;
    Channel<Packet>? outgoing;
    ClientWebSocket? active;
    volatile JoinState state = JoinState.Connecting;
    volatile string status = Ui.Tr("正在连接");
    volatile Sheet? current;
    volatile Lobby? lobby;
    volatile ChatLine[] lines = [];
    volatile bool wrongIdentity;
    Pointer? pointer;
    bool pointerQueued;
    int reconnects, resyncs;
    public int Reconnects => Volatile.Read(ref reconnects);
    public int Resyncs => Volatile.Read(ref resyncs);
    public JoinState State => state;
    public string Status => status;
    public bool Online => state == JoinState.Online;
    public Guid Id { get { lock (gate) return member; } }
    public Guid Room { get { lock (gate) return room; } }
    public bool Busy { get { lock (gate) return pending != default; } }
    public Sheet? Current => current;
    public Lobby? Lobby => lobby;
    public IReadOnlyList<ChatLine> Messages => lines;
    public Participant? Self => lobby?.Members.FirstOrDefault(m => m.Id == Id);
    public bool CanWrite => Online && Self is { Role: not RoomRole.Viewer, Ready: true };
    public bool HasLease(Guid id) { lock (gate) return id != default && id == held; }
    public RoomNotice? TakeNotice() => notices.TryDequeue(out var notice) ? notice : null;
    public string Address => invite.Address;

    public RoomClient(RoomInvitation invite, string name)
    {
        this.invite = RoomInvitation.Parse(invite.CopyText());
        this.name = name.Trim();
        if (this.name.Length is < 1 or > 24 || this.name.Any(char.IsControl)) throw new FormatException(Ui.Tr("昵称应为 1 至 24 个字符"));
        endpoint = new Uri("wss://" + invite.Address + "/sync");
        var handler = new SocketsHttpHandler
        {
            UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(8), MaxResponseHeadersLength = 16,
            SslOptions =
            {
                RemoteCertificateValidationCallback = (_, cert, _, _) =>
                {
                    bool valid = cert is X509Certificate2 x && DateTime.UtcNow >= x.NotBefore.ToUniversalTime() &&
                        DateTime.UtcNow < x.NotAfter.ToUniversalTime() &&
                        x.GetCertHashString(HashAlgorithmName.SHA256) == this.invite.Fingerprint;
                    if (!valid) wrongIdentity = true;
                    return valid;
                }
            }
        };
        http = new HttpClient(handler) { BaseAddress = new Uri("https://" + invite.Address), Timeout = TimeSpan.FromSeconds(90) };
        worker = Task.Run(ConnectLoop);
    }

    void Notice(RoomNotice notice)
    {
        while (notices.Count > 128) notices.TryDequeue(out _);
        notices.Enqueue(notice);
    }

    void Queue(Packet packet)
    {
        if (!Online || outgoing == null || !outgoing.Writer.TryWrite(packet))
            throw new InvalidOperationException(Ui.Tr("当前只读，连接或同步尚未完成"));
    }

    public void Send(RoomEdit edit)
    {
        lock (gate)
        {
            if (!CanWrite) throw new InvalidOperationException(Ui.Tr("当前只读，请确认角色及音乐同步状态"));
            if (pending != default) throw new InvalidOperationException(Ui.Tr("上一步正在同步，请稍候"));
            if (edit.Id == default) throw new FormatException(Ui.Tr("操作编号无效"));
            Queue(new(Event.Submit) { Id = edit.Id, Edit = edit });
            pending = edit.Id;
            if (held == edit.Lease) held = default;
        }
    }
    public void Acquire(Reservation request)
    {
        lock (gate)
        {
            if (!CanWrite || Busy) throw new InvalidOperationException(Ui.Tr("当前无法申请编辑占用"));
            Queue(new(Event.Acquire) { Id = request.Id, Lock = request, Revision = lobby!.Music });
        }
    }
    public void Release(Guid id)
    {
        lock (gate)
        {
            if (id == default) return;
            if (held == id) held = default;
            if (Online) Queue(new(Event.Release) { Id = id });
        }
    }
    public void Move(Pointer? position)
    {
        lock (gate)
        {
            if (!Online) return;
            pointer = position;
            if (!pointerQueued) pointerQueued = outgoing?.Writer.TryWrite(new(Event.Presence)) == true;
        }
    }
    public void Say(string text, int level = 0, long note = 0)
    {
        if (text.Length > 320 || text.Any(char.IsControl) || note == 0 && string.IsNullOrWhiteSpace(text))
            throw new FormatException(Ui.Tr("消息为单行，最多 320 个字符"));
        lock (gate) Queue(new(Event.Chat) { Text = text, Level = level, Note = note });
    }
    public void ConfirmMusic(MediaInfo asset, string path)
    {
        if (asset.Slot != MediaSlot.Music || !asset.Matches(path))
            throw new FormatException(Ui.Tr("所选文件与房主的音乐内容不一致"));
        lock (gate)
        {
            if (lobby?.Media.Any(m => m.Id == asset.Id) != true)
                throw new FormatException(Ui.Tr("房间音乐已更换"));
            Queue(new(Event.Ready) { Revision = lobby.Music, Digest = asset.Hash });
        }
    }
    public async Task<string> Download(MediaInfo asset, MediaCache cache, Action<long>? progress = null, CancellationToken ct = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(exit.Token, ct);
        async Task<byte[]> Chunk(int index, CancellationToken cancel)
        {
            string auth;
            lock (gate)
            {
                if (!Online || token == null || lobby?.ReceiveMedia != true || !lobby.Media.Any(m => m.Id == asset.Id && m.Shared))
                    throw new IOException(Ui.Tr("素材授权已更改或连接中断"));
                auth = token;
            }
            int length = asset.SizeOf(index);
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/rooms/{Room:D}/assets/{asset.Id:D}/{index}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength != length)
                throw new IOException(Ui.Tr("素材已变更、暂不可用或没有下载权限"));
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var bytes = new byte[length];
            await stream.ReadExactlyAsync(bytes, timeout.Token);
            return bytes;
        }
        return await cache.ReceiveAsync(asset, Chunk, progress, stop.Token);
    }

    public void Reconnect()
    {
        lock (gate) active?.Abort();
    }

    Task? disposal;

    public ValueTask DisposeAsync()
    {
        lock (gate)
            return new(disposal ??= Disconnect());
    }

    async Task Disconnect()
    {
        if (Online) outgoing?.Writer.TryWrite(new(Event.Leave));
        await Task.Delay(50);
        await exit.CancelAsync();
        await worker;
        http.Dispose();
        exit.Dispose();
    }
}
