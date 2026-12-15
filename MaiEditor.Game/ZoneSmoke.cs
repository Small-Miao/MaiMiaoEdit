using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void ZoneAudit()
    {
        var root = Path.GetFullPath("MaiEditor.VisualTests/zones");
        Directory.CreateDirectory(root);
        void Shot(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var shot = await Host.TakeScreenshotAsync();
                await shot.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, name == "start" ? 1850 : 580);
        }
        void Click(string name, bool allowed = true)
        {
            var cell = Sensor.All.Single(s => s.Name == name);
            mouse = OnDisc(cell.Centre);
            if (HoverZone() != cell || CanPick(cell) != allowed)
                throw new InvalidOperationException("触摸区命中错误 " + name);
            PickZone();
        }
        StartDocument(new Document(Document.Set(Document.Empty, "inote_5", "\n(120){4},,,,,,,,,E")), null, 1);
        cfg.Sfx = 0;
        cfg.Sensors = cfg.Numbers = false;
        tool = 3;
        var original = doc.Text;
        Shot("start", () =>
        {
            Click("C", false);
            Click("A1");
            Click("D5", false);
            if (touchRoute?.Waypoints.Count != 0 || pending.Complete)
                throw new InvalidOperationException("红区改变了草稿");
            Shot("choices", () =>
            {
                Click("B2");
                Click("C");
                if (touchRoute?.Preview?.Shape != "z")
                    throw new InvalidOperationException("未预览 z");
                Shot("curve", () =>
                {
                    Click("A5");
                    Click("A8");
                    UndoZone();
                    UndoZone();
                    if (touchRoute?.Preview?.Shape != "z")
                        throw new InvalidOperationException("撤销后途经点丢失");
                    Click("A5");
                    Click("A8");
                    if (pending.Build("", slideLength) != "1z5-8[4:1]" || doc.Text != original)
                        throw new InvalidOperationException("触摸区连段失败");
                    Shot("chain", () =>
                    {
                        FinishSlide();
                        if (chart.Notes.Single().Raw != "1z5-8[4:1]")
                            throw new InvalidOperationException("连段提交错误");
                        doc.Undo();
                        Reload();
                        if (doc.Text != original || pending.Active || touchRoute != null)
                            throw new InvalidOperationException("撤销未恢复");
                        Click("A1");
                        Click("C");
                        Click("B4");
                        Click("B6");
                        FinishSlide();
                        if (chart.Notes.Single().Raw != "1w5[4:1]" || cfg.Sensors || cfg.Numbers)
                            throw new InvalidOperationException("预览提交错误");
                        File.WriteAllText(Path.Combine(root, "result.txt"), "OK 33 zones, blocked, preview, z, chain, undo, fan, settings");
                        Exit();
                    });
                });
            });
        });
    }
}
