// 审阅分享为房间内的临时只读快照。聊天广播中只有引用，点击后才向当前连接单独回传。
using System.Text.Json;

namespace MaiEditor.Collaboration;

public sealed record ReceivedReview(ReviewLink Link, ReviewData Data);

static class ReviewTransfer
{
    public static void Validate(ReviewData data)
    {
        if (JsonSerializer.SerializeToUtf8Bytes(data, Wire.Json).Length > 4 * 1024 * 1024)
            throw new FormatException(Ui.Tr("房间内分享上限为 4 MiB，请另存审阅包发送"));
        data.Validate(room: true);
    }
}

public sealed partial class RoomHost
{
    readonly Dictionary<Guid, ReceivedReview> reviews = [];

    void CheckShare(Peer peer, Packet packet)
    {
        if (peer.Role is not (RoomRole.Host or RoomRole.Editor) || !peer.Ready)
            throw new FormatException(Ui.Tr("仅已就绪的编辑者可以分享审阅"));
        if (packet.Review == null || packet.Revision != board.Current.Revision || packet.Review.After != board.Current.Source)
            throw new FormatException(Ui.Tr("共享谱面已改变，请重新核对差异后分享"));
    }

    void ShareReview(Peer peer, Packet packet)
    {
        CheckShare(peer, packet);
        var data = packet.Review!;
        var link = new ReviewLink(Guid.NewGuid(), board.Current.Revision, data.Level, data.Marks.Length);
        Chat(peer, new(Event.Chat), link);
        while (reviews.Count >= 3)
        {
            var oldest = messages.FirstOrDefault(m => m.Review != null && reviews.ContainsKey(m.Review.Id));
            if (oldest?.Review == null) { reviews.Clear(); break; }
            reviews.Remove(oldest.Review.Id);
        }
        reviews[link.Id] = new(link, data);
    }

    void FetchReview(Peer peer, Guid id)
    {
        if (!reviews.TryGetValue(id, out var snapshot)) throw new FormatException(Ui.Tr("这份审阅已过期，请对方重新分享"));
        if ((DateTime.UtcNow - peer.FetchedAt).TotalSeconds < 2) throw new FormatException(Ui.Tr("已请求审阅，请稍后再试"));
        peer.FetchedAt = DateTime.UtcNow;
        peer.Link!.Send(new(Event.Review) { Review = snapshot.Data, Id = id, Revision = snapshot.Link.Revision });
    }
}

public sealed partial class RoomClient
{
    ReviewLink? fetching;
    ReceivedReview? received;
    public bool HasReview { get { lock (gate) return received != null; } }

    public void ShareReview(ReviewData data)
    {
        if (!CanWrite) throw new InvalidOperationException(Ui.Tr("仅已就绪的编辑者可以分享审阅"));
        if (Current?.Source != data.After) throw new FormatException(Ui.Tr("请先同步房间谱面"));
        ReviewTransfer.Validate(data);
        lock (gate)
        {
            if (!CanWrite || pending != default || current?.Source != data.After) throw new InvalidOperationException(Ui.Tr("请先同步房间谱面"));
            Queue(new(Event.ShareReview) { Review = data, Revision = current.Revision });
        }
    }

    public void FetchReview(ReviewLink link)
    {
        lock (gate)
        {
            if (!lines.Any(m => m.Review == link)) throw new FormatException(Ui.Tr("找不到本房间的审阅引用"));
            if (fetching != null || received != null) throw new InvalidOperationException(Ui.Tr("正在接收审阅，请稍候"));
            Queue(new(Event.FetchReview) { Id = link.Id });
            fetching = link;
        }
    }

    void ReceiveReview(Packet packet)
    {
        ReviewLink expected;
        lock (gate)
        {
            if (fetching == null || fetching.Id != packet.Id) return;
            expected = fetching;
        }
        if (packet.Review is not { } data || expected.Revision != packet.Revision || expected.Level != data.Level ||
            data.Marks?.Length != expected.Count)
            throw new FormatException(Ui.Tr("审阅内容与聊天引用不符"));
        ReviewTransfer.Validate(data);
        lock (gate)
        {
            fetching = null;
            received = new(expected, data);
        }
    }

    public ReceivedReview? TakeReview()
    {
        lock (gate)
        {
            var item = received;
            received = null;
            return item;
        }
    }
}
