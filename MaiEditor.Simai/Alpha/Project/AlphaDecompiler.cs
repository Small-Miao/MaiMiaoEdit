using MajdataCore;

namespace MaiEditor;

// 将任意标准 Simai Alpha 谱面反编译为伴随工程语义 IR（AlphaDifficultyProject）。
// 自动配对 True/False 状态区间、提取过渡曲线并为叠加流生成可读图层名。
public static class AlphaDecompiler
{
    static readonly string[] layerPalette = ["66FFCC", "FF749F", "6BCFFF", "FFB35D", "A38BFF", "7CF78F", "FFE751"];

    public static AlphaDifficultyProject FromChart(Chart chart, string standardBody, double firstMs)
    {
        var diff = new AlphaDifficultyProject
        {
            CompiledSha256 = CompanionStore.ComputeSha256(standardBody),
            FirstMs = firstMs
        };

        foreach (var t in chart.Tempos)
            diff.BaseTempos.Add(new() { TimeMs = t.Time, Bpm = t.Bpm });
        if (diff.BaseTempos.Count == 0)
            diff.BaseTempos.Add(new() { TimeMs = firstMs, Bpm = 120 });

        if (chart.Alpha != null)
        {
            foreach (var dir in chart.Alpha.Tokens.Where(t => t.Stream == 0 && t.Command == null && t.Name != "叠加流"))
                diff.Directives.Add(new() { TimeMs = dir.Time, Raw = dir.Raw });
        }

        // 1. 构建主谱与所有叠加流图层。
        int streamCount = chart.Alpha?.Streams.Length ?? 0;
        var layerByStream = new Dictionary<int, AlphaLayer>();
        for (int s = 0; s <= streamCount; s++)
        {
            var notes = chart.Notes.Where(n => n.Stream == s).OrderBy(n => n.Time).ToList();
            double startMs = s == 0 ? firstMs : chart.Alpha!.Streams[s - 1].Time;
            var grid = s == 0 ? chart : AlphaEditing.Stream(chart, s);
            var layer = new AlphaLayer
            {
                Id = s == 0 ? "layer_main" : "layer_" + s,
                Role = s == 0 ? "main" : "overlay",
                Color = layerPalette[s % layerPalette.Length],
                StartMs = startMs,
                SyncBpm = s == 0 || !chart.Alpha!.OverlayTempos.Any(t => t.Stream == s),
                SourceStreamIndex = s
            };
            if (s > 0 && chart.Alpha != null)
            {
                foreach (var ot in chart.Alpha.OverlayTempos.Where(t => t.Stream == s))
                    layer.Tempos.Add(new() { TimeMs = ot.Time, Bpm = ot.Bpm });
            }
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                layer.Notes.Add(new()
                {
                    Id = $"n_{s}_{i + 1}",
                    TimeMs = n.Time,
                    Bpm = grid.At(n.Time).Bpm,
                    Raw = n.Raw
                });
            }
            layer.Name = GuessLayerName(s, notes, chart.Alpha);
            if (notes.Count > 0 && notes.All(n => n.Noise)) layer.TypeHint = "blockarea";
            layerByStream[s] = layer;
            diff.Layers.Add(layer);
        }

        if (chart.Alpha == null) return diff;

        // 2. 配对全局状态事件（滤镜 / 显示 / 媒体 / 字幕）进入 Clips；其余指令归入各自图层。
        var allCmds = chart.Alpha.Tokens
            .Where(t => t.Command != null)
            .OrderBy(t => t.Time).ThenBy(t => t.Position)
            .ToList();

        var openSpans = new Dictionary<(string Cmd, int Stream), AlphaSpanClip>();
        int clipId = 0;

        foreach (var token in allCmds)
        {
            double bpm = AlphaEditing.EventBpm(chart, token);
            string layerId = layerByStream.TryGetValue(token.Stream, out var lyr) ? lyr.Id : "layer_main";
            bool isolated = AlphaStreamMerger.IsStreamIsolatedCommand(token);

            if (!isolated)
            {
                var args = AlphaArgument.Parse(token.Raw);
                string firstArg = args.FirstOrDefault()?.Value ?? "";
                bool isOn = firstArg.Equals("true", StringComparison.OrdinalIgnoreCase);
                bool isOff = firstArg.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                             firstArg.Equals("default", StringComparison.OrdinalIgnoreCase);
                bool isInstant = firstArg.Equals("instant", StringComparison.OrdinalIgnoreCase);
                var key = (token.Name.ToUpperInvariant(), token.Stream);

                if (isOff && openSpans.TryGetValue(key, out var open))
                {
                    open.Mode = "Span";
                    open.EndMs = token.Time;
                    open.EndBpm = bpm;
                    open.OffRaw = token.Raw;
                    open.FadeOut = args.FirstOrDefault(a => a.Kind == AlphaValueKind.Duration)?.Value;
                    openSpans.Remove(key);
                    continue;
                }

                var clip = new AlphaSpanClip
                {
                    Id = "c_" + (++clipId),
                    Command = token.Name,
                    Mode = isInstant ? "Instant" : isOn ? "Span" : "Step",
                    LayerId = layerId,
                    StartMs = token.Time,
                    StartBpm = bpm,
                    OnRaw = token.Raw,
                    FadeIn = args.FirstOrDefault(a => a.Kind == AlphaValueKind.Duration && a.Label == "过渡")?.Value
                };
                if (isInstant)
                {
                    var durArg = args.FirstOrDefault(a => a.Kind == AlphaValueKind.Duration);
                    if (durArg != null && AlphaCommandGrammar.TryParseDuration(durArg.Value, (float)bpm, out float sec))
                        clip.EndMs = token.Time + sec * 1000d;
                }
                else if (token.Name == "TEXT")
                {
                    var durArg = args.FirstOrDefault(a => a.Label == "持续");
                    if (durArg != null && AlphaCommandGrammar.TryParseDuration(durArg.Value, (float)bpm, out float sec) && sec > 0)
                        clip.EndMs = token.Time + sec * 1000d;
                }
                diff.Clips.Add(clip);
                if (isOn) openSpans[key] = clip;
                continue;
            }

            // 流内物件指令：保留在图层命令表（同时可提取自动化曲线供曲线轨编辑）。
            layerByStream[token.Stream].Commands.Add(new()
            {
                TimeMs = token.Time,
                Bpm = bpm,
                Raw = token.Raw
            });
        }

        // 3. 从图层命令提取 SV / HS / ALPHA(V) / SIZE(V) / ANGLE(V) 自动化曲线视图。
        ExtractAutomations(diff);
        return diff;
    }

    static string GuessLayerName(int stream, List<Note> notes, AlphaTimeline? alpha)
    {
        if (stream == 0) return "主谱";
        if (notes.Count == 0) return $"事件层 {stream}";
        if (notes.All(n => n.Noise)) return $"噪域层 {stream}";
        if (notes.All(n => n.Alpha?.isFake == true)) return $"演出层 {stream}";
        if (notes.All(n => n.Mine || n.Slides.Any(s => s.Mine))) return $"地雷层 {stream}";
        if (alpha != null && alpha.Scroll.Any(s => s.streamIndex == stream)) return $"变速层 {stream}";
        return $"叠加层 {stream}";
    }

    static void ExtractAutomations(AlphaDifficultyProject diff)
    {
        int curveId = 0;
        foreach (var layer in diff.Layers)
        {
            var grouped = new Dictionary<(string Cmd, string Target, bool Live), AlphaAutomationCurve>();
            foreach (var cmd in layer.Commands.OrderBy(c => c.TimeMs))
            {
                if (!cmd.Raw.StartsWith('<') || !cmd.Raw.EndsWith('>')) continue;
                int star = cmd.Raw.IndexOf('*');
                if (star < 2) continue;
                string name = cmd.Raw[1..star].Trim().ToUpperInvariant();
                if (name is not ("SV" or "HS" or "SPAWN" or "DESTROY" or "ALPHA" or "ALPHAV" or "SIZE" or "SIZEV" or "ANGLE" or "ANGLEV"))
                    continue;
                string body = cmd.Raw[(star + 1)..^1].Trim();
                if (body.Contains('=')) continue; // 多目标键值保留在图层命令表
                bool live = name.EndsWith('V') && name != "SV";
                string baseCmd = live ? name[..^1] : name;
                var key = (baseCmd, "", live);
                if (!grouped.TryGetValue(key, out var curve))
                {
                    grouped[key] = curve = new()
                    {
                        Id = "a_" + (++curveId),
                        LayerId = layer.Id,
                        Command = baseCmd,
                        Target = "",
                        Live = live
                    };
                }
                var args = AlphaArgument.Parse(cmd.Raw);
                if (args.Count >= 4 && args.Any(a => a.Label == "缓动"))
                {
                    string from = args[0].Value;
                    string to = args[1].Value;
                    string dur = args[2].Value;
                    string easing = args[3].Value;
                    float power = args.Count >= 5 && float.TryParse(args[4].Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float p) ? p : 2f;
                    double durMs = AlphaCommandGrammar.TryParseDuration(dur, (float)cmd.Bpm, out float sec) ? sec * 1000d : 0;
                    curve.Points.Add(new() { TimeMs = cmd.TimeMs, Bpm = cmd.Bpm, Value = from, Easing = easing, Power = power });
                    curve.Points.Add(new() { TimeMs = cmd.TimeMs + durMs, Bpm = cmd.Bpm, Value = to, Easing = "step" });
                }
                else
                {
                    curve.Points.Add(new() { TimeMs = cmd.TimeMs, Bpm = cmd.Bpm, Value = body, Easing = "step" });
                }
            }
            foreach (var curve in grouped.Values.Where(c => c.Points.Count > 0))
                diff.Automations.Add(curve);
        }
    }
}
