namespace MaiEditor;

public partial class Studio
{
    void StarDialog()
    {
        if (pending.Active)
        {
            Msg("请先完成或取消绘制中的 Slide");
            return;
        }
        double when = Snap(Time);
        string duration = "[" + slideLength + "]";
        var d = Popup("黄星与双星", 690, 470);
        d.Caption("插入到 " + Stamp(when) + "   ·   可修改下方键位和时长", 30, 104, 17, bright, true);
        DialogField field = null!;
        field = d.Field("1$/5", 30, 266, 630, Apply);
        d.InitialFocus = field;
        string[] titles = ["静止黄星 + Tap", "旋转黄星 + Tap", "星头同押", "一头双轨", "双黄星", "双轨 + Break"];
        string[] values = ["1$/5", "1$$/5", $"1-5{duration}/3", $"1-4{duration}*-6{duration}",
            $"1-5{duration}/3-7{duration}", $"1-4{duration}*-6{duration}b"];
        for (int i = 0; i < titles.Length; i++)
        {
            int k = i;
            d.Button(titles[k], 30 + k % 3 * 213, 139 + k / 3 * 54, 204, 44, () => field.Text = values[k]);
        }
        d.Caption("同拍多个可打的头会变黄。两条以上滑轨会让轨道与引导星变黄。", 30, 339, 16, gold);
        d.Actions("插入", Apply);
        void Apply()
        {
            var raw = field.Text.Trim();
            if (raw.Length == 0 || raw.IndexOfAny([',', '(', '{', '|', '\r', '\n']) >= 0 ||
                raw.StartsWith('/') || raw.EndsWith('/') || raw.Contains("//"))
                throw new FormatException("请填写一组同拍物件");
            var test = new Codec().Parse(raw + ",E");
            if (test.Errors.Count != 0 || test.Notes.Count == 0 || test.Notes.Any(n => n.Time != 0))
                throw new FormatException("请检查同拍物件、滑型和时长");
            Put(raw, when);
            d.Close();
        }
    }
}
