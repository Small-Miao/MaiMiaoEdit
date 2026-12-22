using System.Globalization;
using System.Text;
using MajdataCore;

namespace MaiEditor;

public sealed record AlphaSourceMapEntry(string LayerId, string? ItemId, double TimeMs, int PhysicalStream, string Kind);

public sealed record AlphaCompileResult(
    string StandardBody,
    string CompiledSha256,
    int LogicalLayers,
    int PhysicalStreams,
    List<AlphaSourceMapEntry> SourceMap,
    StreamMergeResult? PackResult,
    EquivalenceReport? Verification)
{
    public string StatusSummary =>
        $"{LogicalLayers} 层 → {PhysicalStreams} 流" +
        (Verification is { Passed: true } ? " · 校验通过" : "");
}

// 伴随工程语义 IR → 100% 标准 Simai Alpha 编译器。
// 依次执行：图案展开 → 状态区间降级 → 自动化曲线降级 → 单音内联修饰隔离 → 多叠加流最优合并打包 → 等价校验。
public static class AlphaCompiler
{
    public static AlphaCompileResult Compile(AlphaDifficultyProject diff, AlphaProject project, double? firstOverride = null)
    {
        double firstMs = firstOverride ?? diff.FirstMs;
        var sourceMap = new List<AlphaSourceMapEntry>();
        var tempos = diff.BaseTempos.Count > 0
            ? diff.BaseTempos.OrderBy(t => t.TimeMs).ToList()
            : [new AlphaTempoPoint { TimeMs = firstMs, Bpm = 120 }];

        double MainBpmAt(double timeMs)
        {
            double bpm = tempos[0].Bpm;
            foreach (var t in tempos)
            {
                if (t.TimeMs <= timeMs + .001) bpm = t.Bpm;
                else break;
            }
            return bpm;
        }

        // 1. 收集主谱槽位（指令 + 物件 + 控制点 + 编辑器标记）与逻辑副流。
        var mainSlots = new SortedDictionary<long, (double TimeMs, List<string> Directives, List<string> Commands, List<string> Notes)>();
        (double TimeMs, List<string> Directives, List<string> Commands, List<string> Notes) MainSlot(double ms)
        {
            long key = (long)Math.Round(ms * 1000);
            if (!mainSlots.TryGetValue(key, out var entry))
                mainSlots[key] = entry = (ms, [], [], []);
            return entry;
        }

        foreach (var dir in diff.Directives)
            MainSlot(dir.TimeMs).Directives.Add(dir.Raw);

        // 2. 降级全局状态区间（Span → On + Off；Instant / Step → 单条指令）。
        foreach (var clip in diff.Clips.OrderBy(c => c.StartMs))
        {
            double dstBpm = MainBpmAt(clip.StartMs);
            string on = AlphaStreamMerger.RewriteCommandDurationsForBpm(clip.OnRaw, clip.StartBpm, dstBpm);
            MainSlot(clip.StartMs).Commands.Add(on);
            sourceMap.Add(new(clip.LayerId, clip.Id, clip.StartMs, 0, clip.Command));
            if (clip.Mode.Equals("Span", StringComparison.OrdinalIgnoreCase) && clip.EndMs is { } endMs && endMs > clip.StartMs + .01)
            {
                string off = !string.IsNullOrWhiteSpace(clip.OffRaw)
                    ? AlphaStreamMerger.RewriteCommandDurationsForBpm(clip.OffRaw, clip.EndBpm, MainBpmAt(endMs))
                    : BuildDefaultOffCommand(clip);
                MainSlot(endMs).Commands.Add(off);
                sourceMap.Add(new(clip.LayerId, clip.Id, endMs, 0, clip.Command + ":Off"));
            }
        }

        // 3. 收集展开后的图案物件与每个图层的事件。
        var overlayDrafts = new List<(string LayerId, double MountMs, double Bpm, List<(double TimeMs, List<string> Commands, List<string> Notes)> Slots)>();
        var mainLayer = diff.Layers.FirstOrDefault(l => l.IsMain) ?? new AlphaLayer { Id = "layer_main", Name = "主谱", Role = "main" };

        var layerPatterns = diff.Patterns.GroupBy(p => p.LayerId).ToDictionary(g => g.Key, g => g.ToList());
        var layerCurves = diff.Automations.GroupBy(a => a.LayerId).ToDictionary(g => g.Key, g => g.ToList());

        void EmitLayerCurves(string layerId, Action<double, string> addCmd, Func<double, double> bpmAt)
        {
            if (!layerCurves.TryGetValue(layerId, out var curves)) return;
            foreach (var curve in curves)
            {
                var pts = curve.Points.OrderBy(p => p.TimeMs).ToList();
                string cmdName = curve.Live && curve.Command is "COLOR" or "SIZE" or "ALPHA" or "ANGLE"
                    ? curve.Command + "V" : curve.Command;
                string prefix = string.IsNullOrWhiteSpace(curve.Target) ? "" : curve.Target.Trim() + "=";
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = pts[i];
                    if (i + 1 < pts.Count && !p.Easing.Equals("step", StringComparison.OrdinalIgnoreCase) && pts[i + 1].TimeMs > p.TimeMs + .5)
                    {
                        double durSec = Math.Round((pts[i + 1].TimeMs - p.TimeMs) / 1000d, 6);
                        string durText = Chart.Number(durSec);
                        string easing = p.Easing.ToLowerInvariant();
                        string powerArg = easing is "easein" or "easeout" or "easeinout" && MathF.Abs(p.Power - 2f) > .001f
                            ? "," + Chart.Number(Math.Round(p.Power, 3)) : "";
                        addCmd(p.TimeMs, $"<{cmdName}*{prefix}({p.Value},{pts[i + 1].Value},{durText},{easing}{powerArg})>");
                    }
                    else
                    {
                        addCmd(p.TimeMs, $"<{cmdName}*{prefix}{p.Value}>");
                    }
                }
            }
        }

        // 主谱图层写入主谱槽位；带内联 Overrides 的音符拆出为微流，随后由 AutoPack 自动合并优化！
        EmitLayerCurves(mainLayer.Id, (ms, raw) => MainSlot(ms).Commands.Add(raw), MainBpmAt);
        foreach (var cmd in mainLayer.Commands)
        {
            if (IsCoveredByAutomation(cmd.Raw, layerCurves.GetValueOrDefault(mainLayer.Id))) continue;
            MainSlot(cmd.TimeMs).Commands.Add(AlphaStreamMerger.RewriteCommandDurationsForBpm(cmd.Raw, cmd.Bpm, MainBpmAt(cmd.TimeMs)));
        }
        foreach (var note in mainLayer.Notes)
        {
            if (note.Overrides is { HasAny: true } ov)
            {
                overlayDrafts.Add(BuildInlineOverrideDraft(mainLayer.Id, note, ov, MainBpmAt(note.TimeMs)));
                sourceMap.Add(new(mainLayer.Id, note.Id, note.TimeMs, -1, "InlineOverride"));
                continue;
            }
            MainSlot(note.TimeMs).Notes.Add(AlphaStreamMerger.RewriteNoteDurationsForBpm(note.Raw, note.Bpm, MainBpmAt(note.TimeMs)));
            sourceMap.Add(new(mainLayer.Id, note.Id, note.TimeMs, 0, "Note"));
        }
        if (layerPatterns.TryGetValue(mainLayer.Id, out var mainPats))
        {
            foreach (var pat in mainPats)
                foreach (var (ms, raw) in ExpandPattern(pat))
                    MainSlot(ms).Notes.Add(AlphaStreamMerger.RewriteNoteDurationsForBpm(raw, pat.Bpm, MainBpmAt(ms)));
        }

        // 其余具名图层 → 构造独立草稿流（随后统一走 AutoPack 合并打包）。
        foreach (var layer in diff.Layers.Where(l => !l.IsMain))
        {
            var slotDict = new SortedDictionary<long, (double TimeMs, List<string> Commands, List<string> Notes)>();
            (double TimeMs, List<string> Commands, List<string> Notes) Slot(double ms)
            {
                long key = (long)Math.Round(ms * 1000);
                if (!slotDict.TryGetValue(key, out var entry))
                    slotDict[key] = entry = (ms, [], []);
                return entry;
            }

            double mountMs = layer.Notes.Count > 0
                ? Math.Min(layer.StartMs, layer.Notes.Min(n => n.TimeMs))
                : layer.Commands.Count > 0 ? Math.Min(layer.StartMs, layer.Commands.Min(c => c.TimeMs)) : layer.StartMs;
            double mountBpm = layer.SyncBpm ? MainBpmAt(mountMs) : layer.Tempos.FirstOrDefault()?.Bpm ?? MainBpmAt(mountMs);

            EmitLayerCurves(layer.Id, (ms, raw) => Slot(ms).Commands.Add(raw), _ => mountBpm);
            foreach (var cmd in layer.Commands)
            {
                if (IsCoveredByAutomation(cmd.Raw, layerCurves.GetValueOrDefault(layer.Id))) continue;
                Slot(cmd.TimeMs).Commands.Add(AlphaStreamMerger.RewriteCommandDurationsForBpm(cmd.Raw, cmd.Bpm, mountBpm));
            }
            foreach (var note in layer.Notes)
            {
                if (note.Overrides is { HasAny: true } ov)
                {
                    overlayDrafts.Add(BuildInlineOverrideDraft(layer.Id, note, ov, MainBpmAt(note.TimeMs)));
                    continue;
                }
                Slot(note.TimeMs).Notes.Add(AlphaStreamMerger.RewriteNoteDurationsForBpm(note.Raw, note.Bpm, mountBpm));
            }
            if (layerPatterns.TryGetValue(layer.Id, out var pats))
            {
                foreach (var pat in pats)
                    foreach (var (ms, raw) in ExpandPattern(pat))
                        Slot(ms).Notes.Add(AlphaStreamMerger.RewriteNoteDurationsForBpm(raw, pat.Bpm, mountBpm));
            }

            if (slotDict.Count > 0)
                overlayDrafts.Add((layer.Id, mountMs, mountBpm, slotDict.Values.ToList()));
        }

        // 4. 生成基础标准 Simai 主干 + 挂载各草稿流。
        string rawStandard = EmitMainAndOverlays(firstMs, tempos, mainSlots, overlayDrafts);
        var codec = new Codec();
        var baselineChart = codec.Parse(rawStandard, firstMs);
        if (baselineChart.Errors.Count > 0)
            throw new FormatException("编译阶段生成了无效语法：" + baselineChart.Errors[0].Message);

        // 5. 若开启多叠加流自动合并优化，执行 AutoPack 与等价门禁。
        StreamMergeResult? pack = null;
        string finalBody = rawStandard;
        EquivalenceReport? verification = null;
        if (project.CompileOptions.PackStreams && (baselineChart.Alpha?.Streams.Length ?? 0) > 0)
        {
            var opts = new StreamMergeOptions
            {
                PackDisjointStreams = true,
                TypeLiftNoise = project.CompileOptions.TypeLiftNoise,
                TypeLiftSingleType = project.CompileOptions.TypeLiftSingleType,
                MergeGlobalOnlyToMain = project.CompileOptions.MergeGlobalOnlyToMain,
                MergeSameState = project.CompileOptions.MergeSameState,
                VerifyEquivalence = project.CompileOptions.VerifyEquivalence
            };
            pack = AlphaStreamMerger.AutoPack(rawStandard, baselineChart, firstMs, opts);
            finalBody = pack.CompiledBody;
            verification = pack.Verification;
        }
        else if (project.CompileOptions.VerifyEquivalence)
        {
            verification = new(true, [], baselineChart.Notes.Count, baselineChart.Alpha?.Tokens.Count ?? 0);
        }

        var finalChart = finalBody == rawStandard ? baselineChart : codec.Parse(finalBody, firstMs);
        string sha = CompanionStore.ComputeSha256(finalBody);
        diff.CompiledSha256 = sha;

        return new(finalBody, sha, diff.Layers.Count, finalChart.Alpha?.Streams.Length ?? 0, sourceMap, pack, verification);
    }

    public static List<(double TimeMs, string Raw)> ExpandPattern(AlphaPatternBlock pat)
    {
        var result = new List<(double, string)>();
        int count = Math.Clamp(pat.Count, 1, 256);
        double stepMs = AlphaCommandGrammar.TryParseDuration(pat.StepBeat, (float)pat.Bpm, out float sec) && sec > 0
            ? sec * 1000d
            : 60000d / Math.Max(1, pat.Bpm) / 4d;
        for (int i = 0; i < count; i++)
        {
            string raw = pat.RotateStep == 0
                ? pat.TemplateRaw
                : string.Join("/", pat.TemplateRaw.Split('/').Select(part => Edits.Transform(part.Trim(), i * pat.RotateStep, false)));
            result.Add((pat.StartMs + i * stepMs, raw));
        }
        return result;
    }

    static (string LayerId, double MountMs, double Bpm, List<(double TimeMs, List<string> Commands, List<string> Notes)> Slots)
        BuildInlineOverrideDraft(string layerId, AlphaLayerNote note, AlphaNoteOverrides ov, double mountBpm)
    {
        var cmds = new List<string>();
        string suffix = ov.Live ? "V" : "";
        if (!string.IsNullOrWhiteSpace(ov.Color)) cmds.Add($"<COLOR{suffix}*{ov.Color.TrimStart('#')}>");
        if (ov.Alpha is { } a) cmds.Add($"<ALPHA{suffix}*{Chart.Number(Math.Clamp(a, 0, 1))}>");
        if (!string.IsNullOrWhiteSpace(ov.Size)) cmds.Add($"<SIZE{suffix}*{ov.Size}>");
        if (ov.Angle is { } ang) cmds.Add($"<ANGLE{suffix}*{Chart.Number(ang)}>");
        if (ov.Hs is { } hs) cmds.Add($"<HS*{Chart.Number(hs)}>");
        if (ov.Sv is { } sv) cmds.Add($"<SV*{Chart.Number(sv)}>");
        if (ov.Spawn is { } sp) cmds.Add($"<SPAWN*{Chart.Number(sp)}>");
        if (ov.Destroy is { } ds) cmds.Add($"<DESTROY*{Chart.Number(ds)}>");
        if (!string.IsNullOrWhiteSpace(ov.Bounce)) cmds.Add($"<BOUNCE*{ov.Bounce}>");
        if (ov.Fake is { } fk) cmds.Add($"<FAKE*{(fk ? "True" : "False")}>");
        string rawNote = AlphaStreamMerger.RewriteNoteDurationsForBpm(note.Raw, note.Bpm, mountBpm);
        return (layerId, note.TimeMs, mountBpm, [(note.TimeMs, cmds, [rawNote])]);
    }

    static string BuildDefaultOffCommand(AlphaSpanClip clip)
    {
        string name = clip.Command.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(clip.FadeOut))
            return $"<{name}*(False)>";
        return $"<{name}*(False,{clip.FadeOut})>";
    }

    static bool IsCoveredByAutomation(string raw, List<AlphaAutomationCurve>? curves)
    {
        if (curves == null || curves.Count == 0 || !raw.StartsWith('<')) return false;
        int star = raw.IndexOf('*');
        if (star < 2) return false;
        string name = raw[1..star].Trim().ToUpperInvariant();
        string body = raw[(star + 1)..^1].Trim();
        if (body.Contains('=')) return false;
        bool live = name.EndsWith('V') && name != "SV";
        string baseCmd = live ? name[..^1] : name;
        return curves.Any(c => c.Command.Equals(baseCmd, StringComparison.OrdinalIgnoreCase) && c.Live == live && c.Target == "");
    }

    static string EmitMainAndOverlays(double firstMs, List<AlphaTempoPoint> tempos,
        SortedDictionary<long, (double TimeMs, List<string> Directives, List<string> Commands, List<string> Notes)> mainSlots,
        List<(string LayerId, double MountMs, double Bpm, List<(double TimeMs, List<string> Commands, List<string> Notes)> Slots)> overlays)
    {
        // 把所有变速点和叠加流挂载点也纳入主谱时间轴节点。
        var allTimes = new SortedSet<long> { (long)Math.Round(firstMs * 1000) };
        foreach (var k in mainSlots.Keys) allTimes.Add(k);
        foreach (var t in tempos) allTimes.Add((long)Math.Round(t.TimeMs * 1000));
        foreach (var o in overlays) allTimes.Add((long)Math.Round(o.MountMs * 1000));

        var tempoMap = tempos.GroupBy(t => (long)Math.Round(t.TimeMs * 1000)).ToDictionary(g => g.Key, g => g.Last());
        var overlayMap = overlays.GroupBy(o => (long)Math.Round(o.MountMs * 1000)).ToDictionary(g => g.Key, g => g.ToList());

        var sb = new StringBuilder();
        double bpm = tempos[0].Bpm;
        sb.Append('(').Append(Chart.Number(bpm)).Append(')');
        string currentDiv = "";
        var ordered = allTimes.ToArray();
        double cursor = firstMs;

        for (int i = 0; i < ordered.Length; i++)
        {
            long key = ordered[i];
            double ms = mainSlots.TryGetValue(key, out var slot) ? slot.TimeMs
                : tempoMap.TryGetValue(key, out var tp) ? tp.TimeMs
                : overlayMap.TryGetValue(key, out var ovList) ? ovList[0].MountMs
                : key / 1000d;

            if (ms > cursor + .0005)
            {
                double delta = ms - cursor;
                var gap = Codec.BeatGap(delta, bpm, "#" + Chart.Number(Math.Round(delta / 1000d, 9)));
                if (gap.Commas.Length > 4)
                {
                    string secDiv = "#" + Chart.Number(Math.Round(delta / 1000d, 9));
                    if (currentDiv != secDiv) { sb.Append('{').Append(secDiv).Append('}'); currentDiv = secDiv; }
                    sb.Append(',');
                }
                else
                {
                    if (gap.Division != currentDiv) sb.Append(gap.Grid);
                    sb.Append(gap.Commas);
                    currentDiv = gap.EndDivision;
                }
                cursor = ms;
            }

            if (tempoMap.TryGetValue(key, out var nextTempo) && (i > 0 || Math.Abs(nextTempo.Bpm - bpm) > .0001))
            {
                bpm = nextTempo.Bpm;
                sb.Append('\n').Append('(').Append(Chart.Number(bpm)).Append(')');
            }

            if (slot.Directives is { Count: > 0 })
                foreach (var dir in slot.Directives) sb.Append('\n').Append(dir).Append('\n');

            if (overlayMap.TryGetValue(key, out var mounted))
            {
                foreach (var ov in mounted)
                {
                    string block = AlphaStreamMerger.BuildCompactOverlayBlock(ms, bpm, ov.Slots);
                    sb.Append('\n').Append(block).Append('\n');
                }
            }

            double nextMs = i + 1 < ordered.Length
                ? (mainSlots.TryGetValue(ordered[i + 1], out var ns) ? ns.TimeMs : ordered[i + 1] / 1000d)
                : ms + 60000d / bpm;
            double stepMs = Math.Max(.001, nextMs - ms);
            var step = Codec.BeatGap(stepMs, bpm, "#" + Chart.Number(Math.Round(stepMs / 1000d, 9)));
            string cellDiv = step.Commas.Length == 1
                ? step.Division
                : "#" + Chart.Number(Math.Round(stepMs / 1000d, 9));
            if (cellDiv != currentDiv)
            {
                sb.Append('{').Append(cellDiv).Append('}');
                currentDiv = cellDiv;
            }

            if (slot.Commands is { Count: > 0 })
                foreach (var cmd in slot.Commands) sb.Append(cmd);

            if (slot.Notes is { Count: > 0 })
                sb.Append(string.Join("/", slot.Notes));

            sb.Append(',');
            cursor = ms + stepMs;
        }

        sb.Append("\nE");
        return sb.ToString();
    }
}
