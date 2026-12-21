using System.Diagnostics;
using System.Text;
using MaiEditor;

// 独立运行，不把受机器、负载和运行时影响的计时纳入正确性断言。
static class PerformanceTests
{
    static void Measure(string operation, Func<int> work, int iterations = 21)
    {
        int expected = work();
        for (int i = 0; i < 3; i++) work();
        var times = new double[iterations];
        long bytes = 0;
        for (int i = 0; i < iterations; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            int result = work();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            if (result != expected) throw new InvalidOperationException(operation);
        }
        Array.Sort(times);
        Console.WriteLine($"{operation}  median={times[iterations / 2]:F2}us  p95={times[(int)(iterations * .95)]:F2}us  bytes={bytes / iterations}  result={expected}");
    }

    public static void Run(string? path)
    {
        Console.WriteLine($"{Environment.Version}  {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        var codec = new Codec();
        if (path != null)
        {
            var doc = Document.Open(path);
            var map = doc.Read();
            string source = doc.Get(doc.Key);
            double offset = (double)doc.FirstMilliseconds(doc.Level);
            int count = map.Notes.Count;
            Console.WriteLine($"level={doc.Level}  notes={count}  slides={map.Notes.Sum(n => n.Slides.Count)}  errors={map.Errors.Count}");
            Measure("parse", () => codec.Parse(source, offset).Notes.Count);
            Measure("open", () =>
            {
                var chart = new Document(doc.Text) { Level = doc.Level }.Read();
                return NoteTracks.Layout(chart.Notes).Length + SoundSchedule.Build(chart).Count +
                    new AutoPreview(chart.Notes).Total.Total + (int)chart.End;
            });
            if (count > 0)
                Measure("edit", () => codec.Parse(Edits.Replace(source, map.Notes[count / 2], "1b"), offset).Notes.Count);
            Measure("layout", () => NoteTracks.Layout(map.Notes).Length);
            Measure("sound", () => SoundSchedule.Build(map).Count);
            Measure("preview", () => new AutoPreview(map.Notes).Total.Total);
            return;
        }
        foreach (int bars in new[] { 100, 600 })
        {
            var body = new StringBuilder("(150){16}\n");
            for (int i = 0; i < bars; i++)
                body.Append("1/5,2,3,4h[16:1],5,A6,7,8,1-4[8:1],2x,3b,4,5,6,7,8,\n");
            string source = body.Append('E').ToString();
            string document = "&first=0.125\n&inote_5=" + source;
            var map = new Document(document).Read();
            int count = map.Notes.Count;
            if (count != 17 * bars || map.Errors.Count > 0) throw new InvalidOperationException("基准谱错误");
            Measure($"parse-{count}", () => codec.Parse(source).Notes.Count);
            Measure($"open-{count}", () =>
            {
                var chart = new Document(document).Read();
                return NoteTracks.Layout(chart.Notes).Length + SoundSchedule.Build(chart).Count +
                    new AutoPreview(chart.Notes).Total.Total + (int)chart.End;
            });
            Measure($"edit-{count}", () =>
            {
                var next = Edits.Replace(source, map.Notes[count / 2], "1b");
                return codec.Parse(next, 125).Notes.Count;
            });
            var edits = map.Notes.Select((n, index) => new NoteEdit(index, "2x", n.Time)).Take(1024).ToArray();
            Measure($"batch-{count}", () => SharedEdits.Apply(source, map, 125, edits).Body.Length, 11);
            var notes = map.Notes.Take(32).ToArray();
            Measure($"paste-{count}", () => Edits.InsertGroup(source, map, 50175, notes).Length, 7);
            Measure($"timing-{count}", () => Edits.Timing(source, map, map.Tempos[0], 180, 0, false).Length, 11);
        }

        var frames = new BpmAnalyzer.Frame[180000 / BpmAnalyzer.FrameMs];
        var random = new Random(27);
        for (int i = 0; i < frames.Length; i++)
        {
            float kick = MathF.Exp(-(i % 80) * .12f);
            frames[i] = new(.2f * random.NextSingle() + .6f * kick, kick, random.NextSingle() * (i % 40 == 0 ? .8f : .1f));
        }
        Measure("bpm-180s", () => (int)Math.Round(BpmAnalyzer.Estimate(frames) ?? 0));
    }
}
