#if !ANDROID
using osu.Framework.Graphics.Shapes;
using SixLabors.ImageSharp.PixelFormats;
using Image = SixLabors.ImageSharp.Image;
using Frame = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace MaiEditor;

public partial class Studio
{
    // 颜色固定的测试图与实际圆盘使用同一个渲染目标，排除歌曲、皮肤与字体差异。
    void RenderAlphaFilters(WindowChecks w)
    {
        static Frame Shot(string name) => Image.Load<Rgba32>(Path.Combine("MaiEditor.VisualTests", "alpha-effects", name + ".png"));
        static Box Region(float x, float y, float width, float height, Color4 color) => new()
        {
            RelativePositionAxes = Axes.Both, RelativeSizeAxes = Axes.Both,
            Position = new(x, y), Size = new(width, height), Colour = color
        };
        w.Do(() =>
        {
            using var block = new Frame(256, 256);
            using var spark = new Frame(128, 128);
            block[3, 255] = new Rgba32(77, 24, 0, 255);
            spark[1, 127] = new Rgba32(135, 27, 0, 255);
            using var a = new MemoryStream();
            using var b = new MemoryStream();
            var png = new SixLabors.ImageSharp.Formats.Png.PngEncoder();
            block.Save(a, png);
            spark.Save(b, png);
            a.Position = b.Position = 0;
            var packed = NoiseCompositor.ReadPattern(a, b);
            w.Check(packed is { Length: 65536 } && packed[3].R == 77 && packed[3].G == 135 &&
                packed[258].G == 135 && packed[4].G == 0 && packed[515].G == 0,
                "噪域皮肤使用两张图的红通道，翻转纵轴并保持闪点的最近邻采样");
            a.Position = b.Position = 0;
            w.Check(NoiseCompositor.ReadPattern(b, a) == null, "噪域皮肤尺寸不符时回退到程序生成纹理");
        });
        var white = Region(.25f, .25f, .375f, .125f, Color4.White);
        var pattern = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Children =
            [
                Region(0, 0, 1, 1, Color4.Black), white,
                Region(.7f, .47f, .12f, .11f, Color4.Red),
                Region(.2f, .62f, .13f, .07f, Color4.Blue)
            ]
        };
        w.Do(() =>
        {
            cfg.ShowJudgeInfo = cfg.ShowComboInfo = cfg.ShowJudgeText = cfg.Markers = cfg.RhythmLines = false;
            alphaSurface.Add(pattern);
        });

        void Scene(string name, string effects, double time = 1250, string notes = "1,,,,,,E", bool card = true)
        {
            w.Do(() =>
            {
                full = false;
                pattern.Alpha = card ? 1 : 0;
                white.X = .25f;
                StartDocument(new Document("&title=Filters\n&inote_5=(120){4}" + effects + notes), null, 3);
                w.Check(chart.Errors.Count == 0, name + " " + string.Join(" ", chart.Errors.Select(e => e.Message)));
                full = true;
                Seek(time);
            });
            w.Until("画面已定位 " + name, () => onAlphaSurface && screen != null && Math.Abs(screen.Time * 1000 - time) < 1);
            w.Shot(name);
        }

        Scene("original", "<GLITCH*(False)>");
        Scene("flip", "<FLIP*(True,0,False)>");
        Scene("notes-only", "<FLIP*(True,0,True)>");
        Scene("shake", "<SHAKE*(True,1,18)>", 500);
        Scene("gaussian", "<GAUSSIAN*(True,7)>");
        Scene("glitch", "<GLITCH*(True,1)>");
        Scene("neon", "<NEON*(True,1)>");
        Scene("rainbow", "<RAINBOW*(True,1)>");
        Scene("separate", "<SPLIT*(True,1)>");
        Scene("stack", "<NEON*(True,1)><BLOOM*(True,1)><SATURATION*(True,1)><INVERT*(True,1)>");
        Scene("tint", "<INVERT*(True,1)><FLASH*(True,-1)><TINT*(True,00FF00,1)>");
        Scene("black", "<VIGNETTE*(True,1)>");
        Scene("trail", "<TRAIL*(True,1)>");
        w.Do(() =>
        {
            white.X = .52f;
            Seek(1260);
        });
        w.Shot("trail-next");
        w.Do(() => Seek(1250));
        w.Shot("trail-reset");
        w.Do(() =>
        {
            using var original = Shot("original");
            using var flip = Shot("flip");
            using var noteFlip = Shot("notes-only");
            using var shake = Shot("shake");
            using var blur = Shot("gaussian");
            using var glitch = Shot("glitch");
            using var neon = Shot("neon");
            using var rainbow = Shot("rainbow");
            using var split = Shot("separate");
            using var graded = Shot("stack");
            using var tint = Shot("tint");
            using var dark = Shot("black");
            using var trail = Shot("trail-next");
            using var reset = Shot("trail-reset");
            int width = original.Width, height = original.Height;
            int x = width / 4, y = height / 4, cy = y + height / 16;
            w.Check(original[x + 40, cy].R > 250 && original[x - 15, cy].R == 0, "基准帧使用测试图实际边界");
            w.Check(flip[x + 40, cy].R < 5 && flip[x + 40, height - cy].R > 250 &&
                noteFlip[x + 40, cy].R > 250, "全屏和仅音符镜像的作用层不同");
            int sx = x + (int)Math.Round(width * 19d / 1280), sy = y - (int)Math.Round(height * 3d / 800);
            w.Check(shake[sx - 1, cy].R < 100 && shake[sx + 1, cy].R > 200 &&
                shake[sx + 22, sy - 1].R < 100 && shake[sx + 22, sy + 1].R > 200, "抖动与参考帧的像素偏移一致");
            w.Check(blur[x - 3, cy].R is > 43 and < 57 && blur[x - 10, cy].R < 5 && blur[x - 3, y - 3].R < 5,
                "高斯模糊四个轴向采样，斜角不串色");
            int shifted = 0, colored = 0, postColor = 0, primary = 0;
            for (int j = y + 3; j < y + height / 8 - 3; j++)
                for (int i = x - 35; i < x + 35; i++)
                {
                    var c = glitch[i, j];
                    if (c.R != c.G || c.G != c.B) colored++;
                    if (Math.Abs(c.R - original[i, j].R) > 20) shifted++;
                    var g = graded[i, j];
                    if (g.R != g.G || g.G != g.B) postColor++;
                    var n = neon[i, j];
                    if (n.B > 200 && n.R < 10) primary++;
                }
            w.Check(shifted > 10 && colored == 0, "故障按横带移位且不产生额外分色");
            w.Check(primary > 50 && postColor == 0, "霓虹只提取亮边，并在去饱和与反色之前叠加");
            w.Check(rainbow[x + 60, cy].R != rainbow[x + 60, cy].B, "彩虹使用极角着色");
            // 该横条从下数是索引 5。采样坐标向右移动 6.5% 屏宽，左边界随之向左移动。
            int shiftedEdge = x - (int)Math.Round(width * .065);
            w.Check(split[shiftedEdge - 4, cy].R < 5 && split[shiftedEdge + 4, cy].R > 250,
                "分带错位以左下原点分成八条");
            w.Check(tint[x + 40, cy] is { R: < 5, G: > 250, B: < 5 } && dark[x + 40, cy].R < 5,
                "闪光后染色与完全闭合的光圈");
            w.Check(trail[x + 40, cy].R > 240 && reset[x + 40, cy].R == 0, "历史帧在移动时保留，回拖后重建");
        });

        Scene("glass-zero", "<SHATTER*(True,1)>", 0);
        Scene("glass-cracked", "<SHATTER*(True,0.3)>", 600);
        Scene("glass-moving", "<SHATTER*(True,1)>", 630);
        Scene("glass-replay", "<SHATTER*(True,0.3)>", 600);
        w.Do(() =>
        {
            using var original = Shot("original");
            using var zero = Shot("glass-zero");
            using var cracked = Shot("glass-cracked");
            using var flying = Shot("glass-moving");
            using var replay = Shot("glass-replay");
            int changed = 0, missing = 0, transmitted = 0, impact = 0, mismatch = 0;
            for (int y = 10; y < original.Height * 4 / 5; y++)
            for (int x = 10; x < original.Width - 10; x++)
            {
                if (original[x, y].R > 250 && original[x, y].B > 250)
                {
                    if (cracked[x, y].R > 160) transmitted++;
                    if (flying[x, y].R < 10) missing++;
                }
                // 第一帧已经出现中心冲击光，按上游指数衰减计算，基准图只提供透射部分。
                double dx = x + .5 - original.Width * .5, dy = y + .5 - original.Height * .5;
                double light = Math.Pow(2, -31 * Math.Sqrt(dx * dx + dy * dy) / original.Height) * .16 * .8 * 255;
                double expected = Math.Min(255, original[x, y].R + light);
                if (Math.Abs(expected - zero[x, y].R) > 3) impact++;
                if (Math.Abs(cracked[x, y].R - original[x, y].R) > 8) changed++;
                if (cracked[x, y] != replay[x, y]) mismatch++;
            }
            int area = original.Width * original.Height;
            w.Check(GlassGeometry.Vertices.Select(v => v.Shard).Distinct().Count() == 66, "固定种子产生 66 片玻璃");
            w.Check(impact < area / 2000 && zero[original.Width / 2, original.Height / 2].R is > 28 and < 36 && transmitted > area * .04 && changed > area * .006,
                $"碎裂初始透射与边缘折射，初始误差 {impact}、透射 {transmitted}、折射 {changed}");
            w.Check(missing > area * .012 && mismatch == 0,
                $"飞散打开空隙并支持回拖，移出 {missing}、回拖差异 {mismatch}");
        });

        const string noise = "<COLOR*blockarea=0080FF><MOVE*(True,0.10,0.12,0,False)>";
        Scene("area-flip", noise + "<FLIP*(True,0,False)>", 1270, ",,XE1[4:4],,,,,E", false);
        Scene("area-notes", noise + "<FLIP*(True,0,True)>", 1270, ",,XE1[4:4],,,,,E", false);
        w.Do(() =>
        {
            using var scene = Shot("area-flip");
            using var objects = Shot("area-notes");
            var sensor = alphaDisc.ToScreenSpace(OnDisc(NoiseField.Centre(25) / NoiseField.Radius));
            int x = (int)sensor.X, y = (int)sensor.Y;
            int covered = 0, stale = 0;
            for (int dy = -12; dy <= 12; dy++)
            for (int dx = -12; dx <= 12; dx++)
            {
                var a = scene[x + dx, y + dy];
                var b = objects[x + dx, y + dy];
                if (a.B > a.R + 16 && b.B > b.R + 16) covered++;
                var before = scene[x + dx, scene.Height - 1 - y + dy];
                if (before.B > before.R + 16) stale++;
            }
            w.Check(y > scene.Height / 2 && covered > 555 && stale == 0,
                $"全屏与物件镜像的噪域在反射后的传感器重合，覆盖 {covered}/625，原位置残留 {stale}");
        });

        w.Do(() =>
        {
            cfg.Scale = .8f;
            alphaBackground.Add(Region(0, 0, 1, 1, Color4.White));
        });
        Scene("open-cover", "<INNERBRIGHTNESS*(0)><OUTERBRIGHTNESS*(0)><JUDGELINE*False>", 1250, ",,,,,,,,1,E", false);
        w.Do(() =>
        {
            using var background = Shot("open-cover");
            w.Check(background[background.Width / 2, background.Height / 2].R > 245,
                "关闭内外暗度后完整显示底图");
        });
        Scene("moving-cover", "<INNERBRIGHTNESS*(0)><OUTERBRIGHTNESS*(1)><JUDGELINE*False>" +
            "<MOVE*(True,0.1,0,0,False)><ZOOM*(True,1.2)>", 1250, ",,,,,,,,1,E", false);
        w.Do(() =>
        {
            using var image = Shot("moving-cover");
            int Brightness(float x, float y)
            {
                var point = alphaDisc.ToScreenSpace(centre + new Vector2(x, y) * R);
                return image[(int)point.X, (int)point.Y].R;
            }
            int right = Brightness(.92f, 0), left = Brightness(-1.07f, 0), top = Brightness(0, -.93f);
            w.Check(right > 245 && left < 10 && top > 245 && alphaDisc.Scale.X > 1.1f,
                $"圆盘内外遮罩跟随平移和缩放，内侧 {right}/{top} 外侧 {left}");
        });
    }
}
#endif
