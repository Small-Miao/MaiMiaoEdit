#if !ANDROID
using MajdataEdit;

namespace MaiEditor;

public partial class Studio
{
    void RenderAlphaNotes(WindowChecks w)
    {
        static SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32> Shot(string name) =>
            SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(
                Path.Combine("MaiEditor.VisualTests", "alpha-render", name + ".png"));

        void LoadAt(string notes, double time)
        {
            full = false;
            StartDocument(new Document("&title=Alpha\n&inote_5=(120){4}" + notes), null, 3);
            w.Check(chart.Errors.Count == 0, "合成谱可解析 " + string.Join(" ", chart.Errors.Select(e => e.Message)));
            full = true;
            Seek(time);
        }

        IEnumerable<Sprite> Sprites(string skin) =>
            alphaDisc.Sprites.Take(alphaDisc.Used).Where(t => t.Texture == Skin(skin) && t.Alpha > .01f);

        w.Do(() =>
        {
            cfg.Scale = 1.1f;
            cfg.StarScale = 1;
            cfg.StarTrail = cfg.StarLinger = 0;
            cfg.NoteGuides = cfg.ShowJudgeInfo = cfg.ShowComboInfo = cfg.ShowJudgeText = cfg.Markers = cfg.RhythmLines = false;
            cfg.ComboDisplay = EditorComboIndicator.None;
            cfg.Paths = true;
            LoadAt("2!<B8-B7-7m[0##10],,,,,,,,E", 533);
        });
        w.Until("跨触区的 Mine 路径使用统一箭头间距和正常星星底图", () =>
            onAlphaSurface && Sprites("slide").Count() == 22 && Sprites("star").Count() == 1);
        w.Shot("mine");
        w.Do(() => Seek(6270));
        w.Until("星星通过弯道，走过的箭头退场", () => Sprites("slide").Count() == 9);
        w.Shot("corner");
        w.Do(() => Seek(8730));
        w.Until("末段不挤压箭头", () => Sprites("slide").Count() == 2);
        w.Shot("tail");

        w.Do(() => LoadAt(",,1~[2-6[4:4]]/2$~[3-7[4:4]]/3h[16:1]~[4-8[4:4]]/B4~[5-1[4:4]]/Ch[4:2]~[6-2[4:4]],,,,,,,,E", 1350));
        w.Until("五类继承物件可见，无额外引导星和箭头", () =>
            alphaDisc.Targets.Count(t => t.n.Carrier) == 5 && alphaDisc.Stars.Count == 0 && !Sprites("slide").Any());
        w.Shot("carrier");
        w.Do(() => cfg.DxSkin = true);
        w.Until("DX 切换五种继承物件，Hold 使用独立的三片贴图", () =>
            Sprites("tap").Any() && Sprites("star").Any() && Sprites("touch").Count() == 4 &&
            holdSlices.TryGetValue(SkinPath("hold", true), out var dx) && holdSlices.TryGetValue(SkinPath("hold", false), out var old) &&
            dx[0] != old[0] && alphaDisc.Sprites.Take(alphaDisc.Used).Count(s => dx.Contains(s.Texture)) == 3);
        w.Shot("carrier-dx");
        w.Do(() => cfg.DxSkin = false);
        w.Until("经典贴图和判定位置恢复", () => Sprites("tap").Any() && Sprites("star").Any() &&
            alphaDisc.Targets.Count(t => t.n.Carrier) == 5 && holdSlices.TryGetValue(SkinPath("hold", false), out var parts) &&
            alphaDisc.Sprites.Take(alphaDisc.Used).Count(s => parts.Contains(s.Texture)) == 3);
        w.Do(() =>
        {
            float unit = R / 480;
            bool HasWidth(string name, float pixels, int count = 1) =>
                Sprites(name).Count(t => Math.Abs(t.Width - unit * pixels) < .01f) == count;
            w.Check(HasWidth("tap", 122) && HasWidth("star", 126) && holdSlices.TryGetValue(SkinPath("hold", false), out var slices) &&
                alphaDisc.Sprites.Take(alphaDisc.Used).Count(t => slices.Contains(t.Texture) && Math.Abs(t.Width - unit * 122) < .01f) == 3, "Tap、星形与 Hold 各自使用原生宽度");
            w.Check(Sprites("touch").Count() == 4 && Sprites("touch_point").Count() == 2 &&
                Sprites("touchhold_border").Count() == 1, "Touch 与 Touch Hold 具有独立中心、四瓣和进度圈");
            cfg.StarScale = 2;
            cfg.StarLinger = 600;
            Seek(2720);
        });
        w.Until("改变引导星倍率不放大继承贴图", () =>
            Sprites("tap").Any(t => Math.Abs(t.Width - 122 * R / 480) < .01f && t.Rotation == 0) &&
            Sprites("star").Any(t => Math.Abs(t.Width - 126 * R / 480) < .01f));
        w.Shot("carrier-end");
        w.Do(() => Seek(3100));
        w.Until("继承物件不受引导星残留影响", () => !alphaDisc.Targets.Any(t => t.n.Carrier));
        w.Do(() => Seek(1400));
        w.Until("回拖恢复继承物件", () => alphaDisc.Targets.Count(t => t.n.Carrier) == 5);
        w.Do(() => Seek(950));
        w.Until("回到起拍前完全隐藏", () => !alphaDisc.Targets.Any(t => t.n.Carrier));
        w.Do(() => LoadAt(",,<SIZE*tap=(1.5,0.75)><ANGLE*tap=45><ALPHA*tap=0.5>1x~[1-5[4:4]],,,,E", 1350));
        w.Until("借轨 Tap 命中头部尺寸、角度、透明度并带有 EX 光圈", () =>
            Sprites("tap").Any(t => t.Scale == new Vector2(1.5f, .75f) && t.Rotation == -45 && Math.Abs(t.Alpha - .5f) < .001f)
            && Sprites("tap_ex").Count() == 1);
        w.Shot("carrier-style");
        w.Do(() =>
        {
            cfg.NoteGuides = true;
            LoadAt("<SIZE*tap=(0.2,1.2,2,linear)><ALPHA*tap=0.65>,,1~[2-6[4:4]]," +
                "<ALPHAV*tapline=0.2>,<ALPHAV*tapline=NULL>,,,E", 1200);
        });
        w.Until("借轨动画在显示时已有进度且导引线继承透明度", () =>
            Sprites("tap").Any(t => Math.Abs(t.Scale.X - .73392857f) < .001f) &&
            Sprites("Guide_Normal").Count(t => Math.Abs(t.Alpha - .65f) < .001f) == 1);
        w.Shot("carrier-guide");
        w.Do(() => Seek(1700));
        w.Until("独立引导线指令不影响头部", () =>
            Sprites("tap").Any(t => Math.Abs(t.Alpha - .65f) < .001f) &&
            Sprites("Guide_Normal").Any(t => Math.Abs(t.Alpha - .2f) < .001f));
        w.Do(() => Seek(2080));
        w.Until("清除引导线指令后回到物件透明度", () =>
            Sprites("Guide_Normal").Any(t => Math.Abs(t.Alpha - .65f) < .001f));
        w.Do(() => cfg.NoteGuides = false);
        w.Until("关闭引导线后不再绘制", () => !Sprites("Guide_Normal").Any());
        w.Do(() => LoadAt("8,,XC[4:4]/XE1[4:2],XB1[4:1],,,,,,E", 780));
        w.Until("噪域预警先于遮罩出现", () => noiseFrame.Warnings.Length == 2 && noiseFrame.Active.Length == 0);
        w.Shot("noise-warning");
        w.Do(() => Seek(1220));
        w.Until("中心区、E1 和 B1 分别进入生效或预警", () =>
            noiseFrame.Active.Length == 2 && noiseFrame.Warnings is [{ Sensor: 8 }]);
        w.Shot("noise-live");
        w.Do(() => Seek(1550));
        w.Until("相邻噪域沿公共边展开", () => noiseFrame.Active.Any(p => p.Sensor == 8) && noiseFrame.Warnings.Length == 0);
        w.Shot("noise-grow");
        w.Do(() => Seek(1780));
        w.Until("三块相邻区域使用同一层遮罩", () => noiseFrame.Active.Length == 3 && noiseFrame.Borders.Length == 0);
        w.Shot("noise-merged");
        w.Do(() => Seek(2900));
        w.Until("末尾只剩收缩的中心区", () => noiseFrame.Active is [{ Sensor: 16 }]);
        w.Shot("noise-shrink");
        w.Do(() => Seek(3000));
        w.Until("结束时清空所有噪域", () => noiseFrame == NoiseFrame.Empty);
        w.Shot("noise-clear");
        w.Do(() => Seek(1220));
        w.Until("暂停回拖恢复噪域", () => noiseFrame.Active.Length == 2 && noiseFrame.Warnings.Length == 1);
        w.Shot("noise-repeat");
        w.Do(() => LoadAt("<COLOR*blockarea=0080FF><ALPHA*blockarea=0.7><SIZE*blockarea=(0.9,1.2)>" +
            "<ROTATE*(Instant,90,4:4,True)><MOVE*(Instant,0.1,0.1,4:4,False)>,,XE1[4:4],,,,,E", 1270));
        w.Until("染色噪域与旋转后的触区一致", () => noiseFrame.Active is [{ Sensor: 25, Color.Z: 1, Color.W: .7f }]
            && Math.Abs(alphaDisc.Rotation) > 1);
        w.Shot("noise-style");
        w.Do(() =>
        {
            // 既检查物件状态也读取最终帧，避免着色器未绑定、遮罩上下翻转或拖动后残影时误报成功。
            using var warning = Shot("noise-warning");
            using var active = Shot("noise-live");
            using var repeated = Shot("noise-repeat");
            using var clear = Shot("noise-clear");
            using var styled = Shot("noise-style");
            int ready = 0, field = 0, border = 0, residue = 0, changed = 0, blue = 0;
            var e1 = alphaDisc.ToScreenSpace(OnDisc(NoiseField.Centre(25) / NoiseField.Radius));
            for (int dy = -15; dy <= 15; dy++)
            for (int dx = -15; dx <= 15; dx++)
            {
                int x = active.Width / 2 + dx, y = active.Height / 2 + dy;
                var red = active[x, y];
                var warm = warning[x, y];
                var cool = styled[(int)e1.X + dx, (int)e1.Y + dy];
                if (warm.R > warm.G && warm.G > 3) ready++;
                if (red.R > red.G + 15) field++;
                if (cool.B > cool.R + 12) blue++;
                if (clear[x, y].R > 0) residue++;
                if (red != repeated[x, y]) changed++;
            }
            for (int y = active.Height / 3; y < active.Height * 2 / 3; y++)
            for (int x = active.Width / 3; x < active.Width * 2 / 3; x++)
            {
                var c = active[x, y];
                if (c.R > 185 && c.G is > 45 and < 95 && c.B == c.G) border++;
            }
            w.Check(ready > 850 && field > 850 && border > 100, "预警、活跃填充与第一圈硬边均已绘入最终帧");
            w.Check(residue == 0 && changed == 0, "结束无残留，回拖到同一时刻中心像素完全一致");
            w.Check(blue > 800, "带颜色的生效区与移动旋转后的传感器中心重合");
        });

        if (args.FirstOrDefault(a => a.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) is { } file)
        {
            double time = double.Parse(args.First(a => a.StartsWith("--at="))[5..], System.Globalization.CultureInfo.InvariantCulture) * 1000;
            string source = File.ReadAllText(file);
            w.Do(() =>
            {
                full = false;
                cfg.StarScale = 1;
                cfg.StarLinger = 0;
                StartDocument(new Document(source), null, 3);
                full = true;
                Seek(time);
            });
            w.Until("外部谱面定位并保留原文", () => onAlphaSurface && doc.Text == source && Math.Abs(VisualTime - time) < 1);
            w.Shot("external");
        }
    }
}
#endif
