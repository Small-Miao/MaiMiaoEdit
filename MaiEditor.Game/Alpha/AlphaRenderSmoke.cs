#if !ANDROID
using MajdataEdit;

namespace MaiEditor;

public partial class Studio
{
    void RenderAlphaNotes(WindowChecks w)
    {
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
        w.Do(() =>
        {
            float unit = R / 480;
            bool HasWidth(string name, float pixels, int count = 1) =>
                Sprites(name).Count(t => Math.Abs(t.Width - unit * pixels) < .01f) == count;
            w.Check(HasWidth("tap", 122) && HasWidth("star", 126) && holdSlices.TryGetValue("hold", out var slices) &&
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
