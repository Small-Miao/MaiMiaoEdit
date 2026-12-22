using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    AlphaProject? companion;
    AlphaCompileResult? lastCompileResult;
    readonly HashSet<int> lockedStreams = [];
    readonly HashSet<int> mutedStreams = [];

    AlphaDifficultyProject? ActiveCompanion => companion?.ForLevel(doc.Level);
    bool CompanionActive => ActiveCompanion != null;

    string LayerDisplayName(int streamId)
    {
        if (streamId == allStreams) return "全部";
        var layer = ActiveCompanion?.Layers.FirstOrDefault(l =>
            streamId == 0 ? l.IsMain : l.SourceStreamIndex == streamId);
        if (layer != null && !string.IsNullOrWhiteSpace(layer.Name)) return layer.Name;
        return streamId == 0 ? "主谱" : "叠加流 " + streamId;
    }

    string LayerColour(int streamId)
    {
        var layer = ActiveCompanion?.Layers.FirstOrDefault(l =>
            streamId == 0 ? l.IsMain : l.SourceStreamIndex == streamId);
        return layer?.Color is { Length: 6 } c ? c : cyan;
    }

    bool IsStreamLocked(int streamId)
    {
        if (lockedStreams.Contains(streamId)) return true;
        var layer = ActiveCompanion?.Layers.FirstOrDefault(l =>
            streamId == 0 ? l.IsMain : l.SourceStreamIndex == streamId);
        return layer?.Locked == true;
    }

    void EnsureCompanion(bool toast = true)
    {
        companion ??= new AlphaProject();
        if (companion.ForLevel(doc.Level) != null) return;
        double firstMs = (double)doc.FirstMilliseconds(doc.Level);
        companion.Difficulties[doc.Level] = AlphaDecompiler.FromChart(chart, body, firstMs);
        if (toast) Msg("已启用伴随工程（maidata.mme），保存时将自动编译标准 maidata.txt");
    }

    void SyncCompanionLayersFromChart()
    {
        if (ActiveCompanion is not { } diff || chart.Errors.Count > 0) return;
        string sha = CompanionStore.ComputeSha256(body);
        if (diff.CompiledSha256 == sha) return;
        // 保留既有图层名称、配色、锁定与分组，更新标准快照与哈希。
        var fresh = AlphaDecompiler.FromChart(chart, body, (double)doc.FirstMilliseconds(doc.Level));
        foreach (var layer in fresh.Layers)
        {
            var old = diff.Layers.FirstOrDefault(l =>
                layer.IsMain ? l.IsMain : l.SourceStreamIndex == layer.SourceStreamIndex);
            if (old == null) continue;
            layer.Name = old.Name;
            layer.Group = old.Group;
            layer.Color = old.Color;
            layer.Locked = old.Locked;
            layer.Visible = old.Visible;
            layer.Solo = old.Solo;
            layer.SyncBpm = old.SyncBpm;
        }
        fresh.Patterns.AddRange(diff.Patterns);
        companion!.Difficulties[doc.Level] = fresh;
    }

    void CommitCompanion(AlphaDifficultyProject diff, string? notice = null)
    {
        companion ??= new AlphaProject();
        companion.Difficulties[doc.Level] = diff;
        double firstMs = (double)doc.FirstMilliseconds(doc.Level);
        var result = AlphaCompiler.Compile(diff, companion, firstMs);
        lastCompileResult = result;
        Commit(result.StandardBody);
        Msg(notice ?? ("已编译 · " + result.StatusSummary));
    }

    void RenameLayer(int streamId)
    {
        EnsureCompanion(false);
        var diff = ActiveCompanion!;
        var layer = diff.Layers.FirstOrDefault(l => streamId == 0 ? l.IsMain : l.SourceStreamIndex == streamId);
        if (layer == null) return;
        Input("重命名图层（保存至 maidata.mme）", layer.Name, name =>
        {
            string trimmed = name.Trim();
            if (trimmed.Length == 0) throw new FormatException("图层名不能为空");
            layer.Name = trimmed;
            Msg("图层已命名为 " + trimmed);
        });
    }

    void ToggleLayerLock(int streamId)
    {
        bool next = !IsStreamLocked(streamId);
        if (next) lockedStreams.Add(streamId);
        else lockedStreams.Remove(streamId);
        var layer = ActiveCompanion?.Layers.FirstOrDefault(l => streamId == 0 ? l.IsMain : l.SourceStreamIndex == streamId);
        if (layer != null) layer.Locked = next;
        Msg(LayerDisplayName(streamId) + (next ? " 已锁定画布写入" : " 已解锁"));
    }

    void MergeStreamToMain(int streamId)
    {
        if (streamId <= 0 || chart.Alpha == null || streamId > chart.Alpha.Streams.Length) return;
        double firstMs = (double)doc.FirstMilliseconds(doc.Level);
        var conflicts = AlphaStreamMerger.AnalyzeMerge(chart, [streamId], 0);
        if (conflicts.Count == 0)
        {
            var result = AlphaStreamMerger.MergeStreams(body, chart, firstMs, [streamId], 0);
            Commit(result.CompiledBody);
            if (composeStream == streamId) ChooseStream(0);
            Msg("合并完成 · " + result.Summary);
            return;
        }
#if !WEB
        var d = Popup("合并存在状态冲突", 560, 340);
        d.Caption($"将 {LayerDisplayName(streamId)} 合入主谱时检测到 {conflicts.Count} 处冲突：", 26, 98, 16, bright, true);
        int y = 136;
        foreach (var c in conflicts.Take(4))
        {
            d.Caption($"• [{Stamp(c.TimeMs)}] {c.Kind}：{c.Description}", 26, y, 14, gold);
            y += 28;
        }
        d.Caption("直接强制合并可能改变部分音符外观或流速，确认后仍可 Ctrl+Z 撤销。", 26, 250, 14, muted);
        d.Actions("强制合并", () =>
        {
            d.Close();
            var forced = AlphaStreamMerger.MergeStreams(body, chart, firstMs, [streamId], 0,
                new() { ForceOnConflict = true, VerifyEquivalence = false });
            Commit(forced.CompiledBody);
            if (composeStream == streamId) ChooseStream(0);
            Msg("已强制合并 · " + forced.Summary);
        });
#else
        Msg(conflicts[0].Description);
#endif
    }

    void ExtractSelectionToStream()
    {
        if (selected.Count == 0) { Msg("请先选择要提取的物件"); return; }
        double firstMs = (double)doc.FirstMilliseconds(doc.Level);
        int beforeCount = chart.Alpha?.Streams.Length ?? 0;
        string next = AlphaStreamMerger.ExtractToStream(body, chart, firstMs, selected.ToArray());
        Commit(next);
        int afterCount = chart.Alpha?.Streams.Length ?? 0;
        if (afterCount > beforeCount) ChooseStream(afterCount);
        Msg($"已提取 {selected.Count} 颗物件至叠加流 {afterCount}");
    }

    void ApplySelectionAlphaOverride(string label, Action<AlphaNoteOverrides> apply)
    {
        if (selected.Count == 0) return;
        EnsureCompanion(false);
        SyncCompanionLayersFromChart();
        var diff = ActiveCompanion!;
        var targets = selected.ToArray();
        int matched = 0;
        foreach (var note in targets)
        {
            var layer = diff.Layers.FirstOrDefault(l =>
                note.Stream == 0 ? l.IsMain : l.SourceStreamIndex == note.Stream);
            var item = layer?.Notes.FirstOrDefault(n =>
                Math.Abs(n.TimeMs - note.Time) < .08 && n.Raw == note.Raw);
            if (item == null) continue;
            item.Overrides ??= new();
            apply(item.Overrides);
            matched++;
        }
        if (matched == 0) { Msg("未能在工程模型中定位所选物件"); return; }
        CommitCompanion(diff, $"已为 {matched} 颗物件应用 {label} 并自动编译");
    }

    void ShowSelectionAlphaMenu()
    {
        if (selected.Count == 0) return;
        string[] quickColors = ["FF4466", "FFB35D", "FFE751", "7CF78F", "66FFCC", "6BCFFF", "A38BFF", "FFFFFF"];
        ShowPopup($"选区 Alpha 效果 · {selected.Count} 物件", [
            new("设为假物件 (FAKE)", () => ApplySelectionAlphaOverride("FAKE", ov => ov.Fake = true), "MME"),
            new("局部染色 (COLOR) ›", () => ShowPopup("选择颜色", quickColors.Select(c =>
                new Option("#" + c, () => ApplySelectionAlphaOverride("COLOR " + c, ov => ov.Color = c))), mouse)),
            new("局部流速 (HS)…", () => NumberDialog("局部物件流速 HS", .5, v =>
                ApplySelectionAlphaOverride($"HS {v:0.##}", ov => ov.Hs = (float)v))),
            new("局部不透明度 (ALPHA)…", () => NumberDialog("局部不透明度 0–1", .5, v =>
                ApplySelectionAlphaOverride($"ALPHA {v:0.##}", ov => ov.Alpha = (float)Math.Clamp(v, 0, 1)))),
            new("局部缩放 (SIZE)…", () => NumberDialog("局部缩放倍率", 1.25, v =>
                ApplySelectionAlphaOverride($"SIZE {v:0.##}", ov => ov.Size = Number(v)))),
            new("局部出生半径 (SPAWN)…", () => NumberDialog("出生半径（默认 1.225，负值反飞）", -4.8, v =>
                ApplySelectionAlphaOverride($"SPAWN {v:0.##}", ov => ov.Spawn = (float)v))),
            new("切换 D 键 (1 ↔ 1d)", ToggleSelectedDKey, "半键"),
            new("提取到独立叠加流", ExtractSelectionToStream, "拆流")
        ], mouse);
    }

    void ToggleSelectedDKey()
    {
        Transform(n =>
        {
            if (n.Touch || n.Noise || n.Lane is < 1 or > 8) return n.Raw;
            if (n.DKey && n.Raw.Length >= 2 && n.Raw[1] == 'd')
                return n.Raw[0] + n.Raw[2..];
            return n.Raw[0] + "d" + n.Raw[1..];
        });
    }

    void ResetAllActiveFiltersAtPlayhead()
    {
        if (chart.Alpha == null) { Msg("当前谱面没有活跃滤镜"); return; }
        double at = Snap(Time);
        var active = new Dictionary<string, AlphaToken>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in chart.Alpha.Tokens.Where(t => t.Time <= at + .001 && t.Command is { category: AlphaCommandCategory.Filter or AlphaCommandCategory.Display })
            .OrderBy(t => t.Time).ThenBy(t => t.Position))
        {
            var firstArg = AlphaArgument.Parse(t.Raw).FirstOrDefault()?.Value ?? "";
            if (firstArg.Equals("true", StringComparison.OrdinalIgnoreCase))
                active[t.Name] = t;
            else if (firstArg.Equals("false", StringComparison.OrdinalIgnoreCase) || firstArg.Equals("default", StringComparison.OrdinalIgnoreCase))
                active.Remove(t.Name);
        }
        if (active.Count == 0) { Msg("当前播放位置没有未关闭的滤镜或显示开关"); return; }
        string batch = string.Concat(active.Values.OrderBy(t => t.Position).Select(t =>
            t.Name.Equals("FLIP", StringComparison.OrdinalIgnoreCase) || t.Name.Equals("SHAKE", StringComparison.OrdinalIgnoreCase)
                ? $"<{t.Name}*(False)>"
                : $"<{t.Name}*(False,4:1)>"));
        string next = AlphaEditing.Write(body, chart, at, 0, batch);
        Commit(next);
        Msg($"已在 {Stamp(at)} 一键复位 {active.Count} 项活跃状态");
    }

    void ApplyMacroPreset(AlphaMacroPreset preset, double? at = null)
    {
        if (preset.Events.Count == 0) return;
        double start = at ?? Snap(Time);
        double firstMs = (double)doc.FirstMilliseconds(doc.Level);
        string updated = body;
        var created = new List<(string Raw, double Time, int Stream)>();
        foreach (var ev in preset.Events.OrderBy(e => e.OffsetMs))
        {
            double t = start + ev.OffsetMs;
            var cur = new Codec().Parse(updated, firstMs);
            updated = AlphaEditing.Write(updated, cur, t, 0, ev.Raw);
            created.Add((ev.Raw, t, 0));
        }
        if (page == 3) CommitDesign(updated, created);
        else Commit(updated);
        Msg($"已插入演出宏「{preset.Name}」（{preset.Events.Count} 条事件）");
    }

    void SaveSelectionAsMacro()
    {
        if (designSelection.Count == 0) { Msg("请先在 Design 选择要保存为宏的事件"); return; }
        EnsureCompanion(false);
        var items = WithMediaEnds(designSelection).OrderBy(t => t.Time).ThenBy(t => t.Position).ToArray();
        double minTime = items[0].Time;
        Input("保存为演出宏（写入 maidata.mme）", $"演出预设 {companion!.Presets.Count + 1}", name =>
        {
            string trimmed = name.Trim();
            if (trimmed.Length == 0) throw new FormatException("宏名称不能为空");
            companion.Presets.Add(new()
            {
                Id = "macro_" + Guid.NewGuid().ToString("N")[..8],
                Name = trimmed,
                Category = "工程宏",
                Events = items.Select(t => new AlphaMacroEvent { OffsetMs = Math.Round(t.Time - minTime, 3), Raw = t.Raw }).ToList()
            });
            Msg($"已保存宏「{trimmed}」（{items.Length} 条事件）");
        });
    }

    IReadOnlyList<AlphaMacroPreset> AllMacroPresets =>
        companion == null || companion.Presets.Count == 0
            ? AlphaMacroPreset.BuiltIns
            : [.. companion.Presets, .. AlphaMacroPreset.BuiltIns];

#if !WEB
    void LoadCompanionForCurrent(string? chartPath)
    {
        lastCompileResult = null;
        lockedStreams.Clear();
        mutedStreams.Clear();
        companion = CompanionStore.TryLoadForChart(chartPath, out var error);
        if (error != null)
        {
            Msg("maidata.mme 读取失败，已按标准谱面打开：" + error);
            return;
        }
        if (companion == null) return;
        CheckCompanionSyncPrompt();
    }

    void CheckCompanionSyncPrompt()
    {
        if (companion == null) return;
        var state = CompanionStore.CheckSync(companion, doc.Level, body);
        if (state == CompanionSyncState.Synced)
        {
            Msg("已载入伴随工程 maidata.mme");
            return;
        }
        if (state != CompanionSyncState.ExternalModified) return;
        var d = Popup("检测到 maidata.txt 被外部修改", 610, 320);
        d.Caption("当前难度的标准正文与 maidata.mme 上次编译指纹不一致。", 28, 102, 16, bright, true);
        d.Caption("请选择同步方式：", 28, 138, 15, muted);
        d.Caption("• 「以标准谱重建」：从当前 maidata.txt 重新反编译本难度工程（推荐）", 28, 174, 15, bright);
        d.Caption("• 「沿用 .mme 工程」：立即以伴随工程重新编译覆盖内存正文", 28, 206, 15, bright);
        var keepBtn = new StudioButton
        {
            Position = new(28, 250), Size = new(200, 42), BackgroundColour = Col(EditorTheme.Button),
            Action = () =>
            {
                d.Close();
                if (ActiveCompanion is { } diff) CommitCompanion(diff, "已恢复 maidata.mme 工程并重新编译");
            }
        };
        keepBtn.Set("沿用 .mme 工程", 15, 190, false);
        d.Card.Add(keepBtn);
        d.Actions("以标准谱重建", () =>
        {
            d.Close();
            double firstMs = (double)doc.FirstMilliseconds(doc.Level);
            companion.Difficulties[doc.Level] = AlphaDecompiler.FromChart(chart, body, firstMs);
            Msg("已从标准 maidata.txt 重建本难度工程");
        });
    }

    void SaveCompanionForChart(string chartPath)
    {
        if (companion == null) return;
        SyncCompanionLayersFromChart();
        CompanionStore.SaveAtomicForChart(chartPath, companion);
    }

    void ShowAutoPackDialog()
    {
        if (chart.Alpha == null || chart.Alpha.Streams.Length == 0)
        {
            Msg("当前难度没有需要合并的叠加流");
            return;
        }
        bool packDisjoint = companion?.CompileOptions.PackStreams ?? true;
        bool typeLiftNoise = companion?.CompileOptions.TypeLiftNoise ?? true;
        bool mergeGlobal = companion?.CompileOptions.MergeGlobalOnlyToMain ?? true;
        bool mergeSame = companion?.CompileOptions.MergeSameState ?? true;

        var d = Popup("多叠加流智能合并与打包", 600, 420);
        d.Caption($"当前共 {chart.Alpha.Streams.Length} 条叠加流。合并前将自动运行逐物件语义等价门禁。", 28, 96, 15, muted);
        var previewLabel = d.Caption("", 28, 306, 16, cyan, true);

        StreamMergeOptions BuildOpts() => new()
        {
            PackDisjointStreams = packDisjoint,
            TypeLiftNoise = typeLiftNoise,
            MergeGlobalOnlyToMain = mergeGlobal,
            MergeSameState = mergeSame,
            VerifyEquivalence = true
        };

        void RefreshPreview()
        {
            try
            {
                var trial = AlphaStreamMerger.AutoPack(body, chart, (double)doc.FirstMilliseconds(doc.Level), BuildOpts());
                previewLabel.Text = "预计结果：" + trial.Summary;
            }
            catch (Exception ex)
            {
                previewLabel.Text = "预检提示：" + ex.Message;
            }
        }

        StudioButton ToggleRow(string text, int y, Func<bool> get, Action<bool> set)
        {
            var btn = new StudioButton { Position = new(28, y), Size = new(544, 38) };
            void Sync()
            {
                bool on = get();
                btn.BackgroundColour = Col(on ? EditorTheme.Current.Fill : EditorTheme.Button);
                btn.Set((on ? "✓  " : "○  ") + text, 15, 530, on);
            }
            btn.Action = () => { set(!get()); Sync(); RefreshPreview(); };
            Sync();
            d.Card.Add(btn);
            return btn;
        }

        ToggleRow("区间图着色打包（合并时间不重叠的叠加流，紧凑跳格防逗号爆炸）", 132, () => packDisjoint, v => packDisjoint = v);
        ToggleRow("噪域 Type-Lift（将单类型噪域流转为 blockarea= 定向规则合入主谱）", 178, () => typeLiftNoise, v => typeLiftNoise = v);
        ToggleRow("纯全局流回收（将不含物件的滤镜/字幕/媒体流直接提升至主谱）", 224, () => mergeGlobal, v => mergeGlobal = v);
        ToggleRow("同态并发合并（将无状态冲突的并行分轨流合为同格）", 270, () => mergeSame, v => mergeSame = v);
        RefreshPreview();

        d.Actions("执行无损合并", () =>
        {
            d.Close();
            var opts = BuildOpts();
            if (companion != null)
            {
                companion.CompileOptions.PackStreams = packDisjoint;
                companion.CompileOptions.TypeLiftNoise = typeLiftNoise;
                companion.CompileOptions.MergeGlobalOnlyToMain = mergeGlobal;
                companion.CompileOptions.MergeSameState = mergeSame;
            }
            var result = AlphaStreamMerger.AutoPack(body, chart, (double)doc.FirstMilliseconds(doc.Level), opts);
            if (result.CompiledBody == body) { Msg("叠加流已处于最优状态，无需改动"); return; }
            Commit(result.CompiledBody);
            ChooseStream(result.StreamsAfter > 0 ? allStreams : 0);
            Msg("合并完成 · " + result.Summary);
        });
    }

    void OpenAlphaPlusDialog()
    {
        EnsureCompanion(false);
        SyncCompanionLayersFromChart();
        var diff = ActiveCompanion!;
        string initial = AlphaPlusSyntax.Format(diff, companion);
        var d = Popup($"Alpha+ 编辑语法   /   {levels[doc.Level]}（保存自动编译标准 Simai）", 1120, 820);
        var buffer = new SimaiBuffer(initial, 0);
        var view = new CodeView(buffer, d, 1060, 560) { Position = new(30, 130) };
        d.Card.Add(view);
        d.InitialFocus = view;
        d.Caption("支持 @layer / @span / @curve / @repeat / 单音内联属性 1{color=FF4466, hs=0.5, fake}", 30, 96, 15, cyan);
        d.Status.Position = new(30, 710);
        d.Status.MaxWidth = 1060;
        d.Status.Colour = Col(gold);
        d.Actions("编译为标准 Simai 并应用", () =>
        {
            try
            {
                var parsed = AlphaPlusSyntax.Parse(buffer.Text, diff);
                d.Close();
                CommitCompanion(parsed);
            }
            catch (Exception ex)
            {
                d.Status.Text = ex.Message;
            }
        });
    }
#endif
}
