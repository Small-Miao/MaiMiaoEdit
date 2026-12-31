using MaiEditor;
using MaiEditor.Collaboration;

static class MuriTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        Chart Read(string score)
        {
            var chart = codec.Parse(score + "E");
            check(chart.Errors.Count == 0, "无理样例可以解析 " + score);
            return chart;
        }
        IReadOnlyList<ChartFinding> Warnings(string score) => MuriAnalyzer.Check(Read(score));
        bool Has(string score, ChartWarning kind) => Warnings(score).Any(f => f.Kind == kind);
        static Chart Timed(params (string raw, double time)[] notes)
        {
            var chart = new Chart();
            foreach (var (raw, time) in notes)
                chart.Notes.Add(Codec.ParseNote(raw, chart.Notes.Count, time, 500));
            return chart;
        }
        const double tick = 1000d / 180;
        check(Warnings("(120){4}333,") is [{ Kind: ChartWarning.Duplicate }], "同刻连叠仅保留一项");
        check(Warnings("(120){4}331,") is [{ Kind: ChartWarning.Duplicate }], "叠键合手后不误报多押");
        check(Warnings("(120){4}246,") is [{ Kind: ChartWarning.MultiTouch, Hands: 3 }], "三押实际手数");
        check(Warnings("(120){4}1/A1/2,") is [{ Kind: ChartWarning.Duplicate }], "按键与同一物理 A 区只占一手");
        check(Warnings("(120){4}1/1d,").Count == 0, "普通键与旋转 D 键分开");
        check(Warnings("(120){4}D2/2d,") is [{ Kind: ChartWarning.Duplicate }], "D 键匹配同名触区");
        check(Warnings("(120){4}Ch[4:3],C,") is [{ Kind: ChartWarning.Overlap, Related.Zone: "C" }], "中心 Touch Hold 持续占用");
        check(MuriAnalyzer.Check(Timed(("1", -500), ("1", -500 + tick * 6))) is [{ Kind: ChartWarning.Stacked }] &&
            MuriAnalyzer.Check(Timed(("1", -500), ("1", -500 + tick * 6 + .01))).Count == 0, "负偏移下的叠键判定边界");
        check(Has("(150){4}1h[4:4],2h[4:4],3,", ChartWarning.MultiTouch), "两个持续长按叠加第三只手");
        check(!Has("(150){4}1h[4:1],2/3,,", ChartWarning.Overlap), "不同键的长按不会报叠键");
        check(Warnings("(120){4}1m/2/3,1-5[4:1]m,,5,").Count == 0, "地雷头与地雷轨迹不触发无理");
        check(Warnings("(120){4}<FAKE*True>1-5[4:1]/1/1/2/3,<FAKE*False>XD1[4:1],5,1~[5-7[8:1]],").Count == 0,
            "假物件、噪域与轨迹继承不占手");
        check(!Has("(120){4}1!-5[4:1]/1,2,", ChartWarning.Duplicate), "隐头仅保留轨迹");

        var outer = Warnings("(240){16}6>1[4:1],,,,,6,");
        check(outer is [{ Kind: ChartWarning.SlideHeadTap, Note.Time: 0, Related.Time: 312.5 }], "外无同时保留滑轨和受影响的按键");
        bool Head(double gap) => MuriAnalyzer.Check(Timed(("2-6[4:1]", 0), ("2", 500 + gap)))
            .Any(f => f.Kind == ChartWarning.SlideHeadTap);
        check(!Head(tick - .01) && Head(tick) && Head(200) && !Head(200.01), "启动后一个 tick 至 200 ms 的闭区间");
        var defaults = MuriOptions.Default;
        check(defaults.HandRadiusPx() == 30 && defaults.TapOnSlideMs == 200 && defaults.EarlyMs() == 50,
            "无理检测沿用默认手部半径与撞尾阈值");
        var large = new MuriOptions { HandRadiusPercent = 250, TapOnSlideMs = 300 };
        var small = new MuriOptions { HandRadiusPercent = -1, TapOnSlideMs = -1 };
        check(large.HandRadiusPx() == 60 && large.TapOnSlideMs == 250 && small.HandRadiusPx() == 0 && small.TapOnSlideMs == 150 &&
            new MuriOptions { HandRadiusPercent = 107, TapOnSlideMs = 213 } is { HandRadiusPercent: 110, TapOnSlideMs: 215 },
            "手部半径按 10% 取整，撞尾阈值按 5 毫秒取整，并限制范围");
        var headAt = Timed(("2-6[4:1]", 0), ("2", 750));
        check(MuriAnalyzer.Check(headAt).Count == 0 &&
              MuriAnalyzer.Check(headAt, large).Any(f => f.Kind == ChartWarning.SlideHeadTap) &&
              MuriAnalyzer.Check(Timed(("2-6[4:1]", 0), ("2", 750.01)), large).All(f => f.Kind != ChartWarning.SlideHeadTap),
            "滑轨启动碰撞使用可调阈值，包含右边界");
        bool Tail(string raw, double at, MuriOptions o) =>
            MuriAnalyzer.Check(Timed((raw, 0), ("5", at)), o).Any(f => f.Kind == ChartWarning.TapOnSlide);
        var radius = large with { TapOnSlideMs = 200 };
        check(Enumerable.Range(50, 45).Any(i => Tail("1-5[4:1]", i * 10, radius) && !Tail("1-5[4:1]", i * 10, defaults)),
            "普通滑轨手部半径变大后更早进入尾区");
        check(Enumerable.Range(50, 65).All(i => Tail("1w5[4:1]", i * 10, radius) == Tail("1w5[4:1]", i * 10, defaults)),
            "Wi-Fi 固定使用 100 px 扇形");
        var nearby = Read("(180){16}2>5[8:1],4,D6,");
        check(MuriAnalyzer.Check(nearby).All(f => f.Kind != ChartWarning.SlideTooFast) &&
            MuriAnalyzer.Check(nearby, radius).Any(f => f.Kind == ChartWarning.SlideTooFast && f.Related?.Raw == "D6"),
            "手部覆盖相邻触区时，触摸也能推进提前完成判定");
        check(Has("(120){4}1-5[4:1],,5-1[4:1],", ChartWarning.TapOnSlide), "星头也会撞尾");
        check(Has("(120){4}1-5[4:1],,5h[4:1],", ChartWarning.TapOnSlide), "长按头也会撞尾");
        check(!Has("(120){4}1-5[4:1],,A5,", ChartWarning.TapOnSlide), "Touch 不作为静态撞尾目标");
        foreach (int lane in new[] { 4, 5, 6 })
            check(Has($"(120){{4}}1w5[4:1],,{lane},", ChartWarning.TapOnSlide), "Wi-Fi 中线和两翼 " + lane);
        check(!Has("(120){4}1w5[4:1],,3,", ChartWarning.TapOnSlide), "Wi-Fi 扇形外不撞尾");
        check(Warnings("(160){4}3-7[4:7],,,,,,,,7,") is [{ Kind: ChartWarning.Stacked }], "慢轨终点占用不重复报撞尾");

        foreach (string path in new[] { "2>5", "2^3^4^5" })
            check(Has("(180){16}" + path + "[8:1],4,5,", ChartWarning.SlideTooFast), "外部按键提前完成弧线和连锁 " + path);
        check(!Has("(180){16}2>4[8:1],4,", ChartWarning.SlideTooFast), "短弧不能只触及终点");
        check(!Has("(120){4}3v1[1:11]/7v5[1:11],", ChartWarning.SlideTooFast), "慢速轨迹自行收尾正常");
        check(Has("(150){16}5-8[8:1],,,,7-4[8:1],,4,,", ChartWarning.SlideTooFast) &&
            !Has("(150){16}5-8[8:1],,,,5V74[8:1],,4,,", ChartWarning.SlideTooFast), "交叉直线与折返不能复用同一次松手");
        check(!Has("(180){16},,8>3[16:3],,2>5[16:3],,4h[8:2],,", ChartWarning.MultiTouch), "同向弧线重合与抬手延迟不占第三只手");
        check(Warnings("(120){4}8v3[4:2]*v5[4:2],1,,,") is [{ Kind: ChartWarning.MultiTouch, Hands: 2 }] &&
            Warnings("(120){4}8v3[4:2]*v5[4:2],1h[4:1],,,") is [{ Kind: ChartWarning.MultiTouch, Hands: 3 }],
            "共头重合段的独立点按提示与跨分叉长按的实际多押合并为一条");
        check(!Has("(120){4}8v3[4:2]*v5[4:2],,,,", ChartWarning.MultiTouch) &&
            Has("(120){4}8v3[4:2]*v5[4:2],,1,,", ChartWarning.MultiTouch), "分叉后重新检查占手");
        check(!Has("(120){4}1-5[4:2]/3-7[4:2],1h[120:1]/3h[120:1],,,,", ChartWarning.MultiTouch) &&
            Has("(120){4}1-5[4:2]/3-7[4:2],1h[119:1]/3h[119:1],,,,", ChartWarning.MultiTouch), "短 Hold 复用启动动作的临界时长");
        check(Has("(120){4}2h[384:1]/3/4,", ChartWarning.MultiTouch), "独立短 Hold 仍占手");

        check(!Has("(140){4}1w5[16:1],D5f/A5f/D6f/E5f/E6f/B1f/B4f/B5f/B6f/Cf/1b,,", ChartWarning.MultiTouch) &&
            !Has("(140){4}5w1[16:1],D1/A1/D2/E1/E2/B5/B8/B1/B2/C/5b,,", ChartWarning.MultiTouch),
            "正反 Wi-Fi 配同拍烟花 Touch 和同键 Break 不多算手");
        check(!Has("(120){4}B6/B7/E7,B4h[4:2]/E5h[4:1]/B5h[4:2]/3,,", ChartWarning.MultiTouch),
            "与 MiaCode 默认规则一致，Touch 组与 Touch Hold 不增加多押手数");
        check(Has("(120){4}1w5[4:1],3/C/B1,", ChartWarning.MultiTouch) &&
            Has("(120){4}1/2/3/B4/E5,", ChartWarning.MultiTouch), "Touch 不掩盖独立三押或 Wi-Fi 之外的独立按键");
        check(!Has("(140){4}4h[4:1],7/5,", ChartWarning.MultiTouch) &&
            !Has("(140){4}6<2[4:1],2<6[4:1],5h[4:1],", ChartWarning.MultiTouch),
            "长按或前一段轨迹结束时换手，尾部判定余量不再占手");
        check(Has("(140){4}4h[16:5],7/5,", ChartWarning.MultiTouch) &&
            Has("(140){4}6<2[16:5],2<6[4:1],5h[4:1],", ChartWarning.MultiTouch),
            "跨过下一拍的长按或轨迹仍然占手");
        check(Has("(120){4}B2h[4:2],B2,", ChartWarning.Overlap), "Touch 不计多押仍检查同区重叠");

        var mixed = Timed(("1-5[4:1]", -500), ("1", 60), ("6", 1e10), ("1", 1e10), ("2", 1e10));
        mixed.Notes[1] = mixed.Notes[1] with { Stream = 2 };
        var stats = new AutoPreview(mixed.Notes);
        var report = new ChartHealth(mixed, stats, 2000, MuriAnalyzer.Check(mixed));
        check(report.Muri is [{ Kind: ChartWarning.SlideHeadTap, Related.Stream: 2 }, { Kind: ChartWarning.MultiTouch }] &&
            report.Findings.Count == 5 && mixed.Errors.Count == 0, "跨流按绝对时间检查，稀疏长曲和普通警告可共存");
        mixed.Errors.Add(new(0, "invalid"));
        check(MuriAnalyzer.Check(mixed).Count == 0, "语法错误期间不使用旧物件报告无理");

        const string body = "(120){4}135,7/7,E";
        var document = new Document("&title=Warnings\n&lv_5=12\n&inote_5=" + body);
        var map = codec.Parse(body);
        string before = document.Text;
        check(MuriAnalyzer.Check(map).Count == 2 && map.Errors.Count == 0 && document.ExportText().Contains("135,7/7") &&
            document.Text == before, "检测不写回正文，不阻止导出");
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Muri-");
        try
        {
            string path = Path.Combine(temp.FullName, "warnings.maiz");
            new ChartPackage(before, 5, 0, null, null, null, null).Write(path);
            check(new FileInfo(path).Length > 0 && ChartPackage.Inspect(path).Digest.Length > 0, "带无理警告的谱面包可正常导出、检查");
        }
        finally { temp.Delete(true); }
    }
}
