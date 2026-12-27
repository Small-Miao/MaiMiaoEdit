// 网络回归只监听本机回环。第二个端口用于模拟用户自配的同机 TCP 映射。
using MaiEditor;
using MaiEditor.Collaboration;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using System.Diagnostics;

internal static class RoomNetworkTests
{
    internal sealed class Forward : IAsyncDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource off = new();
        readonly Task loop;
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        readonly int latency;
        readonly bool dropFirst;
        int attempts;
        public int Attempts => Volatile.Read(ref attempts);
        readonly HashSet<TcpClient> active = [];
        bool paused;

        public void Pause(bool stop)
        {
            lock (active)
            {
                paused = stop;
                if (stop)
                    foreach (var client in active.ToArray()) client.Dispose();
            }
        }
        public Forward(int port, int latency = 0, bool dropFirst = false)
        {
            this.latency = latency;
            this.dropFirst = dropFirst;
            listener.Start();
            loop = Run(port);
        }
        async Task Run(int port)
        {
            try
            {
                while (!off.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(off.Token);
                    lock (active)
                    {
                        int n = Interlocked.Increment(ref attempts);
                        if (paused || dropFirst && n == 1) { client.Dispose(); continue; }
                        active.Add(client);
                    }
                    _ = Copy(client, port, off.Token);
                }
            }
            catch (OperationCanceledException) { }
        }
        async Task Pipe(NetworkStream from, NetworkStream to, CancellationToken token)
        {
            if (latency == 0) { await from.CopyToAsync(to, token); return; }
            // 单程延迟从每一段数据到达时计时，允许多段同时在途。
            var pipe = Channel.CreateBounded<(byte[] Bytes, long Tick)>(32);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            async Task Read()
            {
                byte[] buffer = new byte[65536];
                try
                {
                    int n;
                    while ((n = await from.ReadAsync(buffer, cancel.Token)) != 0)
                        await pipe.Writer.WriteAsync((buffer[..n], Stopwatch.GetTimestamp()), cancel.Token);
                }
                finally { pipe.Writer.TryComplete(); }
            }
            var reading = Read();
            try
            {
                await foreach (var part in pipe.Reader.ReadAllAsync(token))
                {
                    double remaining = latency - Stopwatch.GetElapsedTime(part.Tick).TotalMilliseconds;
                    if (remaining > 0) await Task.Delay(TimeSpan.FromMilliseconds(remaining), token);
                    await to.WriteAsync(part.Bytes, token);
                }
            }
            finally { await cancel.CancelAsync(); await reading; }
        }
        async Task Copy(TcpClient client, int port, CancellationToken token)
        {
            using var host = new TcpClient();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            using (client)
            try
            {
                await host.ConnectAsync(IPAddress.Loopback, port, token);
                client.NoDelay = host.NoDelay = true;
                var a = client.GetStream();
                var b = host.GetStream();
                var up = Pipe(a, b, stop.Token);
                var down = Pipe(b, a, stop.Token);
                await Task.WhenAny(up, down);
                await stop.CancelAsync();
                await Task.WhenAll(up, down);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ObjectDisposedException) { }
            finally { lock (active) active.Remove(client); }
        }
        public async ValueTask DisposeAsync()
        {
            await off.CancelAsync();
            await loop;
            listener.Stop();
            off.Dispose();
        }
    }

    internal static async Task Until(Func<bool> ok, string label, params RoomClient[] clients)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!ok())
        {
            if (timeout.IsCancellationRequested || clients.Any(c => c.State == JoinState.Ended))
            {
                // 断开可能恰好发生在两次读取之间，结束本身也可能是等待条件。
                if (ok()) return;
                throw new Exception($"{label}  " + string.Join(" / ", clients.Select(c => $"{c.State} {c.Status} {c.TakeNotice()}")));
            }
            await Task.Delay(20);
        }
    }

    static async Task SharedSlides(Action<bool, string> check)
    {
        var board = new RoomBoard(Document.Set(Document.Empty, "inote_5", "(120){16},,E"));
        await using var host = await RoomHost.StartAsync(board, MediaBundle.Prepare([]), IPAddress.Loopback, 0);
        await using var a = host.Local("Alice");
        await using var b = new RoomClient(host.Invite(RoomRole.Editor), "Bob");
        await Until(() => host.Pending.Length == 1, "Editor approval", a, b);
        host.Approve(host.Pending.Single().Id, true);
        await Until(() => a.CanWrite && b.CanWrite, "Editors ready", a, b);

        async Task Sync(long revision)
        {
            await Until(() => !a.Busy && !b.Busy && a.Current?.Revision == revision && b.Current?.Revision == revision,
                $"Shared slides r{revision}", a, b);
            check(a.Current!.Digest == host.Current.Digest && b.Current!.Digest == host.Current.Digest &&
                a.Current.Map(5).Keys.SequenceEqual(b.Current.Map(5).Keys), $"Editors agree at r{revision}");
        }
        NoteKey Key(string raw, double time = 0)
        {
            var notes = new Document(host.Current.Source).Read().Notes.SelectMany(Edits.VisualNotes);
            return notes.Zip(host.Current.Map(5).Keys).Single(p => p.First.Raw == raw && p.First.Time == time).Second;
        }
        RoomEdit Change(NoteKey key, string raw, double time = 0) => new(Guid.NewGuid(), 5, host.Current.Map(5).Epoch,
            host.Current.Revision, 0, EditKind.Notes, [new(key.Id, key.Version, raw, time)]);

        const string left = "1-3[8:1]", right = "1-5[8:1]", longer = "1-3[4:1]";
        var start = host.Current;
        a.Send(RoomTests.Make(start, -1, left));
        b.Send(RoomTests.Make(start, -1, right));
        await Sync(2);
        check(host.Current.Map(5).Keys.Length == 2 && (host.Current.Source.Contains("1-3[8:1]*-5[8:1]") ||
            host.Current.Source.Contains("1-5[8:1]*-3[8:1]")), "Two concurrent paths share one serialized head: " + host.Current.Source);
        var x = Key(left);
        var y = Key(right);
        check(x.Id != y.Id, "Separate keys for shared paths");
        var stale = Change(y, "1-7[8:1]");
        b.Send(Change(y, right, 125));
        await Sync(3);
        check(host.Current.Source.Contains("{16}1-3[8:1],1-5[8:1]") && Key(left) == x && Key(right, 125).Id == y.Id,
            "Detach without touching sibling identity or version");
        a.Send(stale);
        await Until(() => !a.Busy, "Stale path reply", a);
        bool refused = false;
        while (a.TakeNotice() is { } notice) refused |= notice.Operation == stale.Id && notice.Failure;
        check(refused && host.Current.Revision == 3, "Reject a stale branch edit");
        a.Send(Change(x, longer));
        await Sync(4);
        var peer = Key(longer);
        check(peer.Id == x.Id, "Keep the edited peer ID");
        b.Send(new(Guid.NewGuid(), 5, 0, 4, 0, EditKind.Undo));
        await Sync(5);
        check(host.Current.Source.Contains("1-3[4:1]*-5[8:1]") && Key(longer) == peer && Key(right).Id == y.Id,
            "Undo rejoins with the peer's latest duration");
        b.Send(new(Guid.NewGuid(), 5, 0, 5, 0, EditKind.Redo));
        await Sync(6);
        check(Key(longer) == peer && Key(right, 125).Id == y.Id, "Redo detaches only Bob's slide");
        b.Send(Change(Key(right, 125), right));
        await Sync(7);
        check(host.Current.Source.Contains("1-3[4:1]*-5[8:1]") && Key(longer) == peer && Key(right).Id == y.Id,
            "Drag back keeps both path IDs");
        await using var late = new RoomClient(host.Invite(RoomRole.Viewer), "Charlie");
        await Until(() => host.Pending.Length == 1, "Viewer approval", late);
        host.Approve(host.Pending.Single().Id, true);
        await Until(() => late.Online, "Late join with shared head", late);
        check(late.Current!.Digest == host.Current.Digest && late.Current.Map(5).Keys.SequenceEqual(host.Current.Map(5).Keys),
            "Late join receives both path identities");
    }

    public static async Task Run(Action<bool, string> check)
    {
        await SharedSlides(check);
        var dir = Directory.CreateTempSubdirectory("MaiEditor-RoomTests-");
        string music = Path.Combine(dir.FullName, "合成音乐.wav");
        string picture = Path.Combine(dir.FullName, "bg.png");
        string video = Path.Combine(dir.FullName, "pv.mp4");
        var random = new Random(9183);
        var payload = new byte[2621440];
        random.NextBytes(payload);
        "RIFF0000WAVE"u8.CopyTo(payload);
        File.WriteAllBytes(music, payload);
        File.WriteAllBytes(picture, new byte[32]);
        File.WriteAllBytes(video, "0000ftypmp42synthetic"u8.ToArray());
        MediaBundle Bundle() => MediaBundle.Prepare([new(MediaSlot.Music, music), new(MediaSlot.Background, picture), new(MediaSlot.Video, video)],
            (_, stream) => MediaPixels.Write(stream, 4, 4, new byte[64]));
        try
        {
            await using var server = await RoomHost.StartAsync(new RoomBoard(RoomTests.Source), Bundle(), IPAddress.Loopback, 0);
            server.KilobytesPerSecond = 16384;
            await using var local = server.Local("房主");
            await Until(() => local.Online, "房主连接", local);
            var invite = server.Invite(RoomRole.Editor);
            await using (var wrong = new RoomClient(invite with { Fingerprint = new string('0', 64) }, "证书检查"))
            {
                await Until(() => wrong.State == JoinState.Ended, "错误指纹", wrong);
                check(wrong.Status.Contains("证书") && server.Pending.Length == 0, "身份校验先于发送邀请");
            }
            await using var forward = new Forward(server.Port, dropFirst: true);
            invite = invite with { Address = $"127.0.0.1:{forward.Port}" };
            await using var client = new RoomClient(RoomInvitation.Parse(invite.CopyText()), "小雨");
            await Until(() => server.Pending.Length == 1 && client.State == JoinState.Approval, "等待审批", client);
            check(forward.Attempts >= 2 && server.Pending.Length == 1, "隧道握手中断可自动重试且只提交一次邀请");
            check(client.Current == null && client.Lobby == null, "获批前不下发谱面和素材");
            server.Approve(server.Pending[0].Id, true);
            await Until(() => client.Online && local.Lobby?.Members.Length == 2, "双人连接", client, local);
            check(server.Port != forward.Port && client.Current!.Digest == local.Current!.Digest && !client.CanWrite, "单一映射端口取得谱面，音乐未同步只读");
            int beforeRepeat = forward.Attempts;
            await using (var repeat = new RoomClient(invite, "重用邀请"))
            {
                await Until(() => repeat.State == JoinState.Ended, "邀请重用", repeat);
                check(repeat.Current == null && repeat.Status.Contains("已使用") && forward.Attempts == beforeRepeat + 1,
                    "一次性邀请不可复用，拒绝后不重试");
            }

            var cache = new MediaCache(dir.FullName, client.Room);
            var assets = client.Lobby!.Media;
            var song = assets.Single(m => m.Slot == MediaSlot.Music);
            check(song.Matches(music) && !song.Matches(video), "本地按内容匹配");
            using var cancel = new CancellationTokenSource();
            try
            {
                await client.Download(song, cache, bytes => { if (bytes >= MediaInfo.ChunkSize) cancel.Cancel(); }, cancel.Token);
                throw new Exception("下载应取消");
            }
            catch (OperationCanceledException) { }
            check(cache.Existing(song) == null, "下载未完成不可用");
            int calls = 0;
            var file = await cache.ReceiveAsync(song, (index, _) =>
            {
                calls++;
                check(index > 0, "首块已验证不重复下载");
                var block = payload.AsSpan(index * MediaInfo.ChunkSize, song.SizeOf(index)).ToArray();
                if (calls == 1) block[0] ^= 1;
                return Task.FromResult(block);
            }, null, CancellationToken.None);
            check(calls == 3 && song.Matches(file), "续传补齐缺块并重试坏块");
            client.ConfirmMusic(song, file);
            await Until(() => client.CanWrite, "完成音乐就绪", client);
            foreach (var item in assets.Where(m => m != song))
            {
                string path = await client.Download(item, cache);
                check(File.Exists(path) && MediaInfo.Fingerprint(path) == item.Hash, "同端口素材 " + item.Slot);
            }
            var pointer = new Pointer(5, 123.45, CursorSurface.Disc, -.25, .4);
            client.Move(pointer);
            await Until(() => local.Lobby!.Members.Any(p => p.Cursor == pointer), "同步圆盘指针", local, client);
            client.Move(null);
            await Until(() => local.Lobby!.Members.All(p => p.Cursor == null), "隐藏指针", local);
            client.Say("这里加个星星");
            var key = local.Current!.Map(5).Keys[1];
            local.Say("试试这个", 5, key.Id);
            await Until(() => client.Messages.Count == 2 && local.Messages.Count == 2, "聊天", local, client);
            check(client.Messages.Any(m => m.Link?.Id == key.Id && m.Name == "房主") &&
                  local.Messages.Any(m => m.Text == "这里加个星星" && m.Name == "小雨"), "中文聊天与格式化物件引用");
            var hold = new Reservation(Guid.NewGuid(), 5, 0, 0, [key]);
            client.Acquire(hold);
            await Until(() => client.HasLease(hold.Id) && local.Lobby!.Locks.Length == 1, "获取物件占用", client);
            local.Send(RoomTests.Make(local.Current!, 1, "4"));
            await Until(() => !local.Busy, "占用拒绝", local);
            check(local.TakeNotice()?.Failure == true && server.Current.Revision == 0, "占用拒绝原子提交");
            local.Send(RoomTests.Make(local.Current!, 0, "3"));
            client.Send(RoomTests.Make(client.Current!, 1, "2") with { Lease = hold.Id });
            await Until(() => local.Current?.Revision == 2 && client.Current?.Revision == 2 && !local.Busy && !client.Busy, "双人并发", local, client);
            check(client.Current!.Source.Contains("3/2") && client.Current.Digest == local.Current!.Digest, "同拍独立物件并行编辑");
            var interrupted = new MediaCache(dir.FullName, Guid.NewGuid());
            bool stopped = false;
            try
            {
                await client.Download(song, interrupted, n =>
                {
                    if (n != MediaInfo.ChunkSize) return;
                    forward.Pause(true);
                    stopped = true;
                });
                throw new Exception("转发已停止，不应下载成功");
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException) { }
            await Until(() => client.State == JoinState.Reconnecting, "断开重连", client);
            check(stopped && interrupted.Existing(song) == null && !client.CanWrite, "停止转发后未完成的素材和编辑均不可用");
            local.Send(RoomTests.Make(local.Current!, -1, "A1"));
            await Until(() => !local.Busy && local.Current?.Revision == 3, "映射中断期间直连成员持续编辑", local);
            forward.Pause(false);
            await Until(() => client.Online && client.Current!.Revision == 3 && !local.Busy, "重连补齐", client, local);
            check(client.Current.Digest == server.Current.Digest && client.Messages.Count == 2, "重连恢复消息和房间版本");
            var synchronized = Stopwatch.StartNew();
            string resumed = await client.Download(song, interrupted);
            check(song.Matches(resumed), "转发恢复后可继续下载并完成全文件校验");
            Console.WriteLine($"素材续传耗时 {synchronized.Elapsed.TotalMilliseconds:F0} ms");
            var answer = new ReviewReply(Guid.NewGuid(), "房主", "可以，已改", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var mark = new ReviewMark(Guid.NewGuid(), 5, 0, 2, "2", "小雨", "这里可以换轨吗？", Replies: [answer]);
            var review = new ReviewData(RoomTests.Source, client.Current.Source, [mark], 5, 125);
            client.ShareReview(review);
            await Until(() => local.Messages.Last().Review != null, "收到审阅引用", client, local);
            var ticket = local.Messages.Last().Review!;
            check(!local.HasReview && ticket.Revision == 3 && ticket.Count == 1, "只广播引用并按需加载");
            local.Send(RoomTests.Make(local.Current!, -1, "C", 500));
            await Until(() => !local.Busy && client.Current?.Revision == 4, "更新后读取原始快照", client, local);
            local.FetchReview(ticket);
            await Until(() => local.HasReview, "单独取回快照", client, local);
            var view = local.TakeReview()!;
            check(view.Link == ticket && view.Data.Marks.Single().Replies?.Single() == answer &&
                view.Data.After == review.After && server.Current.Source != review.After &&
                server.Current.Revision == 4 && !client.HasReview, "聊天审阅不覆盖房间新修改，保留回复");
            bool rejected = false;
            try { local.ShareReview(review); } catch (FormatException) { rejected = true; }
            check(rejected, "禁止借过期版本分享");
            rejected = false;
            try { client.FetchReview(ticket with { Id = Guid.NewGuid() }); } catch (FormatException) { rejected = true; }
            check(rejected, "拒绝未知审阅引用");
            var revoked = new MediaCache(dir.FullName, Guid.NewGuid());
            try
            {
                await client.Download(song, revoked, n =>
                {
                    if (n == MediaInfo.ChunkSize) server.Moderate(client.Id, RoomRole.Viewer);
                });
                throw new Exception("降权时仍可继续传输");
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException) { }
            check(revoked.Existing(song) == null, "下载中撤销权限不发布未完成文件");
            await Until(() => !client.CanWrite && !client.Lobby!.ReceiveMedia, "降权", client);
            check(client.Lobby!.Media.All(m => !m.Shared), "旁观默认无下载权限");
            rejected = false;
            try { client.ShareReview(review with { After = client.Current!.Source }); } catch (InvalidOperationException) { rejected = true; }
            check(rejected, "旁观者不可发表审阅");
            server.Moderate(client.Id, RoomRole.Editor);
            await Until(() => client.CanWrite, "恢复编辑", client);
            server.ReplaceMedia(MediaBundle.Prepare([]));
            await Until(() => client.Lobby!.Music == 1 && client.Lobby.Media.Length == 0, "切换无音频模式", client);
            server.Moderate(client.Id, null);
            await Until(() => client.State == JoinState.Ended, "移除成员", client);
            check(!client.CanWrite && local.Online, "移除后房主仍然可用");
        }
        finally
        {
            MediaCache.Clean(dir.FullName, DateTime.UtcNow.AddHours(1));
            File.Delete(music);
            File.Delete(video);
            File.Delete(picture);
            dir.Delete();
        }
    }
}
