using System.Numerics;
using MaiEditor;

internal static class NoiseTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        AlphaPlayback Read(string notes)
        {
            var chart = codec.Parse("(120){4}" + notes + "E", 0);
            check(chart.Errors.Count == 0, notes + " " + string.Join(" / ", chart.Errors.Select(e => e.Message)));
            return new(chart);
        }

        var projection = Matrix3x2.CreateScale(.1f) * Matrix3x2.CreateTranslation(.5f, .5f);
        var mask = new NoiseMask(160, 100);
        int Count(NoiseFrame frame)
        {
            mask.Fill(frame.Active, projection);
            int total = 0;
            for (int y = 0; y < mask.Height; y++)
            for (int x = 0; x < mask.Width; x++)
                if (mask.Data[(y * mask.Width * 2 + x) * 4] != 0) total++;
            return total;
        }

        var sampler = Read(",,XC[4:4]/XE1[4:2],XB1[4:1],,,,,,");
        var field = new NoiseField(sampler);
        check(field.Sample(0) == NoiseFrame.Empty, "远在预警之前无噪域");
        var warning = field.Sample(780);
        check(warning is { Warnings.Length: 2, Borders.Length: 2, Active.Length: 0 } &&
            warning.Warnings.All(p => p.Flash is > 0 and < .1f && p.Color.W is > .45f and < 1),
            "C 和 E1 各有一条轮廓和按谱面时间计算的白闪");
        check(field.Sample(1000) is { Warnings.Length: 0, Active.Length: 2 } &&
              field.Sample(1220) is { Warnings: [{ Sensor: 8 }], Active.Length: 2 }, "预警和生效在起拍处分离");
        int baseArea = Count(field.Sample(1500)), entering = Count(field.Sample(1550)), merged = Count(field.Sample(1780));
        check(baseArea > 0 && baseArea < entering && entering < merged, "从已有噪域的公共边展开");
        check(Count(field.Sample(1970)) < merged && field.Sample(2000).Active is [{ Sensor: 16 }],
            "相邻噪域收回，结束时不再阻塞");
        check(Count(field.Sample(2900)) < Count(field.Sample(2500)) && field.Sample(3000) == NoiseFrame.Empty,
            "孤立噪域向中心收缩并精确退场");
        check(Count(field.Sample(1550)) == entering && field.Sample(780).Warnings[0].Flash == warning.Warnings[0].Flash,
            "回拖时重新采样，不依赖历史帧");

        int faces = 0, outlines = 0;
        warning.VisitWarnings((patch, a, b, c, flash) => { if (flash < 0) outlines++; else faces++; });
        check(faces == warning.Warnings.Sum(p => p.Points.Length - 2) &&
            outlines == warning.Borders.Sum(p => p.Points.Length * 2), "预警三角扇和轮廓内描边完整");
        var pattern = NoisePattern.Create();
        check(pattern.Length == 256 * 256 * 4 && pattern.SequenceEqual(NoisePattern.Create()) &&
            pattern[3] == 255 && NoisePattern.GlowWeights().All(w => w >= .01f), "桌面和网页可重建相同的闪点图与光晕");
        var connected = new NoiseField(Read(",,XC[8:1]/XB1[8:1]/XB8[8:1],"));
        check(connected.Sample(750) is { Warnings.Length: 3, Borders.Length: 1 }, "相邻预警去掉内部边");
        check(Count(connected.Sample(1001)) == Count(connected.Sample(1249)), "不超过 250ms 的脉冲完整显示");
        var pulse = new NoiseField(Read(",,XD1,"));
        check(pulse.Sample(850).Warnings.Length == 1 && pulse.Sample(1000) == NoiseFrame.Empty,
            "零长度只预警，不出现一帧遮罩");

        var hs = new NoiseField(Read("<HS*blockarea=2>,,XC[4:1],"));
        check(hs.Sample(700) == NoiseFrame.Empty && hs.Sample(900).Warnings.Length == 1,
            "blockarea 的 HS 缩短预警距离");
        var overlap = new NoiseField(Read("<COLOR*blockarea=FF0000>XC[4:4],<COLOR*blockarea=00FF00>XC[4:1],,,,"));
        check(overlap.Sample(499).Active is [{ Color.X: 1 }] && overlap.Sample(500).Active is [{ Color.Y: 1 }] &&
            overlap.Sample(1000).Active is [{ Color.X: 1 }] && Count(overlap.Sample(999)) == Count(overlap.Sample(1000)),
            "同区后开始的事件优先，结束后恢复底层外观，连续跨度不中断");

        var styled = new NoiseField(Read("<SIZE*2><ALPHA*0.1><COLOR*FFFFFF>XB1[4:4]," +
            "<COLORV*blockarea=0080FF><ALPHAV*blockarea=0.5><SIZEV*blockarea=(0.5,1)>,,,"));
        var before = styled.Sample(250);
        var after = styled.Sample(750);
        check(before.Active is [{ Color.X: 1, Color.Y: 0, Color.W: 1 }] &&
            after.Active is [{ Color.X: 0, Color.Z: 1, Color.W: .5f }] &&
            Math.Abs(Count(after) * 2 - Count(before)) < 20, "噪域只接受专用的尺寸、透明度和颜色，实时轨即时覆盖");

        var streams = Read("\n@{4}XC[4:4],\nXC[4:1],,,,");
        check(new NoiseField(streams).Sample(700).Active.Length == 1 &&
            new NoiseField(streams, 0).Sample(700) == NoiseFrame.Empty &&
            new NoiseField(streams, 1).Sample(700).Active.Length == 1,
            "单流查看时不借用其他流的活动时长");

        var cell = new NoisePatch(16, sampler.NoiseNotes[0], [new(.5f, .5f), new(.55f, .5f), new(.55f, .55f), new(.5f, .55f)], new(1, 0, 0, .5f));
        var small = new NoiseMask(20, 20);
        check(small.Fill([cell, cell with { Color = new(0, 1, 0, 1) }], Matrix3x2.Identity), "重叠遮罩有命中");
        byte At(int x, int y, int channel = 0) => small.Data[(y * 40 + x) * 4 + channel];
        check(At(10, 10) == 255 && At(10, 9) == 0 && At(30, 10) == 255 && At(30, 10, 3) == 128 &&
            At(30, 2) == 255 && At(30, 1) == 0, "先写入的颜色优先，光晕样式填充八格但不扩大遮罩");
        check(small.Fill([cell], Matrix3x2.CreateScale(1, -1) * Matrix3x2.CreateTranslation(0, 1)) &&
            At(10, 9) == 255 && At(10, 10) == 0, "镜像后按反向顶点顺序正确采样");
        check(small.Fill([cell], Matrix3x2.Identity) && small.Changed &&
            small.Fill([cell with { Points = cell.Points.ToArray() }], Matrix3x2.Identity) && !small.Changed, "稳定的区域沿用原遮罩");
        cell.Points[0] -= new Vector2(.1f);
        check(small.Fill([cell], Matrix3x2.Identity) && small.Changed &&
            small.Fill([cell with { Color = Vector4.One }], Matrix3x2.Identity) && small.Changed, "顶点或颜色改变时重绘遮罩");
        check(!small.Fill([], Matrix3x2.Identity) && small.Data.All(value => value == 0), "无活动遮罩时颜色一起清空");
    }
}
