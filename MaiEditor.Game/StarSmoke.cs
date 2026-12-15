using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void StarAudit()
    {
        string root = Path.GetFullPath("MaiEditor.VisualTests/stars");
        Directory.CreateDirectory(root);
        void Shot(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var shot = await Host.TakeScreenshotAsync();
                await shot.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, 550);
        }
        cfg.Sfx = 0;
        var map = Document.Set(Document.Empty, "inote_5", "\n(120){4},,1-5[4:2]/3-7[4:2],,,,,,,,,,,,E");
        StartDocument(new Document(map), null, 1);
        var original = doc.Text;
        void Draw(string raw)
        {
            var s = Codec.ParseNote(raw + "[4:1]", 0, 0, 500).Slides.Single();
            var g = new Geometry(s);
            mouse = KeyAt(s.Parts[0].From);
            BeginStroke();
            for (int i = 1; i <= 100; i++)
            {
                mouse = OnDisc(g.Point(i / 100d));
                SampleStroke();
            }
            EndStroke();
            if (!pending.Complete || pending.Last != s.Parts[0].To)
                throw new InvalidOperationException("画笔识别失败 " + raw);
        }
        void BrushTest()
        {
            tool = 3;
            SetSlideMode(SlideMode.Brush);
            Draw("1pp5");
            CycleStroke(1);
            CycleStroke(-1);
            Draw("5-8");
            UndoStroke();
            Draw("5-8");
            if (pending.Build("", "4:1") != "1pp5-8[4:1]" || doc.Text != original)
                throw new InvalidOperationException("续画或草稿失败");
            Shot("brush", () =>
            {
                FinishSlide();
                if (doc.Text == original || !chart.Notes.Any(n => n.Raw == "1pp5-8[4:1]"))
                    throw new InvalidOperationException("画笔写入失败");
                doc.Undo();
                Reload();
                if (doc.Text != original)
                    throw new InvalidOperationException("画笔撤销失败");
                StarDialog();
                Shot("presets", () =>
                {
                    dialogs.Peek().Submit!();
                    if (modal || !chart.Notes.Any(n => n.Raw == "1$" && n.Each))
                        throw new InvalidOperationException("黄星插入失败");
                    File.WriteAllText(Path.Combine(root, "result.txt"), "OK StarEach GuideEach Stroke Candidates Continue Undo Insert");
                    Exit();
                });
            });
        }
        Scheduler.AddDelayed(() =>
        {
            Seek(865);
            Shot("heads", () =>
            {
                Seek(1750);
                Shot("guides", () =>
                {
                    if (guideStars.Count != 2 || guideStars.Any(s => s.Skin != "star_each"))
                        throw new InvalidOperationException("引导星颜色错误");
                    Seek(3500);
                    Scheduler.AddDelayed(BrushTest, 250);
                });
            });
        }, 450);
    }
}
