using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;

namespace MaiEditor;

public sealed class StreamMergeOptions
{
    public bool PackDisjointStreams { get; set; } = true;
    public bool TypeLiftNoise { get; set; } = true;
    public bool TypeLiftSingleType { get; set; }
    public bool MergeGlobalOnlyToMain { get; set; } = true;
    public bool MergeSameState { get; set; } = true;
    public bool VerifyEquivalence { get; set; } = true;
    public bool ForceOnConflict { get; set; }
}

public sealed record StreamConflict(double TimeMs, int StreamA, int StreamB, string Kind, string Description);

public sealed record StreamMergeResult(
    string CompiledBody,
    int StreamsBefore,
    int StreamsAfter,
    int LiftedToMain,
    int PackedStreams,
    List<StreamConflict> Conflicts,
    EquivalenceReport? Verification)
{
    public string Summary =>
        $"叠加流 {StreamsBefore} → {StreamsAfter} 条" +
        (LiftedToMain > 0 ? $"（合入主谱 {LiftedToMain} 条）" : "") +
        (Verification is { Passed: true } ? " · 等价校验通过" : "");
}

// 多叠加流无损合并与打包引擎（L1 手动合并 / L2 四级自动打包 / 逆向提取到独立流）。
public static class AlphaStreamMerger
{
    static readonly Regex bareBeatBracket = new(@"\[(?<dur>\d+:\d+)\]", RegexOptions.CultureInvariant);

    public static bool IsStreamIsolatedCommand(AlphaToken token) =>
        token.Command is { category: AlphaCommandCategory.Note } cmd && cmd.kind != AlphaCommandKind.JudgeLine;

    public static bool IsStreamIsolatedName(string name) =>
        AlphaCommandGrammar.TryFind(name, out var cmd) && cmd != null &&
        cmd.category == AlphaCommandCategory.Note && cmd.kind != AlphaCommandKind.JudgeLine;

    sealed class StreamBucket
    {
        public int PrimaryId;
        public List<int> SourceIds = [];
        public double StartMs;
        public double ActiveStartMs;
        public double ActiveEndMs;
        public double InitialBpm = 120;
        public List<Note> Notes = [];
        public List<AlphaToken> IsolatedCommands = [];
        public List<AlphaToken> GlobalCommands = [];
        public List<Tempo> Tempos = [];
        public bool HasEachRule;
        public bool HasSpawnModeOnce;
        public bool HasNegativeSv;
        public string StateSignature = "";
    }

    public static List<StreamConflict> AnalyzeMerge(Chart chart, IReadOnlyList<int> sourceStreams, int targetStream)
    {
        List<StreamConflict> conflicts = [];
        if (chart.Alpha == null || sourceStreams.Count == 0) return conflicts;
        var playback = new AlphaPlayback(chart);
        var selected = sourceStreams.Where(s => s > 0 && s <= chart.Alpha.Streams.Length && s != targetStream).Distinct().ToArray();
        if (selected.Length == 0) return conflicts;

        var target = BuildBucket(chart, playback, targetStream);
        var buckets = selected.Select(id => BuildBucket(chart, playback, id)).ToList();
        buckets.Insert(0, target);

        for (int i = 0; i < buckets.Count; i++)
        {
            for (int j = i + 1; j < buckets.Count; j++)
            {
                var a = buckets[i];
                var b = buckets[j];
                if (!Overlaps(a, b)) continue;
                bool aHasState = a.IsolatedCommands.Count > 0;
                bool bHasState = b.IsolatedCommands.Count > 0;
                if ((aHasState || bHasState) && a.StateSignature != b.StateSignature)
                {
                    conflicts.Add(new(Math.Max(a.ActiveStartMs, b.ActiveStartMs), a.PrimaryId, b.PrimaryId,
                        "状态冲突", $"流 {Label(a.PrimaryId)} 与流 {Label(b.PrimaryId)} 在重叠时间区间存在不同物件状态指令"));
                }
                if ((a.HasEachRule || b.HasEachRule) && HasSharedNoteTime(a.Notes, b.Notes))
                {
                    conflicts.Add(new(SharedNoteTime(a.Notes, b.Notes), a.PrimaryId, b.PrimaryId,
                        "流内同押变化", $"流 {Label(a.PrimaryId)} 与流 {Label(b.PrimaryId)} 存在同拍音符且启用了 each= 规则"));
                }
                if ((a.HasSpawnModeOnce && b.HasNegativeSv) || (b.HasSpawnModeOnce && a.HasNegativeSv))
                {
                    conflicts.Add(new(Math.Max(a.ActiveStartMs, b.ActiveStartMs), a.PrimaryId, b.PrimaryId,
                        "SPAWNMODE*Once 风险", $"含 SPAWNMODE*Once 的流与负 SV 流重叠，合并可能触发提前越界"));
                }
            }
        }
        return conflicts;
    }

    // L1：手动将 1~N 条叠加流合并至目标流（targetStream == 0 表示合并到主谱）。
    public static StreamMergeResult MergeStreams(string sourceBody, Chart chart, double firstMs,
        IReadOnlyList<int> sourceStreams, int targetStream, StreamMergeOptions? options = null)
    {
        options ??= new();
        if (chart.Errors.Count > 0) throw new FormatException("请先修复当前谱面的语法错误");
        if (chart.Alpha == null || chart.Alpha.Streams.Length == 0)
            return new(sourceBody, 0, 0, 0, 0, [], null);

        var selected = sourceStreams.Where(s => s > 0 && s <= chart.Alpha.Streams.Length && s != targetStream)
            .Distinct().OrderBy(s => s).ToArray();
        if (selected.Length == 0)
            return new(sourceBody, chart.Alpha.Streams.Length, chart.Alpha.Streams.Length, 0, 0, [], null);

        var conflicts = AnalyzeMerge(chart, selected, targetStream);
        if (conflicts.Count > 0 && !options.ForceOnConflict)
            return new(sourceBody, chart.Alpha.Streams.Length, chart.Alpha.Streams.Length, 0, 0, conflicts, null);

        var playback = new AlphaPlayback(chart);
        var buckets = selected.Select(id => BuildBucket(chart, playback, id)).ToList();
        var targetGrid = AlphaEditing.Stream(chart, targetStream);

        // 1. 先从原文移除被合并的叠加流块（从后向前，不偏移前序字符下标）。
        var removed = RemoveStreamTokens(sourceBody, chart.Alpha.Streams, selected);
        var working = new Codec().Parse(removed, firstMs);
        int remappedTarget = RemapStreamIndex(targetStream, selected);

        // 2. 收集待写入目标流的时间项（含 BPM 时长换算与尾端脏通道恢复）。
        var insertions = new List<(double TimeMs, bool IsNote, string Raw)>();
        double targetLastNote = targetGrid.Notes.Count > 0 ? targetGrid.Notes.Max(n => n.End) : double.NegativeInfinity;
        foreach (var bucket in buckets)
        {
            foreach (var cmd in bucket.GlobalCommands)
            {
                double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                double dstBpm = targetGrid.At(cmd.Time).Bpm;
                insertions.Add((cmd.Time, false, RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm)));
            }
            foreach (var cmd in bucket.IsolatedCommands)
            {
                double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                double dstBpm = targetGrid.At(cmd.Time).Bpm;
                insertions.Add((cmd.Time, false, RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm)));
            }
            foreach (var note in bucket.Notes)
            {
                double srcBpm = AlphaEditing.Stream(chart, note.Stream).At(note.Time).Bpm;
                double dstBpm = targetGrid.At(note.Time).Bpm;
                insertions.Add((note.Time, true, RewriteNoteDurationsForBpm(note.Raw, srcBpm, dstBpm)));
            }
            if (bucket.IsolatedCommands.Count > 0 && targetLastNote > bucket.ActiveEndMs + .5)
            {
                double restoreAt = Math.Max(bucket.Notes.Select(n => n.Time).DefaultIfEmpty(bucket.StartMs).Max() + 1,
                    bucket.IsolatedCommands.Max(c => c.Time) + 1);
                var nextTarget = targetGrid.Notes.FirstOrDefault(n => n.Time >= restoreAt - .5);
                if (nextTarget != null)
                {
                    double resetTime = nextTarget.Time;
                    foreach (var reset in BuildDirtyResets(bucket.IsolatedCommands))
                        insertions.Add((resetTime, false, reset));
                }
            }
        }

        string merged = ApplyInsertions(removed, working, firstMs, remappedTarget, insertions);
        var parsedAfter = new Codec().Parse(merged, firstMs);
        EquivalenceReport? verification = options.VerifyEquivalence
            ? EquivalenceVerifier.Verify(chart, parsedAfter)
            : null;
        if (verification is { Passed: false } && !options.ForceOnConflict)
            throw new FormatException("合并校验未通过，已自动保护原谱：" + verification.Summary);

        int afterCount = parsedAfter.Alpha?.Streams.Length ?? 0;
        return new(merged, chart.Alpha.Streams.Length, afterCount, targetStream == 0 ? selected.Length : 0, 0, conflicts, verification);
    }

    // L2：四级智能无损自动打包压缩（全局回收 + Type-Lift + 同态合并 + 区间图着色打包）。
    public static StreamMergeResult AutoPack(string sourceBody, Chart chart, double firstMs, StreamMergeOptions? options = null)
    {
        options ??= new();
        if (chart.Errors.Count > 0) throw new FormatException("请先修复当前谱面的语法错误");
        if (chart.Alpha == null || chart.Alpha.Streams.Length == 0)
            return new(sourceBody, 0, 0, 0, 0, [], new(true, [], chart.Notes.Count, 0));

        int originalCount = chart.Alpha.Streams.Length;
        var playback = new AlphaPlayback(chart);
        var mainBucket = BuildBucket(chart, playback, 0);
        var buckets = Enumerable.Range(1, originalCount)
            .Select(id => BuildBucket(chart, playback, id))
            .ToList();

        var mainInsertions = new List<(double TimeMs, bool IsNote, string Raw)>();
        var remaining = new List<StreamBucket>();
        int liftedCount = 0;

        // 阶段 1 & 2：纯全局流回收 + 安全 Type-Lift 合入主谱 + 无状态无冲突流合入主谱。
        foreach (var bucket in buckets)
        {
            if (options.MergeGlobalOnlyToMain && bucket.Notes.Count == 0 && bucket.IsolatedCommands.Count == 0)
            {
                foreach (var cmd in bucket.GlobalCommands)
                {
                    double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                    double dstBpm = chart.At(cmd.Time).Bpm;
                    mainInsertions.Add((cmd.Time, false, RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm)));
                }
                liftedCount++;
                continue;
            }

            if (options.MergeSameState && bucket.IsolatedCommands.Count == 0 && mainBucket.IsolatedCommands.Count == 0 &&
                !bucket.HasEachRule && !mainBucket.HasEachRule && bucket.Tempos.Count == 0)
            {
                AddBucketToMain(chart, bucket, mainInsertions);
                liftedCount++;
                continue;
            }

            if (TryTypeLiftToMain(chart, mainBucket, bucket, options, out var liftedCommands))
            {
                foreach (var cmd in bucket.GlobalCommands)
                {
                    double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                    double dstBpm = chart.At(cmd.Time).Bpm;
                    mainInsertions.Add((cmd.Time, false, RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm)));
                }
                foreach (var (time, raw) in liftedCommands)
                    mainInsertions.Add((time, false, raw));
                foreach (var note in bucket.Notes)
                {
                    double srcBpm = AlphaEditing.Stream(chart, note.Stream).At(note.Time).Bpm;
                    double dstBpm = chart.At(note.Time).Bpm;
                    mainInsertions.Add((note.Time, true, RewriteNoteDurationsForBpm(note.Raw, srcBpm, dstBpm)));
                }
                liftedCount++;
                continue;
            }

            // 将流内全局指令也提前提升到主谱，减少物理叠加流负担。
            if (options.MergeGlobalOnlyToMain && bucket.GlobalCommands.Count > 0)
            {
                foreach (var cmd in bucket.GlobalCommands)
                {
                    double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                    double dstBpm = chart.At(cmd.Time).Bpm;
                    mainInsertions.Add((cmd.Time, false, RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm)));
                }
                bucket.GlobalCommands.Clear();
            }

            remaining.Add(bucket);
        }

        // 阶段 3：同态无冲突并发流合并（如 573 同拍 4 条平行无状态流）。
        if (options.MergeSameState && remaining.Count > 1)
            remaining = MergeIdenticalStateBuckets(chart, remaining);

        // 阶段 4：区间图着色打包（将互不重叠的活跃窗口打包进最少物理叠加流）。
        var packedTracks = new List<List<StreamBucket>>();
        if (options.PackDisjointStreams && remaining.Count > 0)
        {
            foreach (var bucket in remaining.OrderBy(b => b.ActiveStartMs).ThenBy(b => b.PrimaryId))
            {
                List<StreamBucket>? host = null;
                foreach (var track in packedTracks)
                {
                    var last = track[^1];
                    if (last.ActiveEndMs + 2.0 < bucket.ActiveStartMs &&
                        !(bucket.HasSpawnModeOnce && track.Any(t => t.HasNegativeSv)) &&
                        !(bucket.HasNegativeSv && track.Any(t => t.HasSpawnModeOnce)))
                    {
                        host = track;
                        break;
                    }
                }
                if (host == null) packedTracks.Add([bucket]);
                else host.Add(bucket);
            }
        }
        else
        {
            foreach (var b in remaining) packedTracks.Add([b]);
        }

        // 如果没有任何压缩收益，直接返回原文。
        if (liftedCount == 0 && packedTracks.Count >= originalCount)
            return new(sourceBody, originalCount, originalCount, 0, 0, [], new(true, [], chart.Notes.Count, 0));

        // 从原文移除所有旧叠加流块，写入主谱提升项，再在每条打包流起点挂载紧凑 @*{...}*@。
        var allOldIds = Enumerable.Range(1, originalCount).ToArray();
        string baseBody = RemoveStreamTokens(sourceBody, chart.Alpha.Streams, allOldIds);
        var baseChart = new Codec().Parse(baseBody, firstMs);
        if (mainInsertions.Count > 0)
        {
            baseBody = ApplyInsertions(baseBody, baseChart, firstMs, 0, mainInsertions);
            baseChart = new Codec().Parse(baseBody, firstMs);
        }

        var packedBlocks = new List<(double MountMs, string RawBlock)>();
        foreach (var track in packedTracks)
        {
            double mountMs = track[0].StartMs;
            double mountBpm = baseChart.At(mountMs).Bpm;
            string block = EmitPackedOverlayBlock(chart, track, mountMs, mountBpm);
            packedBlocks.Add((mountMs, block));
        }

        string compiled = baseBody;
        foreach (var (mountMs, block) in packedBlocks.OrderByDescending(x => x.MountMs))
        {
            var cur = new Codec().Parse(compiled, firstMs);
            compiled = AlphaEditing.Write(compiled, cur, mountMs, 0, block);
        }

        var finalChart = new Codec().Parse(compiled, firstMs);
        EquivalenceReport? verification = options.VerifyEquivalence
            ? EquivalenceVerifier.Verify(chart, finalChart)
            : null;
        if (verification is { Passed: false } && !options.ForceOnConflict)
        {
            // 若激进打包触发极少数边界差异，安全回退为关闭 Type-Lift 重试一次。
            if (options.TypeLiftNoise || options.TypeLiftSingleType)
            {
                var safeOpts = new StreamMergeOptions
                {
                    PackDisjointStreams = options.PackDisjointStreams,
                    TypeLiftNoise = false,
                    TypeLiftSingleType = false,
                    MergeGlobalOnlyToMain = options.MergeGlobalOnlyToMain,
                    MergeSameState = options.MergeSameState,
                    VerifyEquivalence = true,
                    ForceOnConflict = false
                };
                return AutoPack(sourceBody, chart, firstMs, safeOpts);
            }
            throw new FormatException("智能打包等价校验未通过，已保留原谱：" + verification.Summary);
        }

        int afterCount = finalChart.Alpha?.Streams.Length ?? 0;
        return new(compiled, originalCount, afterCount, liftedCount, packedTracks.Count, [], verification);
    }

    // 逆向操作：将选中的物件提取到一条全新独立叠加流，并自动继承当前生效的 Alpha 状态。
    public static string ExtractToStream(string sourceBody, Chart chart, double firstMs, IReadOnlyList<Note> selectedNotes)
    {
        if (selectedNotes.Count == 0) return sourceBody;
        if (chart.Errors.Count > 0) throw new FormatException("请先修复当前谱面的语法错误");

        var ordered = selectedNotes.DistinctBy(n => n.Position).OrderBy(n => n.Time).ThenBy(n => n.Position).ToArray();
        double startMs = ordered[0].Time;
        int originStream = ordered[0].Stream;
        double mountBpm = chart.At(startMs).Bpm;

        // 1. 构造新流头部状态快照（仅携带原流在起点处非默认的静态指令）。
        var prefixCmds = SnapshotStateAt(chart, originStream, startMs);
        var slots = new List<(double TimeMs, List<string> Commands, List<string> Notes)>();
        foreach (var group in ordered.GroupBy(n => Math.Round(n.Time, 3)).OrderBy(g => g.Key))
        {
            double t = group.First().Time;
            var cmds = Math.Abs(t - startMs) < .05 ? new List<string>(prefixCmds) : new List<string>();
            var noteTexts = new List<string>();
            foreach (var n in group)
            {
                double srcBpm = AlphaEditing.Stream(chart, n.Stream).At(n.Time).Bpm;
                noteTexts.Add(RewriteNoteDurationsForBpm(n.Raw, srcBpm, mountBpm));
            }
            slots.Add((t, cmds, noteTexts));
        }

        string block = BuildCompactOverlayBlock(startMs, mountBpm, slots);

        // 2. 从原流删除选中物件，再在主谱对应拍点挂载新叠加流。
        string without = Edits.ReplaceGroup(sourceBody, ordered.Select(n => (n, "")));
        var parsed = new Codec().Parse(without, firstMs);
        return AlphaEditing.Write(without, parsed, startMs, 0, block);
    }

    public static string RewriteNoteDurationsForBpm(string raw, double sourceBpm, double targetBpm)
    {
        if (Math.Abs(sourceBpm - targetBpm) < .001 || !raw.Contains('[')) return raw;
        string bpmText = Chart.Number(sourceBpm);
        return bareBeatBracket.Replace(raw, m => $"[{bpmText}#{m.Groups["dur"].Value}]");
    }

    public static string RewriteCommandDurationsForBpm(string raw, double sourceBpm, double targetBpm)
    {
        if (Math.Abs(sourceBpm - targetBpm) < .001 || !raw.Contains(':')) return raw;
        var args = AlphaArgument.Parse(raw);
        if (args.Count == 0) return raw;
        string result = raw;
        for (int i = args.Count - 1; i >= 0; i--)
        {
            var arg = args[i];
            if (arg.Kind == AlphaValueKind.Duration && arg.Value.Contains(':') &&
                AlphaCommandGrammar.TryParseDuration(arg.Value, (float)sourceBpm, out float seconds) &&
                float.IsFinite(seconds))
            {
                result = arg.Replace(result, Chart.Number(Math.Round(seconds, 6)));
            }
        }
        return result;
    }

    public static List<string> BuildDirtyResets(IEnumerable<AlphaToken> commands)
    {
        var seen = new HashSet<(string Name, string Target)>();
        var resets = new List<string>();
        foreach (var cmd in commands)
        {
            if (!IsStreamIsolatedCommand(cmd)) continue;
            string name = cmd.Name.ToUpperInvariant();
            string body = cmd.Raw[(cmd.Raw.IndexOf('*') + 1)..^1].Trim();
            if (body.Contains('='))
            {
                foreach (var pair in SplitTopLevel(body))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0) continue;
                    string target = AlphaCommandGrammar.NormalizeTarget(pair[..eq]);
                    if (seen.Add((name, target)))
                        resets.Add(ResetTokenFor(name, target));
                }
            }
            else if (seen.Add((name, "")))
            {
                resets.Add(ResetTokenFor(name, ""));
            }
        }
        return resets;
    }

    static string ResetTokenFor(string name, string target)
    {
        string value = name switch
        {
            "FAKE" => "False",
            "HS" when target == "" => "1",
            _ => "NULL"
        };
        return target == "" ? $"<{name}*{value}>" : $"<{name}*{target}={value}>";
    }

    static StreamBucket BuildBucket(Chart chart, AlphaPlayback playback, int streamId)
    {
        var grid = AlphaEditing.Stream(chart, streamId);
        double startMs = streamId == 0
            ? chart.Cells.FirstOrDefault()?.Time ?? chart.Tempos.FirstOrDefault()?.Time ?? 0
            : chart.Alpha!.Streams[streamId - 1].Time;
        var notes = chart.Notes.Where(n => n.Stream == streamId).OrderBy(n => n.Time).ToList();
        var tokens = chart.Alpha!.Tokens.Where(t => t.Stream == streamId && t.Name != "叠加流" && t.Command != null)
            .OrderBy(t => t.Time).ThenBy(t => t.Position).ToList();
        var isolated = tokens.Where(IsStreamIsolatedCommand).ToList();
        var global = tokens.Where(t => !IsStreamIsolatedCommand(t)).ToList();

        double minActive = startMs;
        double maxActive = startMs;
        foreach (var n in notes)
        {
            double birth = playback.Appearance(n);
            if (double.IsFinite(birth)) minActive = Math.Min(minActive, birth);
            minActive = Math.Min(minActive, n.Time);
            maxActive = Math.Max(maxActive, n.End);
        }
        foreach (var t in isolated)
        {
            minActive = Math.Min(minActive, t.Time);
            double tail = t.Time;
            foreach (var arg in AlphaArgument.Parse(t.Raw))
            {
                if (arg.Kind == AlphaValueKind.Duration &&
                    AlphaCommandGrammar.TryParseDuration(arg.Value, (float)AlphaEditing.EventBpm(chart, t), out float sec) &&
                    float.IsFinite(sec))
                    tail = Math.Max(tail, t.Time + sec * 1000d);
            }
            maxActive = Math.Max(maxActive, tail);
        }

        bool hasEach = isolated.Any(t => t.Raw.Contains("each=", StringComparison.OrdinalIgnoreCase));
        bool hasOnce = isolated.Any(t => t.Name.Equals("SPAWNMODE", StringComparison.OrdinalIgnoreCase) &&
            t.Raw.Contains("once", StringComparison.OrdinalIgnoreCase));
        bool hasNegSv = chart.Alpha.Scroll.Any(s => s.streamIndex == streamId &&
            (s.multiplier < 0 || s.transition != null && (s.transition.from < 0 || s.transition.to < 0)));

        string sig = string.Join("|", isolated.Select(t => $"{Math.Round(t.Time, 1)}:{t.Raw}"));
        return new()
        {
            PrimaryId = streamId,
            SourceIds = [streamId],
            StartMs = startMs,
            ActiveStartMs = minActive,
            ActiveEndMs = maxActive,
            InitialBpm = grid.Tempos.FirstOrDefault()?.Bpm ?? 120,
            Notes = notes,
            IsolatedCommands = isolated,
            GlobalCommands = global,
            Tempos = streamId == 0 ? [] : chart.Alpha.OverlayTempos.Where(t => t.Stream == streamId).ToList(),
            HasEachRule = hasEach,
            HasSpawnModeOnce = hasOnce,
            HasNegativeSv = hasNegSv,
            StateSignature = sig
        };
    }

    static bool TryTypeLiftToMain(Chart chart, StreamBucket main, StreamBucket bucket,
        StreamMergeOptions options, out List<(double TimeMs, string Raw)> lifted)
    {
        lifted = [];
        if (bucket.Notes.Count == 0 || bucket.IsolatedCommands.Count == 0 || bucket.Tempos.Count > 0) return false;
        string? uniform = UniformNoteType(bucket.Notes);
        if (uniform == null) return false;
        if (uniform == "blockarea" && !options.TypeLiftNoise) return false;
        if (uniform != "blockarea" && !options.TypeLiftSingleType) return false;

        // 确认主谱在该时间窗口内没有触碰同类型的定向或全局状态冲突。
        if (main.IsolatedCommands.Any(c => c.Time >= bucket.ActiveStartMs - 5000 && c.Time <= bucket.ActiveEndMs + 5000))
            return false;

        foreach (var cmd in bucket.IsolatedCommands)
        {
            if (cmd.Command == null || !cmd.Command.HasTarget(uniform)) return false;
            string body = cmd.Raw[(cmd.Raw.IndexOf('*') + 1)..^1].Trim();
            double srcBpm = AlphaEditing.EventBpm(chart, cmd);
            double dstBpm = chart.At(cmd.Time).Bpm;
            string rewritten;
            if (body.Contains('='))
                rewritten = RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm);
            else
                rewritten = RewriteCommandDurationsForBpm($"<{cmd.Name}*{uniform}={body}>", srcBpm, dstBpm);
            lifted.Add((cmd.Time, rewritten));
        }

        // 若主谱后续还有同类物件，在段尾恢复该定向通道。
        double lastNote = bucket.Notes.Max(n => n.Time);
        if (main.Notes.Any(n => n.Time > lastNote + .5 && NoteTypeOf(n) == uniform))
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cmd in bucket.IsolatedCommands)
                if (seen.Add(cmd.Name))
                    lifted.Add((lastNote + 1, ResetTokenFor(cmd.Name.ToUpperInvariant(), uniform)));
        }
        return true;
    }

    static string? UniformNoteType(List<Note> notes)
    {
        string? first = null;
        foreach (var n in notes)
        {
            string kind = NoteTypeOf(n);
            if (kind == "") return null;
            first ??= kind;
            if (first != kind) return null;
        }
        return first;
    }

    static string NoteTypeOf(Note n) =>
        n.Noise ? "blockarea" :
        n.Mine ? "mine" :
        n.Slides.Count > 0 ? "" :
        n.Touch ? n.IsHold ? "touchhold" : "touch" :
        n.IsHold ? "hold" : n.Star ? "star" : "tap";

    static List<StreamBucket> MergeIdenticalStateBuckets(Chart chart, List<StreamBucket> input)
    {
        var output = new List<StreamBucket>();
        foreach (var bucket in input)
        {
            var host = output.FirstOrDefault(existing =>
                existing.IsolatedCommands.Count == 0 && bucket.IsolatedCommands.Count == 0 &&
                existing.Tempos.Count == 0 && bucket.Tempos.Count == 0 &&
                !existing.HasEachRule && !bucket.HasEachRule &&
                Math.Abs(existing.InitialBpm - bucket.InitialBpm) < .001 &&
                Overlaps(existing, bucket));
            if (host == null)
            {
                output.Add(bucket);
                continue;
            }
            host.SourceIds.AddRange(bucket.SourceIds);
            host.StartMs = Math.Min(host.StartMs, bucket.StartMs);
            host.ActiveStartMs = Math.Min(host.ActiveStartMs, bucket.ActiveStartMs);
            host.ActiveEndMs = Math.Max(host.ActiveEndMs, bucket.ActiveEndMs);
            host.Notes.AddRange(bucket.Notes);
            host.GlobalCommands.AddRange(bucket.GlobalCommands);
        }
        return output;
    }

    static string EmitPackedOverlayBlock(Chart chart, List<StreamBucket> track, double mountMs, double mountBpm)
    {
        var slots = new Dictionary<long, (double TimeMs, List<string> Commands, List<string> Notes)>();
        (double TimeMs, List<string> Commands, List<string> Notes) SlotAt(double timeMs)
        {
            long key = (long)Math.Round(timeMs * 1000);
            if (!slots.TryGetValue(key, out var entry))
                slots[key] = entry = (timeMs, [], []);
            return entry;
        }

        List<AlphaToken>? previousIsolated = null;
        foreach (var bucket in track)
        {
            if (previousIsolated is { Count: > 0 })
            {
                double barrierTime = Math.Max(mountMs, bucket.StartMs);
                var barrier = SlotAt(barrierTime);
                foreach (var reset in BuildDirtyResets(previousIsolated))
                    barrier.Commands.Add(reset);
            }
            foreach (var cmd in bucket.IsolatedCommands)
            {
                double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                SlotAt(cmd.Time).Commands.Add(RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, mountBpm));
            }
            foreach (var cmd in bucket.GlobalCommands)
            {
                double srcBpm = AlphaEditing.EventBpm(chart, cmd);
                SlotAt(cmd.Time).Commands.Add(RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, mountBpm));
            }
            foreach (var note in bucket.Notes)
            {
                double srcBpm = AlphaEditing.Stream(chart, note.Stream).At(note.Time).Bpm;
                SlotAt(note.Time).Notes.Add(RewriteNoteDurationsForBpm(note.Raw, srcBpm, mountBpm));
            }
            previousIsolated = bucket.IsolatedCommands;
        }

        var ordered = slots.Values.OrderBy(s => s.TimeMs).ToList();
        return BuildCompactOverlayBlock(mountMs, mountBpm, ordered);
    }

    internal static string BuildCompactOverlayBlock(double mountMs, double mountBpm,
        IReadOnlyList<(double TimeMs, List<string> Commands, List<string> Notes)> slots)
    {
        if (slots.Count == 0) return "@*{8},*@";
        var sb = new StringBuilder();
        sb.Append("@*");
        double cursor = mountMs;
        string currentDiv = "";

        void Advance(double deltaMs)
        {
            if (deltaMs <= .0005) return;
            var gap = Codec.BeatGap(deltaMs, mountBpm, "#" + Chart.Number(Math.Round(deltaMs / 1000d, 9)));
            // 大留白防止展开过多逗号：超过 4 格直接改用精确秒格。
            if (gap.Commas.Length > 4)
            {
                string secDiv = "#" + Chart.Number(Math.Round(deltaMs / 1000d, 9));
                if (currentDiv != secDiv) { sb.Append('{').Append(secDiv).Append('}'); currentDiv = secDiv; }
                sb.Append(',');
                return;
            }
            if (gap.Division != currentDiv)
                sb.Append(gap.Grid);
            sb.Append(gap.Commas);
            currentDiv = gap.EndDivision;
        }

        // 确保叠加流首字符始终为 {分拍}。
        double firstDelta = slots[0].TimeMs - cursor;
        if (firstDelta > .0005)
        {
            Advance(firstDelta);
            cursor = slots[0].TimeMs;
        }
        else
        {
            sb.Append("{8}");
            currentDiv = "8";
        }

        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (i > 0)
            {
                double gapMs = slot.TimeMs - cursor;
                if (gapMs > .0005)
                {
                    Advance(gapMs);
                    cursor = slot.TimeMs;
                }
            }
            double nextGap = i + 1 < slots.Count ? slots[i + 1].TimeMs - slot.TimeMs : 60000d / mountBpm / 2d;
            if (nextGap <= .0005) nextGap = 60000d / mountBpm / 2d;
            var step = Codec.BeatGap(nextGap, mountBpm, "#" + Chart.Number(Math.Round(nextGap / 1000d, 9)));
            string cellDiv = step.Commas.Length == 1
                ? step.Division
                : "#" + Chart.Number(Math.Round(nextGap / 1000d, 9));
            if (cellDiv != currentDiv)
            {
                sb.Append('{').Append(cellDiv).Append('}');
                currentDiv = cellDiv;
            }
            foreach (var cmd in slot.Commands) sb.Append(cmd);
            if (slot.Notes.Count > 0) sb.Append(string.Join("/", slot.Notes));
            sb.Append(',');
            cursor += nextGap;
        }

        sb.Append("*@");
        return sb.ToString();
    }

    static List<string> SnapshotStateAt(Chart chart, int stream, double timeMs)
    {
        if (chart.Alpha == null) return [];
        var latest = new Dictionary<(string Name, string Target), AlphaToken>();
        foreach (var t in chart.Alpha.Tokens.Where(t => t.Stream == stream && t.Time <= timeMs + .001 && IsStreamIsolatedCommand(t))
            .OrderBy(t => t.Time).ThenBy(t => t.Position))
        {
            string body = t.Raw[(t.Raw.IndexOf('*') + 1)..^1].Trim();
            string keyTarget = body.Contains('=') ? body[..body.IndexOf('=')].Trim().ToLowerInvariant() : "";
            latest[(t.Name.ToUpperInvariant(), keyTarget)] = t;
        }
        return latest.Values
            .Where(t => !t.Raw.Contains("NULL", StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Position)
            .Select(t => t.Raw)
            .ToList();
    }

    static void AddBucketToMain(Chart chart, StreamBucket bucket, List<(double TimeMs, bool IsNote, string Raw)> into)
    {
        foreach (var cmd in bucket.GlobalCommands)
        {
            double srcBpm = AlphaEditing.EventBpm(chart, cmd);
            double dstBpm = chart.At(cmd.Time).Bpm;
            into.Add((cmd.Time, false, RewriteCommandDurationsForBpm(cmd.Raw, srcBpm, dstBpm)));
        }
        foreach (var note in bucket.Notes)
        {
            double srcBpm = AlphaEditing.Stream(chart, note.Stream).At(note.Time).Bpm;
            double dstBpm = chart.At(note.Time).Bpm;
            into.Add((note.Time, true, RewriteNoteDurationsForBpm(note.Raw, srcBpm, dstBpm)));
        }
    }

    static string RemoveStreamTokens(string source, AlphaToken[] streams, IReadOnlyCollection<int> ids)
    {
        var targets = ids.Select(id => streams[id - 1]).OrderByDescending(t => t.Position).ToArray();
        var sb = new StringBuilder(source);
        foreach (var t in targets)
        {
            int start = t.Position;
            int length = t.Raw.Length;
            // 若该流独占整行，一并清理多余换行。
            if (start + length < sb.Length && sb[start + length] == '\r') length++;
            if (start + length < sb.Length && sb[start + length] == '\n') length++;
            sb.Remove(start, length);
        }
        return sb.ToString();
    }

    static int RemapStreamIndex(int targetStream, int[] removed) =>
        targetStream == 0 ? 0 : targetStream - removed.Count(id => id < targetStream);

    static string ApplyInsertions(string body, Chart current, double firstMs, int targetStream,
        List<(double TimeMs, bool IsNote, string Raw)> insertions)
    {
        if (insertions.Count == 0) return body;
        string result = body;
        // 同拍先插指令、再插物件，避免指令排在物件之后报错。
        foreach (var group in insertions.GroupBy(x => (Math.Round(x.TimeMs, 3), x.IsNote))
            .OrderBy(g => g.Key.Item1).ThenBy(g => g.Key.IsNote ? 1 : 0))
        {
            double time = group.First().TimeMs;
            bool isNote = group.Key.IsNote;
            string payload = isNote ? string.Join("/", group.Select(x => x.Raw)) : string.Concat(group.Select(x => x.Raw));
            current = new Codec().Parse(result, firstMs);
            result = AlphaEditing.Write(result, current, time, targetStream, payload, isNote: isNote);
        }
        return result;
    }

    static bool Overlaps(StreamBucket a, StreamBucket b) =>
        a.ActiveStartMs <= b.ActiveEndMs + 1.0 && b.ActiveStartMs <= a.ActiveEndMs + 1.0;

    static bool HasSharedNoteTime(List<Note> a, List<Note> b)
    {
        if (a.Count == 0 || b.Count == 0) return false;
        var times = a.Select(n => Math.Round(n.Time, 2)).ToHashSet();
        return b.Any(n => times.Contains(Math.Round(n.Time, 2)));
    }

    static double SharedNoteTime(List<Note> a, List<Note> b)
    {
        var times = a.Select(n => Math.Round(n.Time, 2)).ToHashSet();
        return b.FirstOrDefault(n => times.Contains(Math.Round(n.Time, 2)))?.Time ?? 0;
    }

    static string Label(int id) => id == 0 ? "主谱" : "#" + id;

    static IEnumerable<string> SplitTopLevel(string text)
    {
        int depth = 0, start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')') depth--;
            else if (text[i] == ',' && depth == 0)
            {
                yield return text[start..i].Trim();
                start = i + 1;
            }
        }
        if (start < text.Length) yield return text[start..].Trim();
    }
}
