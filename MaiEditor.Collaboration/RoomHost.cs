// 房主进程中的单房间服务。管理操作仅由本机界面调用，所有远端请求重新核验身份。
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
namespace MaiEditor.Collaboration;

public sealed partial class RoomHost : IAsyncDisposable
{
    sealed class Peer(string name, RoomRole role)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; } = name;
        public RoomRole Role = role;
        public string Key { get; } = Transport.Secret();
        public bool Ready;
        public Pointer? Cursor;
        public DateTime Last;
        public Connection? Link;
        public readonly Queue<DateTime> ChatTimes = [];
        public DateTime SharedAt, FetchedAt;
        public readonly SemaphoreSlim Download = new(1, 1);
        public readonly CancellationTokenSource Removed = new();
        public Participant Display => new(Id, Name, Role, Ready, Cursor);
    }

    sealed class Connection(WebSocket socket)
    {
        public readonly Channel<Packet> Queue = Channel.CreateBounded<Packet>(64);
        public void Send(Packet message)
        {
            if (!Queue.Writer.TryWrite(message)) socket.Abort();
        }
        public async Task Run(CancellationToken token)
        {
            try
            {
                await foreach (var message in Queue.Reader.ReadAllAsync(token))
                {
                    await Transport.Send(socket, message, token);
                    if (message.Kind == Event.End)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "end", token);
                        break;
                    }
                }
            }
            finally { socket.Abort(); }
        }
    }

    readonly object gate = new();
    readonly Dictionary<string, (DateTime Until, RoomRole Role)> invitations = [];
    readonly Dictionary<Guid, (JoinRequest Request, TaskCompletionSource<bool> Decision)> waiting = [];
    readonly Dictionary<Guid, Peer> members = [];
    readonly List<ChatLine> messages = [];
    readonly RoomBoard board;
    readonly X509Certificate2 certificate = Transport.Certificate();
    readonly string hostKey = Transport.Secret();
    readonly CancellationTokenSource shutdown = new();
    readonly WebApplication app;
    readonly Task beacon;
    bool hostUsed, closing, dirty;
    long serial;
    long saved = -1;
    MediaBundle media;
    public Guid RoomId { get; } = Guid.NewGuid();
    public string Fingerprint => certificate.GetCertHashString(HashAlgorithmName.SHA256);
    public string Address { get; private set; } = "";
    public int Port { get; private set; }
    public Sheet Current { get { lock (gate) return board.Current; } }
    public JoinRequest[] Pending { get { lock (gate) return waiting.Values.Select(w => w.Request).ToArray(); } }
    public Participant[] People { get { lock (gate) return members.Values.Select(p => p.Display).ToArray(); } }
    public int KilobytesPerSecond { get; set; } = 4096;
    public bool ViewersReceive { get; private set; }

    RoomHost(RoomBoard board, MediaBundle media, IPAddress ip, int port)
    {
        this.board = board;
        this.media = media;
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ApplicationName = typeof(RoomHost).Assembly.GetName().Name });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxConcurrentConnections = 48;
            options.Limits.MaxConcurrentUpgradedConnections = 20;
            options.Limits.MaxRequestBodySize = 0;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            void Listen(IPAddress address) => options.Listen(address, port, endpoint =>
            {
                endpoint.Protocols = HttpProtocols.Http1;
                endpoint.UseHttps(certificate);
            });
            Listen(IPAddress.Loopback);
            if (!IPAddress.IsLoopback(ip)) Listen(ip);
        });
        app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(5), KeepAliveTimeout = TimeSpan.FromSeconds(15) });
        app.MapGet("/sync", HandleSocket);
        app.MapGet("/rooms/{room:guid}/assets/{id:guid}/{block:int}", Serve);
        beacon = Pulse();
    }

    public static async Task<RoomHost> StartAsync(RoomBoard board, MediaBundle media, IPAddress ip, int port,
        CancellationToken cancellation = default)
    {
        if (port is < 0 or > 65535 || (ip.Equals(IPAddress.Loopback) ? false :
            port == 0 || !RoomInvitation.Interfaces().Contains(ip)))
            throw new FormatException(Ui.Tr("请选择当前可用的网卡和有效端口"));
        var room = new RoomHost(board, media, ip, port);
        try
        {
            await room.app.StartAsync(cancellation);
            room.Port = port == 0 ? new Uri(room.app.Urls.Single()).Port : port;
            room.Address = $"{ip}:{room.Port}";
            return room;
        }
        catch
        {
            await room.DisposeAsync();
            throw;
        }
    }

    public RoomClient Local(string name) => new(new($"127.0.0.1:{Port}", Fingerprint, hostKey), name);
    public RoomInvitation Invite(RoomRole role, string? address = null)
    {
        lock (gate)
        {
            if (closing || role is not (RoomRole.Editor or RoomRole.Viewer)) throw new FormatException(Ui.Tr("无法生成邀请"));
            if (invitations.Count >= 32) invitations.Remove(invitations.Keys.First());
            string ticket = Transport.Secret();
            invitations[ticket] = (DateTime.UtcNow.AddMinutes(10), role);
            return new(RoomInvitation.CheckAddress(address ?? Address), Fingerprint, ticket);
        }
    }
    public void CancelInvites()
    {
        lock (gate)
        {
            invitations.Clear();
            foreach (var pending in waiting.Values) pending.Decision.TrySetResult(false);
        }
    }
    public void Approve(Guid id, bool allow)
    {
        lock (gate)
            if (waiting.TryGetValue(id, out var request)) request.Decision.TrySetResult(allow);
    }
    public void Moderate(Guid id, RoomRole? role)
    {
        lock (gate)
        {
            if (!members.TryGetValue(id, out var peer) || peer.Role == RoomRole.Host ||
                role is not (RoomRole.Editor or RoomRole.Viewer or null)) return;
            board.Release(id);
            if (role == null)
            {
                peer.Removed.Cancel();
                members.Remove(id);
                board.Forget(id);
                peer.Link?.Send(new(Event.End) { Text = Ui.Tr("房主已移除你") });
            }
            else peer.Role = role.Value;
            dirty = grantsChanged = true;
        }
    }
    public void AllowViewers(bool allow)
    {
        lock (gate) { ViewersReceive = allow; dirty = grantsChanged = true; }
    }
    public void MarkSaved(long version)
    {
        lock (gate)
        {
            if (version < 0 || version > board.Current.Revision) throw new FormatException(Ui.Tr("未知保存版本"));
            saved = version;
            dirty = true;
        }
    }

    public void ReplaceMedia(MediaBundle next)
    {
        lock (gate)
        {
            if (closing) throw new InvalidOperationException(Ui.Tr("房间已关闭"));
            string? oldMusic = Music?.Hash;
            var nextMusic = next.Items.FirstOrDefault(m => m.Slot == MediaSlot.Music);
            if (oldMusic != nextMusic?.Hash)
            {
                board.ReplaceMusic();
                foreach (var p in members.Values)
                    p.Ready = p.Role == RoomRole.Host || nextMusic == null;
            }
            var prior = media;
            media = next;
            if (prior != next) prior.Dispose();
            SendLobby(true);
        }
    }

    MediaInfo? Music => media.Items.FirstOrDefault(a => a.Slot == MediaSlot.Music);
    bool MayDownload(Peer peer) => peer.Role != RoomRole.Viewer || ViewersReceive;
    Lobby Status(Peer peer, bool includeMedia)
    {
        bool allowed = MayDownload(peer);
        var items = !includeMedia ? [] : media.Items
            .Where(a => a.Slot == MediaSlot.Music || allowed && a.Shared)
            .Select(a => allowed ? a : a with { Shared = false }).ToArray();
        return new(members.Values.Where(p => p.Link != null).Select(p => p.Display).ToArray(),
            board.Occupied(), saved, board.Music, items, allowed);
    }
    void Broadcast(Packet packet)
    {
        foreach (var peer in members.Values) peer.Link?.Send(packet);
    }
    bool grantsChanged;
    void SendLobby(bool includeMedia = false)
    {
        foreach (var peer in members.Values)
            peer.Link?.Send(new(Event.State) { Lobby = Status(peer, includeMedia || grantsChanged), Revision = includeMedia || grantsChanged ? 1 : 0 });
        dirty = grantsChanged = false;
    }

    async Task Pulse()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            int ticks = 0;
            while (await timer.WaitForNextTickAsync(shutdown.Token))
                lock (gate)
                {
                    if (++ticks % 10 == 0)
                    {
                        board.Expire();
                        foreach (var id in members.Where(p => p.Value.Link == null && p.Value.Role != RoomRole.Host &&
                                     p.Value.Last.AddMinutes(10) < DateTime.UtcNow).Select(p => p.Key).ToArray())
                            Moderate(id, null);
                        dirty = true;
                    }
                    if (dirty) SendLobby();
                }
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (closing) return;
            closing = true;
            CancelInvites();
            foreach (var peer in members.Values) peer.Removed.Cancel();
            Broadcast(new(Event.End) { Text = Ui.Tr("房主已关闭房间") });
        }
        await Task.Delay(80);
        await shutdown.CancelAsync();
        await beacon;
        try { await app.StopAsync(TimeSpan.FromSeconds(2)); }
        finally
        {
            await app.DisposeAsync();
            media.Dispose();
            certificate.Dispose();
            shutdown.Dispose();
        }
    }
}
