using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MaiEditor;
using MaiEditor.Collaboration;

internal static class PackageTests
{
    public static void Run(Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Pack-");
        string Dir(string name) => Path.Combine(temp.FullName, name);
        string imports = Dir("Imports");
        string path = Dir("合谱 · 星海.maiz");
        string music = Dir("个人音频名.wav"), bg = Dir("封面.png"), pv = Dir("影像.mp4");
        string old = Document.Set(Document.Demo, "inote_4", "(156){8}1,2b,Ch[4:1],E") + "\n&custom=未修改\n";
        string now = Document.Set(old, "inote_4", "(156){8}1,2b,Ch[4:2],E");
        ReviewReply reply = new(Guid.NewGuid(), "搭档", "已加长", 1784512340000);
        ReviewMark mark = new(Guid.NewGuid(), 4, 283.15, 2, "Ch[4:1]", "小星", "查看第 2 拍", true, true, 1, 1784512300000, [reply]);
        var comparison = new ReviewData(old, now, [mark, mark with { Id = Guid.NewGuid(), Level = 5, Replies = null }], 4, 321.5);
        var outputText = new Document(now).ExportText();
        check(outputText != now && outputText.Contains("5/1,6/2,7/3,8/4,\n,,,,E"), "多难度曲包会按小节换行");
        var project = new ChartPackage(now, 4, 321.5, comparison, music, bg, pv);
        void Refuse(Action action, string what)
        {
            bool refused = false;
            try { action(); }
            catch (Exception e) when (e is FormatException or InvalidDataException or IOException or JsonException or OperationCanceledException) { refused = true; }
            check(refused, what);
        }
        try
        {
            string legacy = "&title={#0.25}\r\n&inote_4=(128){#2.109375}{#0.234375}1,2,E\r\n&inote_5=(120){#0.25}1,2,E";
            string expected = "&title={#0.25}\r\n&inote_4=(128){8}1,2,E\r\n&inote_5=(120){8}1,2,E";
            var input = new Document(legacy);
            var legacyReview = new ReviewData(legacy, legacy, [mark], 4, 0);
            foreach (bool includeReview in new[] { true, false })
            {
                string formatted = Dir(includeReview ? "带审阅.maiz" : "仅谱面.maiz");
                new ChartPackage(input.Text, 4, 0, includeReview ? legacyReview : null).Write(formatted);
                var opened = ChartPackage.Import(formatted, imports, ChartPackage.Inspect(formatted).Digest, false);
                check(File.ReadAllText(opened.File) == expected && input.Text == legacy && !input.Dirty,
                    "谱面包与文件保存使用相同的标准拍格，不回写编辑中的原文");
                check(includeReview ? opened.Review?.Before == legacy && opened.Review.After == expected &&
                    opened.Review.Marks[0].Id == mark.Id : opened.Review == null, "仅同步包内审阅新版，留下原稿和批注");
            }
            Refuse(() => new ChartPackage(legacy, 4, 0, legacyReview with { After = expected }).Write(Dir("不匹配.maiz")),
                "标准化前检查审阅和谱面，即使标准化后内容一致也拒绝不匹配的输入");
            const string fragments = "(140){16}<SV*1>1,<SV*1.1>{#0.107142842857}2," +
                "{#0.000000014286}<SV*1.5>,{16}{#0.107142835714}3,{#0.000000021429}<SV*1.8>,{16}4,5,E";
            const string broken = "&inote_5=(120){4}8,E\n&first_6=0.935\n&inote_6=" + fragments;
            var curvePackage = new ChartPackage(broken, 5, 0);
            string recovered = Dir("修复曲线.maiz");
            curvePackage.Write(recovered);
            var curveDoc = Document.Open(ChartPackage.Import(recovered, imports, ChartPackage.Inspect(recovered).Digest, false).File);
            curveDoc.Level = 6;
            var curveChart = curveDoc.Read();
            var prior = new Codec().Parse(fragments, 935);
            check(curvePackage.Text == broken && !curveDoc.Text.Contains("{#") && curveChart.Cells.Count == 5 &&
                curveChart.Notes.Count == 5 && curveChart.Notes.Zip(prior.Notes).All(p => p.First.Raw == p.Second.Raw &&
                Math.Abs(p.First.Time - p.Second.Time) < .000001) &&
                curveChart.Alpha!.Tokens.Select(t => t.Raw).SequenceEqual(prior.Alpha!.Tokens.Select(t => t.Raw)),
                "旧版曲线仅在导出副本合并，保留其他难度、有效事件和每个音符的时刻");
            Refuse(() => Sheet.Create(broken), "原始碎格不能绕过房间校验");
            const string late = "&inote_5=(140){16}<SV*1>1,{#0.000000014286}2,{#0.107142842857}<SV*2>,{16}3,E";
            string latePath = Dir("延后采样.maiz");
            new ChartPackage(late, 5, 0).Write(latePath);
            var lateDoc = Document.Open(ChartPackage.Import(latePath, imports, ChartPackage.Inspect(latePath).Digest, false).File);
            var lateMap = lateDoc.Read();
            check(lateMap.Cells.Count == 3 && lateMap.Notes.Select(n => n.Raw).SequenceEqual(["1", "2", "3"]) &&
                lateMap.Alpha!.Tokens.Last().Time == lateMap.Notes[1].Time, "稍晚采样保留格首音符并就近合入事件");
            const string emptyGap = "&inote_5=(76){64}<SV*1>1,{#0.000000010855},{#0.049342094408}<SV*2>,{64}3,E";
            string gapPath = Dir("延后采样空格.maiz");
            new ChartPackage(emptyGap, 5, 0).Write(gapPath);
            var gapMap = Document.Open(ChartPackage.Import(gapPath, imports, ChartPackage.Inspect(gapPath).Digest, false).File).Read();
            check(gapMap.Cells.Count == 3 && Math.Abs(gapMap.Alpha!.Tokens.Last().Time - 240000d / 76 / 64) < .000001 &&
                Math.Abs(gapMap.Notes.Last().Time - 480000d / 76 / 64) < .000001, "延后采样前的空格时长归入后格");
            const string annotated = "&inote_5=(140){16}<SV*1>1,{#0.107142842857}2，|| 保留, {#0.000000014286},\n" +
                "<SV*2>{#0.000000014286}，{16}@*{4}<SV*3>8,*@3，(120)4，";
            string annotatedPath = Dir("含注释的碎格.maiz");
            new ChartPackage(annotated, 5, 0).Write(annotatedPath);
            var annotatedDoc = Document.Open(ChartPackage.Import(annotatedPath, imports, ChartPackage.Inspect(annotatedPath).Digest, false).File);
            var annotatedMap = annotatedDoc.Read();
            check(annotatedDoc.Text.Contains("|| 保留, {#0.000000014286},") && annotatedDoc.Text.Contains("@*{4}<SV*3>8,*@") &&
                annotatedMap.Cells.Count == 4 && annotatedMap.Alpha?.OverlayCells.Count == 1 &&
                annotatedMap.Tempos.Last().Bpm == 120 && annotatedMap.Errors.Count == 0, "保留注释、叠加流和 BPM，兼容全角逗号与补 E");
            Refuse(() => new ChartPackage("&inote_5=(140){#0.000001}1,{4}2,E", 5, 0).Write(Dir("极短音符.maiz")),
                "不擅自合并含实际音符的非法拍格");

            string nearLimit = "&custom=" + new string(',', 99997) + "\n&inote_5=(128){#2.109375}1,E";
            string limitedFile = Dir("接近上限.maiz");
            new ChartPackage(nearLimit, 5, 0).Write(limitedFile);
            var unchanged = ChartPackage.Import(limitedFile, imports, ChartPackage.Inspect(limitedFile).Digest, false);
            check(File.ReadAllText(unchanged.File) == nearLimit, "展开逗号后会超出包内限制时保留已验证的有效原文");
            string mixed = "&title=歌，名\r\n&inote_4=(120){4}1，2，E\r\n&inote_5=(120){4}||注释，\r\n" +
                "@*{8}4，5，*@|*块，*|<TEXT*(\"你，好\",4,0,-0.4,34,fonts/star.ttf,1,Fade,0.1,FFBBEE,Center)>1~[图，片.png]，2，";
            string clean = mixed.Replace("1，2，E", "1,2,E").Replace("4，5，", "4,5,").Replace("]，2，", "],2,E");
            var edited = new Document(mixed);
            var map = edited.Read();
            check(map.Errors is [{ Message: Codec.MissingEnd }] && map.Cells.Count == 2 &&
                map.Alpha?.OverlayCells.Count == 2 && map.Notes.Count == 4, "全角分格不被当作音符，缺少 E 仍在编辑器中报告");
            string repaired = Dir("跨流标点.maiz");
            new ChartPackage(mixed, 5, 0, new(mixed, mixed, [], 5, 0)).Write(repaired);
            var restored = ChartPackage.Import(repaired, imports, ChartPackage.Inspect(repaired).Digest, false);
            check(File.ReadAllText(restored.File) == clean && restored.Review?.After == clean && restored.Review.Before == mixed &&
                edited.Text == mixed && !edited.Dirty, "仅导出副本补 E 并清理结构逗号，保留文本、路径、注释和原稿");
            var huge = "&title=大谱\n&inote_5=(120){4}||" + new string('a', 1024 * 1024) +
                "\n@*{128}1" + new string(',', 100100) + "*@2，";
            string hugeFile = Dir("多流大谱.maiz");
            new ChartPackage(huge, 5, 0).Write(hugeFile);
            var hugeDoc = Document.Open(ChartPackage.Import(hugeFile, imports, ChartPackage.Inspect(hugeFile).Digest, false).File);
            check(hugeDoc.Read() is { Cells.Count: 1, Notes.Count: 2, Errors.Count: 0, Alpha.OverlayCells.Count: 100100 },
                "离线包容纳超过 1 MiB 和 10 万逗号的独立流，主谱格数单独计算");
            ReviewData.ValidateBaseline(huge);
            Refuse(() => ReviewData.ValidateBaseline("&inote_5=(120){4}Z，"), "原稿只容许补完明确缺失的终止符");
            Refuse(() => new ReviewData(huge, huge, [], 5, 0).Validate(), "审阅新版不能省略终止符");
            var offline = new ReviewData(huge, hugeDoc.Text, [], 5, 0);
            string hugeReview = Dir("大谱审阅.maireview");
            ReviewFile.Write(hugeReview, offline, null, false);
            check(ReviewFile.Read(hugeReview).Data is { } data && data.Before == huge && data.After == hugeDoc.Text,
                "大谱独立审阅包保留原稿和修正后的新版");
            Refuse(() => Sheet.Create(hugeDoc.Text), "协作房间仍拒绝超出传输上限的大谱");
            Refuse(() => Sheet.Create("&title=" + new string('，', 100001) + "\n&inote_5=(120){4}1,E"), "全角分格不可绕过房间上限");
            foreach (string invalid in new[] { "", "\0", "&title=空谱", "&inote_5=(120){4}1", "&inote_5=(120){4}" +
                new string(',', 60001) + "E", "&inote_5=(120){4}" + new string('1', 30001) + ",E",
                "&inote_5=(120){4}||" + new string('字', ChartPackage.MaxChartBytes / 3) + "\n1,E" })
                Refuse(() => new ChartPackage(invalid, 5, 0).Write(Dir("拒绝.maiz")), "拒绝无效内容、未完成的格或超限的曲谱");
            try
            {
                new ChartPackage("&inote_3=(120){4}1,\nZ，\n&inote_5=(120){4}2,E", 5, 0).Write(Dir("错误.maiz"));
                check(false, "不能忽略其他难度的语法错误");
            }
            catch (FormatException error)
            {
                check(error.Message.Contains("inote_3 第 2 行第 1 列"), "错误指出真实难度与谱面内行列");
            }
            // 二进制样本只用于验证归档与传输，不交给解码器。
            byte[] audio = new byte[512 * 1024];
            "RIFF____WAVE"u8.CopyTo(audio);
            File.WriteAllBytes(music, audio);
            File.WriteAllBytes(bg, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aPmQAAAAASUVORK5CYII="));
            File.WriteAllBytes(pv, "____ftypisom_test"u8.ToArray());
            string renamed = Dir("原本是 PNG.jpg"), bgPackage = Dir("背景识别.maiz");
            File.Copy(bg, renamed);
            new ChartPackage(now, 5, 0, Background: renamed).Write(bgPackage);
            var corrected = ChartPackage.Import(bgPackage, imports, ChartPackage.Inspect(bgPackage).Digest, true);
            check(Path.GetFileName(corrected.Background) == "bg.png" &&
                File.ReadAllBytes(corrected.Background!).SequenceEqual(File.ReadAllBytes(renamed)),
                "主背景文件名按 PNG 文件头校正，保留原图内容");
            string fake = Dir("无效图片.jpg");
            File.Copy(music, fake);
            Refuse(() => new ChartPackage(now, 5, 0, Background: fake).Write(bgPackage), "背景仍拒绝非图片文件头");
            project.Write(path);
            byte[] original = File.ReadAllBytes(path);
            using (var zip = ZipFile.OpenRead(path))
            {
                check(zip.Entries.Select(e => e.FullName).Order().SequenceEqual(
                    new[] { "bg.png", "maidata.txt", "manifest.json", "pv.mp4", "review.maireview", "track.wav" }), "谱面包只含约定的六项");
                using var manifest = new StreamReader(zip.GetEntry("manifest.json")!.Open());
                string json = manifest.ReadToEnd();
                check(!json.Contains("个人音频名") && !json.Contains("影像") && !json.Contains(temp.Name), "清单不携带本机路径");
            }
            var info = ChartPackage.Inspect(path);
            check(info is { Level: 4, Position: 321.5, Comments: 2, HasMedia: true }, "预览列出难度、审阅与媒体");
            var one = ChartPackage.Import(path, imports, info.Digest, true);
            string folder = Path.GetDirectoryName(one.File)!;
            var review = ReviewFile.Read(Path.Combine(folder, ChartPackage.ReviewName));
            check(review.Music == null && review.Data.Before == old && review.Data.After == outputText &&
                review.Data.Marks[0] is { Old: true, Resolved: true, Occurrence: 1 } && review.Data.Marks[0].Replies!.Single() == reply &&
                review.Data.Marks[1].Level == 5, "独立审阅包还原原稿、跨难度批注、处理状态和回复");
            check(File.ReadAllText(one.File) == outputText && File.ReadAllBytes(one.Music!).SequenceEqual(audio) &&
                File.ReadAllBytes(bg).SequenceEqual(File.ReadAllBytes(Path.Combine(folder, "bg.png"))) &&
                File.ReadAllBytes(pv).SequenceEqual(File.ReadAllBytes(Path.Combine(folder, "pv.mp4"))), "谱面、曲目和背景素材无损还原");
            File.AppendAllText(one.File, "\n&user=1");
            var two = ChartPackage.Import(path, imports, info.Digest, false);
            check(two.File != one.File && File.ReadAllText(one.File).EndsWith("&user=1") && File.ReadAllText(two.File) == outputText &&
                File.ReadAllBytes(path).SequenceEqual(original), "重复导入不覆盖旧目录或原包");
            check(two.Music == null && two.Review != null && Directory.GetFiles(Path.GetDirectoryName(two.File)!).Length == 2,
                "仅谱面与审阅不提取媒体");
            if (OperatingSystem.IsWindows())
            {
                // 在提取素材期间短暂打开已写完的谱面，模拟索引程序没有共享删除权限的读句柄。
                Task? release = null;
                try
                {
                    var retry = ChartPackage.Import(path, imports, info.Digest, true, progress: _ =>
                    {
                        if (release != null) return;
                        string stage = Directory.EnumerateDirectories(imports, ".import-*").Single();
                        var handle = File.OpenRead(Path.Combine(stage, ChartPackage.ChartName));
                        release = Task.Delay(80).ContinueWith(_ => handle.Dispose(), TaskScheduler.Default);
                    });
                    check(release != null && File.Exists(retry.Background) && File.Exists(retry.Video) &&
                        !Directory.EnumerateDirectories(imports, ".import-*").Any(), "短暂占用结束后完整导入 BG 和 PV");
                }
                finally { release?.GetAwaiter().GetResult(); }
            }
            int before = Directory.GetDirectories(imports).Length;
            using (var cancel = new CancellationTokenSource())
                Refuse(() => ChartPackage.Import(path, imports, info.Digest, true, cancel.Token, _ => cancel.Cancel()), "导入中途取消");
            using (var cancel = new CancellationTokenSource())
                Refuse(() => project.Write(path, cancel.Token, _ => cancel.Cancel()), "写入中途取消");
            check(!Directory.EnumerateFiles(temp.FullName, "*.tmp").Any() && File.ReadAllBytes(path).SequenceEqual(original), "取消导出保留已有文件并清理临时文件");

            string sourcePackage = Dir("含工程源.maiz");
            File.Copy(path, sourcePackage);
            using (var zip = ZipFile.Open(sourcePackage, ZipArchiveMode.Update))
            {
                var entry = zip.GetEntry("manifest.json")!;
                using var stream = entry.Open();
                var manifest = System.Text.Json.Nodes.JsonNode.Parse(stream)!;
                manifest["Version"] = 3;
                stream.SetLength(0);
                stream.Position = 0;
                JsonSerializer.Serialize(stream, manifest);
            }
            bool explained = false;
            try { ChartPackage.Inspect(sourcePackage); }
            catch (FormatException e) { explained = e.Message.Contains("v0.17.0") && e.Message.Contains("玩家包"); }
            check(explained, "工程包提示在原版导出玩家包");
            Refuse(() => ChartPackage.Import(sourcePackage, imports, info.Digest, false), "跳过媒体也不能打开工程包");

            void Corrupt(string label, Action<ZipArchive> change)
            {
                string changed = Dir("坏包.maiz");
                File.Copy(path, changed, true);
                using (var zip = ZipFile.Open(changed, ZipArchiveMode.Update)) change(zip);
                Refuse(() => ChartPackage.Import(changed, imports, info.Digest, true), label);
            }
            Corrupt("拒绝过多条目", z => z.CreateEntry("extra.bin"));
            // 保持条目总数不变，让检查深入目录名称和清单验证。
            void RenameBackground(string name, string label) => Corrupt(label, z =>
            {
                z.GetEntry("bg.png")!.Delete();
                z.CreateEntry(name);
            });
            RenameBackground("MAIDATA.txt", "拒绝重复名称");
            RenameBackground("../escaped.txt", "拒绝路径穿越");
            RenameBackground("images/bg.png", "拒绝带目录的文件");
            RenameBackground("other.bin", "拒绝未知文件");
            Corrupt("拒绝缺失审阅包", z => z.GetEntry("review.maireview")!.Delete());
            Corrupt("拒绝损坏的曲谱", z => { using var entry = z.GetEntry("maidata.txt")!.Open(); entry.WriteByte(33); });
            Corrupt("拒绝同长度音频篡改", z => { using var entry = z.GetEntry("track.wav")!.Open(); entry.Position = 512; entry.WriteByte(13); });
            var skipped = ChartPackage.Import(Dir("坏包.maiz"), imports, info.Digest, false);
            check(skipped.Music == null && File.ReadAllText(skipped.File) == outputText && skipped.Review?.Before == old &&
                Directory.GetFiles(Path.GetDirectoryName(skipped.File)!).Length == 2, "跳过损坏素材仍可交接独立有效的正文和讨论");
            before++;
            Corrupt("拒绝链接类条目", z => z.GetEntry("track.wav")!.ExternalAttributes = unchecked((int)0xa0000000));
            Corrupt("拒绝超长清单", z => { using var entry = z.GetEntry("manifest.json")!.Open(); entry.Write(new byte[33000]); });
            check(!File.Exists(Dir("escaped.txt")) && Directory.GetDirectories(imports).Length == before, "错误或取消不生成半成品");
            Refuse(() => (project with { Level = 2 }).Write(path), "防止审阅与当前难度不一致");
            Refuse(() => (project with { Text = old }).Write(path), "防止审阅与当前新版不一致");
            Refuse(() => (project with { Position = 322 }).Write(path), "防止审阅与交接时刻不一致");
            Refuse(() => (project with { Review = comparison with { Marks = [mark, mark] } }).Write(path), "拒绝重复的审阅标识");
            Refuse(() => (project with { Background = music }).Write(path), "拒绝错误媒介类型");
            Refuse(() => (project with { Position = double.NaN }).Write(path), "拒绝无效播放位置");
            Refuse(() => project.Write(Dir("错误格式.zip")), "拒绝错误扩展名");
            new ChartPackage(now, 5, 0).Write(path);
            check(Directory.GetFiles(temp.FullName, "*.bak").Length == 1 && File.ReadAllBytes(Directory.GetFiles(temp.FullName, "*.bak").Single()).SequenceEqual(original), "覆盖本地包前保留完整备份");
            Refuse(() => ChartPackage.Import(path, imports, info.Digest, true), "确认期间文件发生变化");
            var small = ChartPackage.Inspect(path);
            check(small is { HasMedia: false, Comments: null, Items.Length: 1 } &&
                File.ReadAllText(ChartPackage.Import(path, imports, small.Digest, false).File) == outputText, "仅谱面包完整保留自定义字段");

            string alphaText = "&title=交接\n&inote_4=(120){4}<AUDIO*(True,音频/bass.wav)>1,E\n" +
                "&inote_5=(120){4}<TEXT*(\"STAR\",4,0,-0.4,34,fonts/star.ttf,1,Fade,0.1,FFBBEE,Center)>" +
                "<PVOVERLAY*(True,fx/layer.png)>1~[head.png]-5~[rail.png][4:1],<PVOVERLAY*(True,fx/cut.mp4)>2,E";
            string font = Dir("字幕.ttf");
            byte[] header = new byte[28];
            header[1] = header[5] = 1;
            File.WriteAllBytes(font, header);
            PackageAsset[] extra = [new("音频/bass.wav", music), new("fx/layer.png", bg), new("fx/cut.mp4", pv),
                new("fonts/star.ttf", font), new("head.png", bg), new("rail.png", bg)];
            string package = Dir("扩展谱面.maiz");
            var rich = new ChartPackage(alphaText, 5, 245, new(alphaText, alphaText, [], 5, 245), music, bg, pv, extra);
            rich.Write(package);
            var details = ChartPackage.Inspect(package);
            check(details.Items.Count(i => i.RelativePath != null) == extra.Length, "所有难度的媒体、字体与贴图共同入包");
            using (var zip = ZipFile.OpenRead(package))
            {
                using var manifest = JsonDocument.Parse(zip.GetEntry("manifest.json")!.Open());
                check(manifest.RootElement.GetProperty("Version").GetInt32() == 2 &&
                    zip.Entries.All(e => e.Name == e.FullName) && !manifest.RootElement.ToString().Contains(temp.Name),
                    "扩展清单只记录谱面相对路径，ZIP 保持平面布局");
            }
            var loaded = ChartPackage.Import(package, imports, details.Digest, true);
            check(loaded.Alpha.Length == extra.Length && loaded.Alpha.Zip(extra).All(pair =>
                pair.First.RelativePath == pair.Second.RelativePath &&
                File.ReadAllBytes(pair.First.Source).SequenceEqual(File.ReadAllBytes(pair.Second.Source))) &&
                loaded.Background != null && loaded.Video != null && loaded.Review?.Before == alphaText,
                "恢复子目录中的附件且不覆盖主素材或审阅");
            var noAssets = ChartPackage.Import(package, imports, details.Digest, false);
            check(noAssets.Alpha.Length == 0 && noAssets.Video == null && noAssets.Music == null && noAssets.Background == null &&
                noAssets.Review != null, "可跳过整组主素材及 Alpha 素材");
            foreach (var unsafePath in new[] { "../a.png", "fx/../a.png", "C:/a.png", "/a.png", @"\\host\dir\a.png",
                "a./b.png", "AUX.png", "x/Lpt1.png", "a.bmp", "fonts/test.ttf:abc" })
                check(AlphaPackage.Normalize(unsafePath) == null, "拒绝不安全路径 " + unsafePath);
            Refuse(() => (rich with { Alpha = [new("unused.png", bg)] }).Write(Dir("未引用.maiz")), "拒绝未引用的附件");
            Refuse(() => (rich with { Alpha = [new("head.png", bg), new("HEAD.PNG", bg)] }).Write(Dir("重名.maiz")), "拒绝重名附件");
            Refuse(() => (rich with { Alpha = [new("fonts/star.ttf", bg)] }).Write(Dir("伪字体.maiz")), "拒绝伪装的字体");
            var shared = new ChartPackage(alphaText.Replace("fx/layer.png", "bg.png"), 5, 0,
                Background: bg, Alpha: [new("bg.png", bg)]);
            shared.Write(Dir("共用.maiz"));
            check(ChartPackage.Inspect(Dir("共用.maiz")).Items.Length == 2, "主背景和叠加画面共用同一文件时保留一份");
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Update))
            {
                using var entry = zip.Entries.First(e => e.Name.StartsWith("alpha-")).Open();
                entry.Position = 17;
                entry.WriteByte(33);
            }
            Refuse(() => ChartPackage.Import(package, imports, details.Digest, true), "拒绝被修改的子目录素材");
        }
        finally { temp.Delete(true); }
    }

    public static void CheckLocalChart(Document doc, string file, Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("MaiEditor-LocalPack-");
        try
        {
            var source = new ProjectHistory().Resolve(file);
            string bg = Path.Combine(Path.GetDirectoryName(file)!, "bg.png");
            var snapshot = new ReviewData(doc.Text, doc.Text, [], doc.Level, 400);
            string package = Path.Combine(temp.FullName, "测试.maiz");
            new ChartPackage(doc.Text, doc.Level, 400, snapshot, source.AudioFile, File.Exists(bg) ? bg : null).Write(package);
            var copy = ChartPackage.Import(package, temp.FullName, ChartPackage.Inspect(package).Digest, true);
            string exported = doc.ExportText();
            check(Document.Open(copy.File).Text == exported && copy.Review?.Before == doc.Text && copy.Review.After == exported,
                "实谱各难度与标准保存一致，审阅原稿逐字保留");
            static string Digest(string path)
            {
                using var input = File.OpenRead(path);
                return Convert.ToHexString(SHA256.HashData(input));
            }
            if (source.AudioFile != null) check(Digest(source.AudioFile) == Digest(copy.Music!), "本机实谱音乐摘要一致");
            if (File.Exists(bg)) check(Digest(bg) == Digest(Path.Combine(Path.GetDirectoryName(copy.File)!, "bg.png")), "本机实谱背景摘要一致");
            Console.WriteLine("已验证真实曲包往返并核对可用素材");
        }
        finally { temp.Delete(true); }
    }
}
