using System.Globalization;
using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const int fieldTop = 255, fieldWindow = 257, fieldHeight = 39, groupHeight = 31;
        static readonly string[] sections = ["内容与资源", "空间变换", "颜色与过渡曲线"];
        readonly record struct FieldRow(int Y, int Section, int Left, int Right = -1);
        readonly List<FieldRow> fieldRows = [];
        int foldedSections, fieldExtent;
        int FieldToolsY => fieldTop + Math.Min(fieldExtent, fieldWindow) + 10;
        int MaxFieldScroll => Math.Max(0, fieldExtent - fieldWindow);

        // 单行摘要留一个字符给省略号，保留原文的完整 Unicode 字符。
        static string Summary(string value, int limit = 36)
        {
            string plain = value.Replace('\r', ' ').Replace('\n', ' ');
            return plain.Length <= limit ? plain : ShortTitle(plain, limit - 1);
        }

        // 单位只用于显示。带冒号的是分拍表达式，不能当作秒数解释或写回。
        static string FieldValue(AlphaArgument arg, string value)
        {
            if (value.Length == 0) return "默认";
            if (arg.Kind == AlphaValueKind.Duration && !value.Contains(':') &&
                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                return value + " s";
            return arg.Label == "字号" ? value + " px" : value;
        }

        static string InspectorHint(string name) => name switch
        {
            "TEXT" => "暂停后拖动字幕改位置，横拖数值标签微调",
            "MOVE" => "可拖动十字手柄或横拖数值标签微调",
            _ => "点击数值编辑，横拖带双箭头的标签微调"
        };

        static string SectionTitle(int group, string name) =>
            group == 1 && name == "TEXT" ? "空间变换   ·   相对画面坐标" : sections[group];

        static int Section(AlphaArgument arg)
        {
            if (arg.Kind == AlphaValueKind.Color || arg.Label is "暗度" or "缓动" or "过渡" or "渐变" or "出现方式"
                or "渐入" or "停留" or "渐出" or "幂次") return 2;
            if (arg.Kind == AlphaValueKind.Scale || arg.Label is "横坐标" or "纵坐标" or "水平偏移" or "垂直偏移"
                or "图层" or "原点" or "倍率" or "缩放" or "出生半径" or "终点半径" or "方向" or "移动 PV" or "旋转 PV"
                || arg.Label.Contains("角度") || arg.Label.EndsWith("倍率", StringComparison.Ordinal)) return 1;
            return 0;
        }

        bool Folded(int group) => (foldedSections & (1 << group)) != 0;

        // 保留原参数索引，改变显示顺序不会改变写回时的文本范围。短指令保留完整步进控件。
        void LayoutFields(IReadOnlyList<AlphaArgument> args)
        {
            fieldRows.Clear();
            fieldExtent = 0;
            for (int group = 0; group < sections.Length; group++)
            {
                var indices = Enumerable.Range(0, args.Count).Where(i => Section(args[i]) == group).ToList();
                if (indices.Count == 0) continue;
                if (args.Count > 2)
                {
                    fieldRows.Add(new(fieldExtent, group, -1));
                    fieldExtent += groupHeight;
                    if (Folded(group)) continue;
                }
                bool Wide(int i) => args.Count <= 2 || args[i].Label is "模式" or "字体" or "内容" or "作用对象"
                    || args[i].Kind is AlphaValueKind.MediaPath or AlphaValueKind.ComboMode;
                // 字幕优先并排显示字号与持续时长、水平与垂直坐标。
                if (args.Count > 2) indices = indices.OrderBy(i => Wide(i) ? 0 : args[i].Label is "字号" or "持续" ? 1 : 2).ToList();
                for (int i = 0; i < indices.Count; i++)
                {
                    int left = indices[i];
                    int right = !Wide(left) && i + 1 < indices.Count && !Wide(indices[i + 1]) ? indices[++i] : -1;
                    fieldRows.Add(new(fieldExtent, group, left, right));
                    fieldExtent += fieldHeight;
                }
            }
        }

        static bool Scrubbable(AlphaArgument arg) => arg.Options.Length == 0 &&
            arg.Kind is AlphaValueKind.Number or AlphaValueKind.Scale or AlphaValueKind.Duration;

        static string ScrubValue(AlphaArgument arg, float dx, double dim)
        {
            if (!float.IsFinite(dx) || Math.Abs(dx) < 3) return arg.Value;
            if (arg.Kind == AlphaValueKind.Duration && arg.Value.Split(':') is [string grid, string count]
                && int.TryParse(count, out int n))
                return grid + ":" + Math.Max(1L, n + (long)(dx / 10));
            if (!double.TryParse(arg.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double initial) || !double.IsFinite(initial))
            {
                if (arg.Label != "暗度") return arg.Value;
                initial = dim;
            }
            double result = initial + arg.Step * dx / 10;
            if (arg.Label == "暗度") result = Math.Clamp(result, 0, 1);
            if (arg.Kind == AlphaValueKind.Duration) result = Math.Max(.001, result);
            if (arg.Label is "字号" or "频率") result = Math.Max(1, result);
            if (arg.Label == "图层") result = Math.Max(0, result);
            result = Math.Round(result, arg.Step == 1 ? 0 : 4);
            return result == initial ? arg.Value : Number(result);
        }

        static (double Min, double Max) SliderLimits(string name, AlphaArgument arg) => arg.Label switch
        {
            "角度" or "方向" or "起始角度" or "结束角度" => (-180, 180),
            "横坐标" or "纵坐标" or "水平偏移" or "垂直偏移" => (-1, 1),
            "出生半径" or "终点半径" => (-6, 8),
            "字号" => (1, 200),
            "频率" => (1, 120),
            "图层" => (0, 16),
            _ when name is "SV" or "HS" => (-4, 4),
            _ when name is "SIZE" or "SIZEV" or "BLOOM" => (0, 4),
            _ when name == "ZOOM" => (.1, 4),
            _ when name is "LENSDISTORT" or "FLASH" => (-1, 1),
            _ => (0, 1)
        };
    }
}
