using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    void OffsetDialog(bool global)
    {
        decimal current = global ? cfg.GlobalOffset : doc.FirstMilliseconds(doc.Level);
        bool all = true;
        var d = Popup(global ? "全局播放 Offset" : "谱面整体 Offset", 674, 456);
        d.Caption(global ? "本机所有歌曲  ·  画面、打击音和节拍器一起调整" : "音符和 BPM 一起移动。输入 1270 或 1.27s 均可延后 1.27 秒。", 30, 108);
        d.Caption(global ? "校准值  (ms)" : "平移量  (ms)", 30, 163, 18, bright, true);
        DialogField field = null!;
        field = d.Field(global ? cfg.GlobalOffset.ToString(CultureInfo.InvariantCulture) : "0", 202, 141, 215, Apply);
        d.InitialFocus = field;
        d.Button("− 10", 30, 204, 90, 40, () => StepBy(-10));
        d.Button("− 1", 128, 204, 90, 40, () => StepBy(-1));
        d.Button("+ 1", 226, 204, 90, 40, () => StepBy(1));
        d.Button("+ 10", 324, 204, 93, 40, () => StepBy(10));
        d.Button("归零", 434, 141, 210, 44, () => field.Text = "0");
        if (!global)
        {
            d.Button("首拍对齐播放线", 434, 204, 210, 40,
                () => field.Text = Format(Math.Round((decimal)Time - current, 3)));
            StudioButton scope = null!;
            scope = d.Button("范围    全部难度", 30, 312, 206, 40, ToggleScope);
            void ToggleScope()
            {
                all = !all;
                scope.Set(all ? "范围    全部难度" : "范围    仅当前难度", 16, 206, false);
            }
            d.Caption("Ctrl + Z 可撤销，保存后写入 maidata.txt。", 252, 333, 15);
        }
        else
        {
            d.Caption("−1000 至 +1000 ms · 整数", 434, 225, 15);
            d.Caption("仅保存在本机。音轨、背景视频和谱面文件保持原位。", 30, 333, 16);
        }
        d.Caption("正值延后，负值提前", 30, 274, 16, muted);
        var preview = d.Caption("", 202, 274, 17, cyan, true);
        d.Actions("应用", Apply);
        field.Current.BindValueChanged(_ => Refresh(), true);

        static string Format(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);
        decimal Value()
        {
            var text = field.Text.Trim();
            if (text.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
                text = text[..^2].TrimEnd();
            bool seconds = !global && (text.EndsWith("s", StringComparison.OrdinalIgnoreCase) || text.EndsWith("秒"));
            if (seconds)
                text = text[..^1].TrimEnd();
            if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value))
                throw new FormatException("请输入有效的毫秒数");
            if (seconds)
            {
                if (value < -10000000 || value > 10000000)
                    throw new FormatException("平移量超出范围");
                value *= 1000;
            }
            if (global && (value < -1000 || value > 1000 || value != decimal.Truncate(value)))
                throw new FormatException("请输入 −1000 至 1000 的整数");
            if (!global && (value < -10000000000m || value > 10000000000m))
                throw new FormatException("平移量超出范围");
            return value;
        }
        void StepBy(int delta)
        {
            decimal value = Value() + delta;
            field.Text = Format(global ? Math.Clamp(value, -1000, 1000) : value);
        }
        void Refresh()
        {
            try
            {
                decimal value = Value();
                preview.Text = (global ? "本机" : "当前难度首拍") + $"   {Format(current)}  →  {Format(global ? value : current + value)} ms";
                d.Status.Text = "";
            }
            catch (FormatException) { preview.Text = ""; }
        }
        void Apply()
        {
            decimal value = Value();
            if (global)
            {
                cfg.GlobalOffset = (int)value;
                BuildSounds();
                Store();
                Msg($"全局播放 Offset   {cfg.GlobalOffset:+0;-0;0} ms");
            }
            else if (value != 0)
            {
                doc.ShiftOffset(value, all);
                Reload();
                Msg((all ? "全部难度" : "当前难度") + $"   {Format(value)} ms");
            }
            d.Close();
        }
    }
}
