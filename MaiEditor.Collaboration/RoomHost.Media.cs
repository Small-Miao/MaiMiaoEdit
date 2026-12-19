// 一个成员同时只取一块，按小块轮流写出并复核权限，避免视频挤占编辑消息。
using Microsoft.AspNetCore.Http;
namespace MaiEditor.Collaboration;

public sealed partial class RoomHost
{
    readonly SemaphoreSlim bandwidth = new(1, 1);

    async Task Serve(HttpContext context, Guid room, Guid id, int block)
    {
        Peer? peer;
        MediaBundle source;
        string header = context.Request.Headers.Authorization.ToString();
        lock (gate)
        {
            peer = header.StartsWith("Bearer ", StringComparison.Ordinal) ?
                members.Values.FirstOrDefault(p => p.Key == header[7..]) : null;
            if (room != RoomId || closing || peer?.Link == null || !MayDownload(peer) ||
                context.Request.QueryString.HasValue || context.Request.Headers.ContainsKey("Origin") ||
                !media.Items.Any(a => a.Id == id && a.Shared && block >= 0 && block < a.Blocks.Length))
            {
                context.Response.StatusCode = 403;
                return;
            }
            source = media;
        }
        if (!peer.Download.Wait(0)) { context.Response.StatusCode = 429; return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, peer.Removed.Token, shutdown.Token);
        var token = stop.Token;
        try
        {
            byte[] bytes = source.Chunk(id, block);
            context.Response.ContentType = "application/octet-stream";
            context.Response.ContentLength = bytes.Length;
            context.Response.Headers.CacheControl = "no-store";
            for (int pos = 0; pos < bytes.Length; pos += 32768)
            {
                int count = Math.Min(32768, bytes.Length - pos);
                lock (gate)
                    if (peer.Link == null || !MayDownload(peer) || closing || media != source)
                    {
                        context.Abort();
                        return;
                    }
                await bandwidth.WaitAsync(token);
                try
                {
                    int rate = Math.Clamp(KilobytesPerSecond, 128, 65536);
                    await Task.Delay(TimeSpan.FromMilliseconds(count * 1000d / 1024 / rate), token);
                }
                finally { bandwidth.Release(); }
                // 限速排队期间，审批、连接或素材都可能改变。临近发送时再次核验。
                lock (gate)
                    if (peer.Link == null || !MayDownload(peer) || closing || media != source)
                    {
                        context.Abort();
                        return;
                    }
                await context.Response.Body.WriteAsync(bytes.AsMemory(pos, count), token);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or FormatException)
        {
            context.Abort();
        }
        finally { peer.Download.Release(); }
    }
}
