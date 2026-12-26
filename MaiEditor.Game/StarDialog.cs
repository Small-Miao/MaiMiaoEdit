namespace MaiEditor;

public partial class Studio
{
    void StarDialog()
    {
        if (pending.Active)
        {
            Msg(Ui.Tr("请先完成或取消绘制中的 Slide"));
            return;
        }
        double when = Snap(Time);
        string duration = "[" + slideLength + "]";
        var d = Popup(Ui.Tr("黄星与双星"), 690, 470);
        d.Caption(Ui.Tr("插入到 ") + Stamp(when) + Ui.Tr("   ·   可修改下方键位和时长"), 30, 104, 17, bright, true);
        DialogField field = null!;
        field = d.Field("1$/5", 30, 266, 630, Apply);
        d.InitialFocus = field;
        string[] titles = [Ui.Tr("静止黄星 + Tap"), Ui.Tr("旋转黄星 + Tap"), Ui.Tr("星头同押"), Ui.Tr("一头双轨"), Ui.Tr("双黄星"), Ui.Tr("双轨 + Break")];
        string[] values = ["1$/5", "1$$/5", $"1-5{duration}/3", $"1-4{duration}*-6{duration}",
            $"1-5{duration}/3-7{duration}", $"1-4{duration}*-6{duration}b"];
        for (int i = 0; i < titles.Length; i++)
        {
            int k = i;
            d.Button(titles[k], 30 + k % 3 * 213, 139 + k / 3 * 54, 204, 44, () => field.Text = values[k]);
        }
        d.Caption(Ui.Tr("同拍多个可打的头会变黄。两条以上滑轨会让轨道与引导星变黄。"), 30, 339, 16, gold);
        d.Actions(Ui.Tr("插入"), Apply);
        void Apply()
        {
            var raw = field.Text.Trim();
            if (raw.Length == 0 || raw.IndexOfAny([',', '(', '{', '|', '\r', '\n']) >= 0 ||
                raw.StartsWith('/') || raw.EndsWith('/') || raw.Contains("//"))
                throw new FormatException(Ui.Tr("请填写一组同拍物件"));
            var test = new Codec().Parse(raw + ",E");
            if (test.Errors.Count != 0 || test.Notes.Count == 0 || test.Notes.Any(n => n.Time != 0))
                throw new FormatException(Ui.Tr("请检查同拍物件、滑型和时长"));
            Put(raw, when);
            d.Close();
        }
    }
}
