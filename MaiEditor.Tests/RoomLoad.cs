// 显式运行 --room-load [秒数]。只监听回环，四人每秒各写两次、同步十次指针。
using System.Diagnostics;
using System.Net;
using MaiEditor;
using MaiEditor.Collaboration;
using static RoomNetworkTests;

internal static class RoomLoad
{
    // 使用独立线程区分整个进程停顿、线程池调度和房主日志写入。
    sealed class SchedulingProbe : IDisposable
    {
        readonly ManualResetEventSlim end = new();
        readonly Thread thread;
        long longest;
        public long Longest => Interlocked.Read(ref longest);
        public SchedulingProbe()
        {
            thread = new Thread(Sample) { IsBackground = true };
            thread.Start();
        }
        void Sample()
        {
            var start = Stopwatch.GetTimestamp();
            while (!end.Wait(50))
            {
                var now = Stopwatch.GetTimestamp();
                long delay = (long)Stopwatch.GetElapsedTime(start, now).TotalMilliseconds - 50;
                if (delay > longest) Interlocked.Exchange(ref longest, delay);
                start = now;
            }
        }
        public void Dispose()
        {
            end.Set();
            thread.Join();
            end.Dispose();
        }
    }

    internal static async Task Run(int seconds)
    {
        if (seconds is < 5 or > 7200) throw new ArgumentOutOfRangeException(nameof(seconds));
        var dir = Directory.CreateTempSubdirectory("MaiEditor-Load-");
        var recovery = Path.Combine(dir.FullName, "test.journal");
        var video = Path.Combine(dir.FullName, "load.mp4");
        using (var writer = File.Create(video))
        {
            writer.Write("0000ftypmp42synthetic"u8);
            writer.SetLength((seconds < 60 ? 1 : 32) * 1024 * 1024);
        }
        var peers = new List<RoomClient>();
        try
        {
            var journal = new RoomJournal(recovery);
            var board = new RoomBoard(Document.Set(Document.Empty, "inote_5", "(120){4}1/2/3/4/5,E"),
                journal: journal);
            await using var host = await RoomHost.StartAsync(board,
                MediaBundle.Prepare([new(MediaSlot.Video, video)]), IPAddress.Loopback, 0);
            host.KilobytesPerSecond = 512;
            await using var proxy = new Forward(host.Port, 40);
            peers.Add(host.Local("房主"));
            await Until(() => peers[0].Online, "创建", peers[0]);
            for (int i = 1; i < 4; i++)
            {
                var invite = host.Invite(RoomRole.Editor, i < 2 ? null : $"127.0.0.1:{proxy.Port}");
                var peer = new RoomClient(invite, $"成员{i}");
                peers.Add(peer);
                await Until(() => host.Pending.Length == 1, "申请", peer);
                host.Approve(host.Pending[0].Id, true);
                await Until(() => peer.Online, "批准", peer);
            }
            var media = peers[3].Lobby!.Media.Single();
            var cache = new MediaCache(dir.FullName, host.RoomId);
            var metrics = new List<double>[4];
            for (int i = 0; i < metrics.Length; i++) metrics[i] = [];
            static double P95(List<double> times) => times.Count == 0 ? 0 : times.Order().ElementAt((int)((times.Count - 1) * .95));
            var clock = Stopwatch.StartNew();
            long pacingDelay = 0;
            int stalls = 0;
            double peak = 0;
            async Task Measure(int slot, int n, bool busy)
            {
                var client = peers[slot];
                var chart = client.Current!;
                long old = chart.Map(5).Keys[slot].Version;
                var command = RoomTests.Make(chart, slot, (slot + (n % 2 == 0 ? 5 : 1)).ToString());
                long stamp = Stopwatch.GetTimestamp();
                bool measuredStall = false;
                client.Send(command);
                while (client.Busy || peers.Any(c => c.Current!.Map(5).Keys[slot].Version == old))
                {
                    if (Stopwatch.GetElapsedTime(stamp).TotalSeconds > 5 && !measuredStall)
                    {
                        measuredStall = true;
                        Interlocked.Increment(ref stalls);
                        Console.WriteLine($"提交 {slot}/{n} 已超过 5 秒  {Diagnostics()}");
                    }
                    if (Stopwatch.GetElapsedTime(stamp).TotalSeconds > 25)
                        throw new Exception($"提交 {slot}/{n} 超时  {Diagnostics()}");
                    await Task.Delay(5);
                }
                var sample = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
                if (sample > 5000 && !measuredStall) Interlocked.Increment(ref stalls);
                var bucket = metrics[(slot < 2 ? 0 : 1) + (busy ? 2 : 0)];
                lock (bucket) bucket.Add(sample);
                lock (metrics) peak = Math.Max(peak, sample);
            }
            Task[] last = [Task.CompletedTask, Task.CompletedTask, Task.CompletedTask, Task.CompletedTask];
            Task<string>? download = null;
            var lease = new Reservation(Guid.NewGuid(), 5, 0, 0, [board.Current.Map(5).Keys[4]]);
            peers[3].Acquire(lease);
            await Until(() => peers[3].HasLease(lease.Id), "占用", peers[3]);
            if (seconds >= 60) await Task.Delay(16000);
            if (!peers[3].HasLease(lease.Id)) throw new Exception("占用未续期");
            peers[3].Release(lease.Id);
            string Diagnostics() => $"r{host.Current.Revision}  " + string.Join("  ", peers.Select((p, i) =>
                $"{i} {p.State} r{p.Current?.Revision} 重连{p.Reconnects} 重同步{p.Resyncs}"));
            using var probe = new SchedulingProbe();
            string Pauses() => $"独立线程延迟峰值 {probe.Longest} ms  写入峰值 {journal.LongestWrite.TotalMilliseconds:F1} ms  GC 累计 {GC.GetTotalPauseDuration().TotalMilliseconds:F1} ms";
            long behind = 0;
            clock.Restart();
            for (int t = 0; t < seconds * 10; t++)
            {
                long due = t * 100L + pacingDelay;
                int wait = (int)(due - clock.ElapsedMilliseconds);
                if (wait > 0) await Task.Delay(wait);
                long lag = clock.ElapsedMilliseconds - due;
                behind = Math.Max(behind, lag);
                // 运行环境停顿后不突发补发陈旧鼠标事件，保留全部轮次并报告延长量。
                if (lag >= 500) pacingDelay += lag;
                if (t == seconds * 2) download = peers[3].Download(media, cache);
                for (int i = 0; i < peers.Count; i++)
                {
                    var peer = peers[i];
                    while (peer.TakeNotice() is { } msg)
                        if (msg.Failure) throw new Exception($"成员 {i} 第 {t} 轮  调度滞后 {behind} ms  {msg.Text}  {Diagnostics()}");
                    peer.Move(new(5, t, CursorSurface.Disc, Math.Cos(t), Math.Sin(t)));
                    if (t % 5 != 0) continue;
                    await last[i];
                    last[i] = Measure(i, t / 5, download is { IsCompleted: false });
                }
                if (t > 0 && t % 600 == 0)
                {
                    await Task.WhenAll(last);
                    if (behind > 400) Console.WriteLine($"调度滞后 {behind} ms  {Diagnostics()}  {Pauses()}");
                    behind = 0;
                    Console.WriteLine($"{t / 10} 秒  r{host.Current.Revision}  P95 (ms) " + string.Join(" / ", metrics.Select(m => P95(m).ToString("F1"))) + "  " + Pauses());
                }
            }
            await Task.WhenAll(last);
            if (download == null || !media.Matches(await download)) throw new Exception("限速传输校验失败");
            if (host.Current.Revision != seconds * 8 || peers.Any(c => c.Current!.Digest != host.Current.Digest) ||
                new RoomJournal(recovery).Read().Digest != host.Current.Digest)
                throw new Exception($"负载结果不一致，房主版本 {host.Current.Revision}");
            Console.WriteLine(Diagnostics());
            Console.WriteLine(Pauses());
            Console.WriteLine($"实际 {clock.Elapsed.TotalSeconds:F1} 秒  调度延长 {pacingDelay} ms  峰值 {peak:F1} ms  超过 5 秒 {stalls}");
            Console.WriteLine($"{seconds} 秒  {host.Current.Revision} 次写入  {seconds * 40} 次光标  重放一致");
            Console.WriteLine("发起方直连 / 转发 / 直连并传输 / 转发并传输 P95 (ms) " +
                string.Join(" / ", metrics.Select(m => $"{P95(m):F1} ({m.Count})")));
            await Task.WhenAll(peers.Select(c => c.DisposeAsync().AsTask()));
            peers.Clear();
        }
        finally
        {
            foreach (var peer in peers) await peer.DisposeAsync();
            MediaCache.Clean(dir.FullName, DateTime.UtcNow.AddHours(1));
            File.Delete(video);
            File.Delete(recovery);
            dir.Delete();
        }
    }
}
