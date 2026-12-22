using MaiEditor;

internal static class AlphaProjectTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        Chart ParseOk(string text, double first = 0)
        {
            var c = codec.Parse(text, first);
            check(c.Errors.Count == 0, "解析无错: " + string.Join(" / ", c.Errors.Select(e => e.Message)));
            return c;
        }

        // 1. CompanionStore 路径、哈希与原子读写
        check(CompanionStore.CompanionPathFor(@"D:\song\maidata.txt").EndsWith("maidata.mme", StringComparison.OrdinalIgnoreCase),
            "maidata.txt 对应 maidata.mme");
        check(CompanionStore.CompanionPathFor(@"D:\song\custom.txt").EndsWith("custom.mme", StringComparison.OrdinalIgnoreCase),
            "自定义谱面名对应同名 .mme");
        check(CompanionStore.ComputeSha256("1,2,\r\nE") == CompanionStore.ComputeSha256("1,2,\nE"),
            "SHA-256 归一化换行一致");

        // 2. L1 手动合并：无状态同拍流合并到主谱 + 跨 BPM 显式保真
        string multiBpm = "(120){4}\n@*{8}(240)2h[4:1],3-6[4:1],*@1,4,5,6,E";
        var multiChart = ParseOk(multiBpm);
        var l1 = AlphaStreamMerger.MergeStreams(multiBpm, multiChart, 0, [1], 0);
        check(l1.StreamsBefore == 1 && l1.StreamsAfter == 0 && l1.Verification is { Passed: true },
            "L1 跨 BPM 叠加流无损合入主谱: " + l1.Summary);

        // 3. L1 冲突检测：同时间状态冲突与 each= 流内同押冲突
        string conflictSrc = "(120){4}\n@{4}<COLOR*FF0000>2,3,\n<COLOR*00FF00>1,4,E";
        var conflictChart = ParseOk(conflictSrc);
        var conflicts = AlphaStreamMerger.AnalyzeMerge(conflictChart, [1], 0);
        check(conflicts.Count > 0 && conflicts.Any(c => c.Kind == "状态冲突"), "检出重叠颜色状态冲突");

        string eachConflictSrc = "(120){4}\n@{4}<COLOR*each=FF0000>5,\n1,2,E";
        var eachChart = ParseOk(eachConflictSrc);
        var eachConflicts = AlphaStreamMerger.AnalyzeMerge(eachChart, [1], 0);
        check(eachConflicts.Any(c => c.Kind == "流内同押变化"), "检出 each= 流内同押漂移冲突");

        // 4. L2 智能打包 AutoPack：同拍 4 条平行无状态流 + 分散噪域流 + 纯全局流
        string packSrc = """
(190){16}
@{16}<TEXT*("INTRO",2:1)>,,
@{16}2?-5m[16:1],2?-5m[16:1],
@{16}4?-7m[16:1],4?-7m[16:1],
@{16}6?-1m[16:1],6?-1m[16:1],
@{16}8?-3m[16:1],8?-3m[16:1],
@{16}<HS*999>XC[16:2],,
1,2,3,4,5,6,7,8,
1,2,3,4,5,6,7,8,
@{16}<HS*999>XD1[16:1]/XE1[16:1],,
1,2,3,4,5,6,7,8,E
""";
        var packChart = ParseOk(packSrc);
        var packed = AlphaStreamMerger.AutoPack(packSrc, packChart, 0);
        check(packed.StreamsBefore == 7 && packed.StreamsAfter <= 1 && packed.Verification is { Passed: true },
            $"L2 智能打包 7 条流压缩至 {packed.StreamsAfter} 条且等价校验通过");

        // 5. L2 区间图着色打包：40 条互不重叠的带状态短流压缩至极少物理流
        var sb = new System.Text.StringBuilder("(120){4}\n");
        for (int i = 0; i < 40; i++)
        {
            string color = i % 2 == 0 ? "FF3366" : "33CCFF";
            sb.Append($"@*{{4}}<COLOR*{color}><HS*1.5>{(i % 8) + 1},*@\n");
            sb.Append(",,,,\n");
        }
        sb.Append("E");
        string manySrc = sb.ToString();
        var manyChart = ParseOk(manySrc);
        var manyPacked = AlphaStreamMerger.AutoPack(manySrc, manyChart, 0);
        check(manyPacked.StreamsBefore == 40 && manyPacked.StreamsAfter <= 2 && manyPacked.Verification is { Passed: true },
            $"L2 区间图着色将 40 条带状态流压缩为 {manyPacked.StreamsAfter} 条");

        // 6. 逆向操作：ExtractToStream（提取选区至独立流且保留状态快照）
        string extractSrc = "(120){4}<COLOR*FF6699>1,2,3,4,E";
        var extractChart = ParseOk(extractSrc);
        string extracted = AlphaStreamMerger.ExtractToStream(extractSrc, extractChart, 0, [extractChart.Notes[1], extractChart.Notes[2]]);
        var extractedChart = ParseOk(extracted);
        check((extractedChart.Alpha?.Streams.Length ?? 0) == 1 && EquivalenceVerifier.Verify(extractChart, extractedChart).Passed,
            "ExtractToStream 提取 2 颗音符至新流并保持视觉状态完全一致");

        // 7. 伴随工程 IR 编译：单音内联修饰 + Span 配对区间 + Automation 曲线 + Repeat 旋转噪域
        var proj = new AlphaProject();
        var diff = proj.GetOrCreate(5);
        diff.BaseTempos.Add(new() { TimeMs = 0, Bpm = 150 });
        diff.Layers.Add(new()
        {
            Id = "layer_main", Name = "主谱", Role = "main",
            Notes =
            [
                new() { Id = "n1", TimeMs = 0, Bpm = 150, Raw = "1", Overrides = new() { Color = "FF4466", Fake = true } },
                new() { Id = "n2", TimeMs = 0, Bpm = 150, Raw = "5" },
                new() { Id = "n3", TimeMs = 400, Bpm = 150, Raw = "3b" }
            ]
        });
        diff.Clips.Add(new()
        {
            Id = "c1", Command = "BLOOM", Mode = "Span", StartMs = 0, EndMs = 800,
            StartBpm = 150, EndBpm = 150, FadeIn = "8:1", FadeOut = "4:1",
            OnRaw = "<BLOOM*(True,0.8,8:1)>", OffRaw = "<BLOOM*(False,4:1)>"
        });
        diff.Automations.Add(new()
        {
            Id = "a1", LayerId = "layer_main", Command = "SV",
            Points =
            [
                new() { TimeMs = 0, Bpm = 150, Value = "1", Easing = "expoout", Power = 2 },
                new() { TimeMs = 400, Bpm = 150, Value = "0.5", Easing = "step" }
            ]
        });
        diff.Patterns.Add(new()
        {
            Id = "p1", LayerId = "layer_main", Kind = "NoiseRing", StartMs = 800, Bpm = 150,
            Count = 4, StepBeat = "16:1", RotateStep = 1, TemplateRaw = "XD1[16:1]"
        });

        var compiled = AlphaCompiler.Compile(diff, proj);
        var compiledChart = ParseOk(compiled.StandardBody);
        check(compiledChart.Notes.Count == 7, $"伴随工程编译产出 7 物件（含 4 颗旋转噪域），实际 {compiledChart.Notes.Count}");
        check(compiledChart.Notes.Count(n => n.Alpha?.isFake == true && !n.Noise) == 1, "单音内联 fake 仅作用于 1 键，不影响同拍 5 键");
        check(compiledChart.Alpha!.Effects.Count == 2 && compiledChart.Alpha.Scroll.Count >= 1, "Span 自动生成起止双指令，Automation 自动降级为 SV 曲线");
        check(CompanionStore.CheckSync(proj, 5, compiled.StandardBody) == CompanionSyncState.Synced, "编译后哈希处于同步态");
        check(CompanionStore.CheckSync(proj, 5, compiled.StandardBody + " ") == CompanionSyncState.Synced &&
              CompanionStore.CheckSync(proj, 5, compiled.StandardBody.Replace("3b", "3x")) == CompanionSyncState.ExternalModified,
            "外部修改正文准确触发 ExternalModified");

        // 8. AlphaDecompiler + AlphaPlusSyntax 双向往返
        var decompiled = AlphaDecompiler.FromChart(compiledChart, compiled.StandardBody, 0);
        check(decompiled.Clips.Any(c => c.Command == "BLOOM" && c.Mode == "Span" && c.EndMs.HasValue),
            "Decompiler 自动将 True/False 配对还原为 Span 区间");
        string dsl = AlphaPlusSyntax.Format(diff, proj);
        var parsedDsl = AlphaPlusSyntax.Parse(dsl, diff);
        var recompiled = AlphaCompiler.Compile(parsedDsl, proj);
        var recompiledChart = ParseOk(recompiled.StandardBody);
        check(EquivalenceVerifier.Verify(compiledChart, recompiledChart).Passed,
            "Alpha+ 文本格式化 → 解析 → 编译后与原编译产物 100% 等价");

        // 9. CompanionStore 磁盘原子保存与读取
        string tempDir = Path.Combine(Path.GetTempPath(), "maieditor_mme_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(tempDir);
            string chartPath = Path.Combine(tempDir, "maidata.txt");
            CompanionStore.SaveAtomicForChart(chartPath, proj);
            var reloaded = CompanionStore.TryLoadForChart(chartPath, out var err);
            check(err == null && reloaded != null && reloaded.ForLevel(5)?.CompiledSha256 == compiled.CompiledSha256,
                "maidata.mme 磁盘原子保存并无损回读");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        // 10. AlphaClip 状态开/关自动配对（True/False 区间长度、FadeInLength 与拖尾改结束拍）
        string spanSrc = "(120){4}<BLOOM*(True,0.8,8:1)>1,2,<BLOOM*(False,4:1)>3,4,E";
        var spanChart = ParseOk(spanSrc);
        var bloomClip = AlphaClip.Read(spanChart).First(c => c.Token.Name == "BLOOM" && c.PairedSpan);
        check(bloomClip.PairedSpan && bloomClip.Stop != null && Math.Abs(bloomClip.Length - 1000) < 1 && Math.Abs(bloomClip.FadeInLength - 250) < 1,
            $"BLOOM True/False 配对区间长度 {bloomClip.Length}ms / 渐入 {bloomClip.FadeInLength}ms");
        string resizedSpan = bloomClip.Write(spanSrc, spanChart, 0, bloomClip.Start, 1500, 4, true);
        var resizedChart = ParseOk(resizedSpan);
        var resizedClip = AlphaClip.Read(resizedChart).First(c => c.Token.Name == "BLOOM" && c.PairedSpan);
        check(Math.Abs(resizedClip.Length - 1500) < 1, "拖动 PairedSpan 末端正确平移关闭指令至 1500ms");

        // 11. 实谱 573 验证（存在时自动回归 26 流压缩）
        string sample573 = Path.GetFullPath("573/maidata.txt");
        if (File.Exists(sample573))
        {
            var doc573 = Document.Open(sample573);
            var c573 = doc573.Read();
            if (c573.Errors.Count == 0 && (c573.Alpha?.Streams.Length ?? 0) > 10)
            {
                var r573 = AlphaStreamMerger.AutoPack(doc573.Get(doc573.Key), c573, (double)doc573.FirstMilliseconds(doc573.Level));
                check(r573.StreamsAfter < r573.StreamsBefore / 2 && r573.Verification is { Passed: true },
                    $"实谱 573 无损压缩验证：{r573.Summary}");
            }
        }
    }
}
