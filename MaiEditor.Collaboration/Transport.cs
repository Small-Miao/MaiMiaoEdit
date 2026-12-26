// 连接协议只接受明确的主机与端口。所有网络流量都固定到成员核对过的房间证书。
using System.Buffers;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
namespace MaiEditor.Collaboration;

public sealed record RoomInvitation(string Address, string Fingerprint, string Ticket)
{
    public static RoomInvitation Parse(string code)
    {
        string[] fields = code.Trim().Split('|');
        if (fields.Length != 4 || fields[0] != "MAI1" ||
            fields[2].Length != 64 || !fields[2].All(char.IsAsciiHexDigit) ||
            fields[3].Length != 64 || !fields[3].All(char.IsAsciiHexDigit))
            throw new FormatException(Ui.Tr("请粘贴房主复制的完整邀请"));
        return new(CheckAddress(fields[1]), fields[2].ToUpperInvariant(), fields[3]);
    }

    public static string CheckAddress(string address)
    {
        var text = address.Trim();
        if (text.Length > 300 || text.Any(c => char.IsWhiteSpace(c) || "/\\@?#%".Contains(c)) ||
            text.LastIndexOf(':') is not > 0 || !int.TryParse(text[(text.LastIndexOf(':') + 1)..], out int port) ||
            port is < 1 or > 65535 || !Uri.TryCreate("https://" + text, UriKind.Absolute, out var uri) ||
            uri.Port != port || uri.HostNameType is not (UriHostNameType.IPv4 or UriHostNameType.IPv6 or UriHostNameType.Dns))
            throw new FormatException(Ui.Tr("请输入主机名或 IP 和端口，例如 192.168.1.20:39210"));
        return text;
    }

    public static IPAddress[] Interfaces() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Select(i => i.Address)
        .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
        .Distinct().ToArray();

    public string CopyText() => $"MAI1|{CheckAddress(Address)}|{Fingerprint}|{Ticket}";
    public override string ToString() => Address;
}

public record Lobby(Participant[] Members, Occupancy[] Locks, long Saved, long Music, MediaInfo[] Media, bool ReceiveMedia);
public record RoomNotice(string Text, bool Failure = false, Guid Operation = default, long[]? Selection = null);
public record JoinRequest(Guid Id, string Name, RoomRole Role);
public enum JoinState { Connecting, Approval, Online, Reconnecting, Ended }
internal enum Event
{
    Hello, Pending, Welcome, State, Submit, Delta, Result, Acquire, Release, Renew, Occupied, Presence, Ready,
    Chat, Error, End, Snapshot, Leave, ShareReview, FetchReview, Review
}

internal sealed record Packet(Event Kind)
{
    public int Version { get; init; } = Wire.Version;
    public Guid Id { get; init; }
    public Guid Room { get; init; }
    public long Revision { get; init; }
    public int Level { get; init; }
    public long Note { get; init; }
    public string? Text { get; init; }
    public string? Key { get; init; }
    public string? Digest { get; init; }
    public Sheet? Snapshot { get; init; }
    public Lobby? Lobby { get; init; }
    public ChangeSet? Change { get; init; }
    public ChangeSet[]? Missed { get; init; }
    public Receipt? Receipt { get; init; }
    public RoomEdit? Edit { get; init; }
    public Reservation? Lock { get; init; }
    public Pointer? Pointer { get; init; }
    public ChatLine[]? Messages { get; init; }
    public ReviewData? Review { get; init; }
    public override string ToString() => Kind.ToString();
}

internal static class Transport
{
    public static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static X509Certificate2 Certificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=MaiEditor Room", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(7));
        // Windows 的 Schannel 需要系统托管的密钥句柄。使用默认临时容器，随证书释放。
        var pfx = generated.Export(X509ContentType.Pfx);
        try
        {
            return X509CertificateLoader.LoadPkcs12(pfx, null, OperatingSystem.IsWindows()
                ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    public static async Task Send(WebSocket socket, Packet packet, CancellationToken token)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(packet, Wire.Json);
        if (payload.Length > 12 * 1024 * 1024) throw new FormatException(Ui.Tr("房间消息超过上限"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
    }

    public static async Task<Packet> Receive(WebSocket socket, int limit, CancellationToken token)
    {
        // 指针、聊天与常规增量通常都在一个帧内，直接解析，避免每次位置更新都分配大数组。
        var chunk = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            MemoryStream? stream = null;
            while (true)
            {
                var part = await socket.ReceiveAsync(chunk.AsMemory(0, 8192), token);
                if (part.MessageType == WebSocketMessageType.Close) throw new EndOfStreamException();
                if (part.MessageType != WebSocketMessageType.Text || (stream?.Length ?? 0) + part.Count > limit)
                    throw new FormatException(Ui.Tr("不允许的消息类型或大小"));
                if (stream == null && part.EndOfMessage) return Parse(chunk.AsSpan(0, part.Count));
                stream ??= new MemoryStream();
                stream.Write(chunk, 0, part.Count);
                if (part.EndOfMessage) return Parse(stream.GetBuffer().AsSpan(0, (int)stream.Length));
            }
        }
        finally { ArrayPool<byte>.Shared.Return(chunk, clearArray: true); }

        static Packet Parse(ReadOnlySpan<byte> bytes)
        {
            var message = JsonSerializer.Deserialize<Packet>(bytes, Wire.Json);
            if (message == null || message.Version != Wire.Version || !Enum.IsDefined(message.Kind))
                throw new FormatException(Ui.Tr("房间版本不兼容，请使用相同版本的 MaiEditor"));
            return message;
        }
    }
}
