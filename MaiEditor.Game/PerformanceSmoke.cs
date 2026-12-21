#if !ANDROID
using System.Diagnostics;
using System.Text;

namespace MaiEditor;

public partial class Studio
{
    Action<double, long>? measureFrame;

    // 只测编辑器在更新线程的工作。真实窗口渲染，定位、GPU 提交与等待屏幕刷新不计入。
    void PerformanceSmoke()
    {
        var w = new WindowChecks(this, "performance");
        SetMaster(0);
        var files = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
        if (files.Length > 0)
        {
            var doc = Document.Open(files[0]);
            double at = files.Length > 1 ? double.Parse(files[1], System.Globalization.CultureInfo.InvariantCulture) : 0;
            if (args.Contains("--live"))
                PlaybackPerformance(w, doc, Math.Max(0, at));
            else Run(doc.Text, "File", at);
        }
        else foreach (var (bars, alpha) in new[] { (100, false), (600, false), (600, true) })
        {
            string name = alpha ? "Alpha" : "Simai";
            var source = new StringBuilder("&title=Performance\n&inote_5=(150){16}\n");
            for (int i = 0; i < bars; i++)
            {
                if (i % 16 == 0) source.Append(i % 32 == 0 ? "(150)" : "(180)");
                if (alpha && i % 4 == 0) source.Append("<COLOR*00BBFF><SIZE*0.9>");
                source.Append("1/5,2,3,4h[16:1],5,A6,7,8,1-4[8:1],2x,3b,4,5,6,7,8,\n");
            }
            source.Append('E');
            Run(source.ToString(), name, null, bars * 17);
        }
        w.Run();

        void Run(string source, string name, double? at, int expected = 0)
        {
            int warmup = args.Contains("--short") ? 2 : 24;
            int samples = args.Contains("--short") ? 9 : 90;
            w.Do(() => StartDocument(new Document(source), null, 1));
            w.Until($"{name} 加载", () => Ready && Duration > 0);
            w.Do(() => w.Check(chart.Notes.Count > 0 && (expected == 0 ||
                chart.Errors.Count == 0 && chart.Notes.Count == expected && (chart.Alpha != null) == (name == "Alpha")),
                $"{name} 难度 {doc.Level} 物件 {chart.Notes.Count} 错误 {chart.Errors.Count}"));
            string[] views = args.Contains("--disc-only") ? ["F5"] : ["Compose", "F5", "Design", "Verify", "Timing"];
            foreach (string view in views)
            {
                double[] timings = new double[samples];
                long bytes = 0, objects = 0;
                int frame = -warmup;
                w.Do(() =>
                {
                    page = view == "F5" ? 1 : Array.IndexOf(pages, view);
                    full = view == "F5";
                    double origin = at ?? Math.Floor(Duration / 2);
                    w.Check(origin >= 0 && origin + (samples - 1) * 17 <= Duration, $"起点 {origin} ms");
                    double Target() => origin + frame * 17;
                    Seek(Target());
                    measureFrame = (us, allocated) =>
                    {
                        if (Math.Abs(timelineTime - Target()) > .01) return;
                        if (frame >= 0)
                        {
                            timings[frame] = us;
                            bytes += allocated;
                            objects += used + ui.Batched + (onAlphaSurface ? alphaDisc.Used + alphaDisc.Batched : 0);
                        }
                        if (++frame == samples) measureFrame = null;
                        else Seek(Target());
                    };
                });
                w.Until($"{name} {view} 完成采样", () => frame == samples);
                w.Do(() =>
                {
                    Array.Sort(timings);
                    w.Check(objects > 0 && doc.Text == source,
                        $"{name} {chart.Notes.Count} {view}  median={timings[samples / 2]:F2}us  p95={timings[(int)(samples * .95)]:F2}us  bytes={bytes / samples}  sprites={objects}");
                }, 0);
                if (args.Contains("--shots")) w.Shot(view);
            }
        }
    }

    // 让实际音轨连续前进，观察绘制线程提交帧的间隔，包含框架和渲染等待。
    void PlaybackPerformance(WindowChecks w, Document source, double origin)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(source.Path!))!;
        var audio = Path.Combine(dir, "track.mp3");
        w.Do(() =>
        {
            StartDocument(source, File.Exists(audio) ? audio : null, 1);
            LoadBackground(dir);
        });
        w.Until("音轨就绪", () => Ready && Duration > origin + 4000);
        foreach (bool preview in new[] { false, true })
        {
            var intervals = new List<double>(4096);
            var updates = new List<double>(4096);
            int collections = 0;
            double worst = 0, worstAt = 0;
            long spike = 0;
            long previous = 0;
            osu.Framework.Threading.ScheduledDelegate? sample = null;
            w.Do(() =>
            {
                full = preview;
                Seek(Math.Max(0, origin - 800));
                Toggle();
            });
            w.Until("进入测试段", () => Playing && Time >= origin);
            w.Do(() =>
            {
                collections = GC.CollectionCount(0);
                measureFrame = (us, bytes) =>
                {
                    updates.Add(us);
                    if (us <= worst) return;
                    worst = us;
                    worstAt = timelineTime;
                    spike = bytes;
                };
                sample = Host.DrawThread.Scheduler.AddDelayed(() =>
                {
                    long now = Stopwatch.GetTimestamp();
                    lock (intervals)
                    {
                        if (previous != 0) intervals.Add(Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds);
                        previous = now;
                    }
                }, 0, true);
            }, 0);
            w.Until("完成连续播放", () => Time >= origin + 4000);
            w.Do(() =>
            {
                sample!.Cancel();
                measureFrame = null;
                collections = GC.CollectionCount(0) - collections;
                if (Playing) Toggle();
                double[] frames;
                lock (intervals) frames = intervals.Order().ToArray();
                string view = preview ? "F5" : "Compose";
                w.Check(frames.Length > 0, $"{view} {origin} ms  frames={frames.Length}  audio={audioFile.Length > 0}  video={video != null && BackgroundEnabled}");
                updates.Sort();
                w.Check(updates.Count > 0, $"{view} updates={updates.Count}  p95={updates[(int)(updates.Count * .95)]:F2}us  max={worst:F2}us  at={worstAt:F1}ms  bytes={spike}  GC0={collections}");
                w.Check(source.Text == doc.Text, $"{view} fps={frames.Length * 1000 / frames.Sum():F1}  median={frames[frames.Length / 2]:F2}ms  p95={frames[(int)(frames.Length * .95)]:F2}ms  max={frames[^1]:F2}ms  over16.67ms={frames.Count(t => t > 1000d / 60)}");
            }, 0);
        }
    }
}
#endif
