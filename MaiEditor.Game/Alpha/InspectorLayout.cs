using System.Globalization;
using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const int fieldTop = 255, fieldWindow = 272, fieldHeight = 47, groupHeight = 28;
        static readonly string[] sections = ["基础设置", "位置与方向", "轨道与物件", "外观与强度", "时间与曲线"];
        readonly record struct FieldRow(int Y, int Section, int Left);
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
            if (value.Length == 0) return Ui.Tr("默认");
            if (arg.Implicit && value == arg.Value && arg.Label == "持续") return Ui.Tr("默认 · 持续");
            if (arg.Implicit && value == arg.Value && arg.Label == "方向") return Ui.Tr("默认 · 随机");
            string shown = arg.Kind == AlphaValueKind.ComboMode ?
                Ui.Tr(AlphaArgument.ComboChoices.FirstOrDefault(c => c.Key == value).Label ?? "默认") :
                arg.Options.Length > 0 ? OptionName(value) : value;
            if (arg.Kind == AlphaValueKind.Duration && !value.Contains(':') &&
                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                shown += " s";
            else if (arg.Label == "字号") shown += " px";
            return arg.Implicit && value == arg.Value ? Ui.Tr("默认 · ") + shown : shown;
        }

        static string InspectorHint(string name) => name switch
        {
            "TEXT" => Ui.Tr("暂停后拖动字幕改位置，横拖数值标签微调"),
            "MOVE" => Ui.Tr("可拖动十字手柄或横拖数值标签微调"),
            _ => Ui.Tr("点击数值编辑，横拖带双箭头的标签微调")
        };

        static string SectionTitle(int group, string name) =>
            group == 1 && name == "TEXT" ? Ui.Tr("位置与方向   ·   相对坐标") : Ui.Tr(sections[group]);

        static int Section(AlphaArgument arg)
        {
            if (arg.Label is "模式" or "资源路径" or "内容" or "圆心显示" or "持续") return 0;
            if (arg.Label is "缓动" or "过渡" or "渐入" or "停留" or "渐出" or "幂次") return 4;
            if (arg.Kind == AlphaValueKind.Scale || arg.Label is "横坐标" or "纵坐标" or "水平偏移" or "垂直偏移"
                or "图层" or "原点" or "方向" or "移动 PV" or "旋转 PV" or "仅音符" or "频率" ||
                arg.Label.Contains("角度") || arg.Label.EndsWith(" 倍率", StringComparison.Ordinal)) return 1;
            if (arg.Label is "出生半径" or "终点半径" or "出生模式" or "往返时间" or "无判定" ||
                arg.Label.EndsWith("倍率", StringComparison.Ordinal)) return 2;
            return 3;
        }

        static string Purpose(string name, AlphaArgument arg)
        {
            string label = arg.Label;
            if (label.StartsWith("起始", StringComparison.Ordinal)) return Ui.Tr("过渡开始时的值");
            if (label.StartsWith("结束", StringComparison.Ordinal)) return Ui.Tr("过渡结束时的值");
            return label.Trim() switch
            {
                "模式" => name switch
                {
                    "AUDIO" => Ui.Tr("控制音轨播放"), "PVOVERLAY" => Ui.Tr("控制媒体显示"), "SHOWJUDGEINFO" => Ui.Tr("显示判定统计"),
                    "SHOWCOMBOINFO" => Ui.Tr("显示连击信息"), "SHOWJUDGETEXT" => Ui.Tr("显示判定文字"),
                    "JUDGELINEEXPAND" => Ui.Tr("判定线展开开关"), _ => Ui.Tr("控制效果的启停")
                },
                "内容" => Ui.Tr("画面上的文字"), "资源路径" => Ui.Tr("相对谱面目录"),
                "圆心显示" => Ui.Tr("圆盘中央的信息"), "持续" => name == "TEXT" ? Ui.Tr("字幕显示时长") : Ui.Tr("效果持续时长"),
                "横坐标" => Ui.Tr("水平位置，向右为正"), "纵坐标" => Ui.Tr("垂直位置，向下为正"),
                "水平偏移" => Ui.Tr("左右移动画面"), "垂直偏移" => Ui.Tr("上下移动画面"),
                "原点" => Ui.Tr("字幕定位基准"), "图层" => Ui.Tr("同号字幕相互替换"), "方向" => Ui.Tr("震动方向（度）"),
                "移动 PV" => Ui.Tr("视频随镜头移动"), "旋转 PV" => Ui.Tr("视频随镜头旋转"), "仅音符" => Ui.Tr("只翻转物件"),
                "频率" => Ui.Tr("每秒震动次数"), "字体" => Ui.Tr("字幕使用的字形"), "字号" => Ui.Tr("文字大小（像素）"),
                "文字颜色" => Ui.Tr("字幕前景色"), "出现方式" => Ui.Tr("字幕进入画面的方式"),
                "判定线样式" => Ui.Tr("切换判定圈外观"), "展开方向" => Ui.Tr("顺时针或逆时针"),
                "颜色" => name switch { "TINT" => Ui.Tr("画面染色的色调"), "JLINE" => Ui.Tr("判定线的颜色"), _ => Ui.Tr("所选物件的颜色") },
                "不透明度" => Ui.Tr("0 透明，1 不透明"), "暗度" => Ui.Tr("数值越大背景越暗"),
                "角度" => name switch { "HUE" => Ui.Tr("色相偏移（度）"), "FLIP" => Ui.Tr("镜像轴方向（度）"), _ => Ui.Tr("旋转角度（度）") },
                "倍率" => name switch { "SV" => Ui.Tr("轨道滚动速度"), "HS" => Ui.Tr("物件移动速度"), _ => Ui.Tr("画面缩放比例") },
                "缩放" => Ui.Tr("物件整体大小"), "X 倍率" => Ui.Tr("物件宽度比例"), "Y 倍率" => Ui.Tr("物件高度比例"),
                "无判定" => Ui.Tr("开启后仅作展示"), "出生模式" => Ui.Tr("控制物件出现方式"),
                "出生半径" => Ui.Tr("起点距圆心的距离"), "终点半径" => Ui.Tr("终点距圆心的距离"),
                "往返时间" => Ui.Tr("一次往返的时长"), "渐变" => Ui.Tr("暗角边缘平滑过渡"),
                "过渡" => Ui.Tr("到达目标值的时间"), "缓动" => Ui.Tr("控制变化的快慢"), "幂次" => Ui.Tr("缓动曲线的陡峭度"),
                "渐入" => Ui.Tr("增强到目标值"), "停留" => Ui.Tr("维持目标值"), "渐出" => Ui.Tr("逐渐恢复原状"),
                "强度" => name switch
                {
                    "GAUSSIAN" or "RADIALBLUR" => Ui.Tr("画面模糊程度"), "BLOOM" or "NEON" => Ui.Tr("画面发光程度"),
                    "SHAKE" => Ui.Tr("画面震动幅度"), "TRAIL" => Ui.Tr("残影的可见程度"), "TINT" => Ui.Tr("染色的混合程度"),
                    "FLASH" => Ui.Tr("白色闪光强度"), "FADE" => Ui.Tr("黑色遮罩强度"), "VIGNETTE" => Ui.Tr("边缘压暗程度"),
                    "BRIGHTNESS" => Ui.Tr("画面明暗程度"), "CONTRAST" => Ui.Tr("亮部与暗部的差距"),
                    "SATURATION" => Ui.Tr("颜色鲜艳程度"), "TVNOISE" => Ui.Tr("画面噪点强度"), "PIXELATE" => Ui.Tr("像素块大小"),
                    "GLITCH" => Ui.Tr("画面错位程度"), "RIPPLE" => Ui.Tr("波纹振幅"), "RAINBOW" => Ui.Tr("彩虹色混合程度"),
                    "SHATTER" => Ui.Tr("画面破碎程度"), "LENSDISTORT" => Ui.Tr("镜头畸变程度"), "SPLIT" => Ui.Tr("分屏位移幅度"),
                    "POSTERIZE" => Ui.Tr("色阶简化程度"), "INVERT" => Ui.Tr("反色的混合程度"), _ => Ui.Tr("效果作用程度")
                },
                _ => Ui.Tr("调整效果的数值")
            };
        }

        bool Folded(int group) => (foldedSections & (1 << group)) != 0;

        // 每行一个字段。界面按用途分组，写回继续沿用原文的参数索引。
        void LayoutFields(IReadOnlyList<AlphaArgument> args)
        {
            fieldRows.Clear();
            fieldExtent = 0;
            for (int group = 0; group < sections.Length; group++)
            {
                bool header = false;
                for (int i = 0; i < args.Count; i++)
                {
                    if (Section(args[i]) != group) continue;
                    if (!header)
                    {
                        fieldRows.Add(new(fieldExtent, group, -1));
                        fieldExtent += groupHeight;
                        header = true;
                    }
                    if (Folded(group)) break;
                    fieldRows.Add(new(fieldExtent, group, i));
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
