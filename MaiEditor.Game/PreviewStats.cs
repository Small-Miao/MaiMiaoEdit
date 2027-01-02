using System.Globalization;
using MajdataCore;
using MajdataEdit;
#if !WEB
using osu.Game.Graphics;
#endif

namespace MaiEditor;

public partial class Studio
{
    // 分享画布和视频渲染可以在一次绘制内临时切到全谱，统计跟随实际渲染范围。
    AutoPreview? wholeStats, streamStats;
    AutoPreview previewStats => EditMap == chart || !layers.Filtered
        ? wholeStats ??= new(chart.Notes) : streamStats ??= new(EditMap.Notes);
    bool PreviewIndicatorsVisible =>
#if !ANDROID
        !Reviewing &&
#endif
        (full || page is 3 or simaiPage);
#if !WEB
    readonly Container comboLayer = new() { Alpha = 0, Size = Vector2.One };
    readonly ComboOutline captionEdge = new(), numberEdge = new();
    readonly ComboText comboCaption = new() { Origin = Anchor.Centre };
    readonly ComboText comboNumber = new() { Origin = Anchor.Centre };

#endif
    static EditorComboIndicator ComboMode(string key) => AlphaCommandGrammar.TryParseComboMode(key, out int mode)
        ? (EditorComboIndicator)mode : EditorComboIndicator.None;

    void DrawCombo()
    {
        var mode = display.Combo;
        var hit = previewStats.At(VisualTime);
        if (mode == EditorComboIndicator.None || mode == EditorComboIndicator.Combo && hit.Total == 0)
        {
#if !WEB
            comboLayer.Alpha = 0;
#endif
            return;
        }
#if !WEB
        // 参考 CanvasCombo 所在的背景层。读数压在按键、轨迹与 Touch 下方，保持屏幕正向。
        // 框架从大到小绘制。上一个背景精灵的深度是 1 - used，节拍线是 .5 - used，
        // 后面所有物件从 -used 开始。普通盘和 Alpha 盘都按各自的精灵池确定间隙。
        float depth = .75f - used;
        if (comboLayer.Depth != depth) ui.ChangeChildDepth(comboLayer, depth);
        comboLayer.Alpha = 1;
        if (!onAlphaSurface)
        {
            comboLayer.Position = centre;
            comboLayer.Rotation = 0;
            comboLayer.Scale = Vector2.One;
        }
#endif
        var total = previewStats.Total;
        var value = hit.Indicator(total, mode);
        var rateColour = value switch { >= 100 => "FFD659", >= 97 => "D0D9E2", >= 80 => "FF906B", _ => "5DBCEE" };
        var (title, format, tint) = mode switch
        {
            EditorComboIndicator.Combo => ("COMBO", "0", "FF6CA9"),
            EditorComboIndicator.ScoreDeluxe => ("DX SCORE", "0", "86EF82"),
            EditorComboIndicator.AchievementClassic or EditorComboIndicator.AchievementDownClassic =>
                ("ACHIEVEMENT", "0.00'%'", rateColour),
            EditorComboIndicator.AchievementDeluxe or EditorComboIndicator.AchievementDownDeluxe =>
                ("ACHIEVEMENT", "0.0000'%'", rateColour),
            _ => ("SCORE", "#,##0", "86EF82")
        };
        string text = value.ToString(format, CultureInfo.InvariantCulture);
        float size = Math.Min(R * .15f, R * 1.32f / text.Length);
#if WEB
        void Part(string content, float y, float height, bool caption)
        {
            var item = Add(Primitive.Text, centre.X, centre.Y + y, R * .81f, height, tint, 1);
            item.Name = content;
            item.Effect = 32;
            item.Detail = 1;
            item.Value = caption ? 1 : 0;
        }
        Part(title, -size * .65f, R * .052f, true);
        Part(text, size * .14f, size, false);
#else
        void Part(ComboText part, string content, float y, float height)
        {
            part.Text = content;
            part.Font = part.Glyphs == null ? OsuFont.GetFont(size: height + 2, weight: FontWeight.Bold)
                : new FontUsage(comboFamily, height);
            part.Colour = Col(tint);
            part.Y = y;
            part.Scale = new Vector2(Math.Min(1, R * .81f / Math.Max(1, part.Width)), 1);
        }
        Part(comboCaption, title, -size * .65f, R * .052f);
        Part(comboNumber, text, size * .14f, size);
        captionEdge.Match(comboCaption, true);
        numberEdge.Match(comboNumber, false);
#endif
    }

    float PreviewStatsScale => Math.Clamp(backgroundArea.Width / 1120, .74f, full ? 1.18f : 1);

    void DrawPreviewStats(bool sharing = false)
    {
        // 仅收起演出编辑画布上的侧卡。谱面指令、圆心、分屏、全屏及导出预览保持原样。
        if (!full && page == 3 && !cfg.DesignStats) return;
        var total = previewStats.Total;
        var hit = previewStats.At(VisualTime);

        float scale = PreviewStatsScale;
        float width = 184 * scale, margin = (full ? 24 : 15) * scale;
        float left = backgroundArea.X + margin, right = backgroundArea.X + backgroundArea.Width - margin - width;
        float bottom = backgroundArea.Y + backgroundArea.Height - margin;

        void TextAt(float x, float y, string text, int size, string colour, float max, float opacity, bool alignRight = false)
        {
            Label(text, x, y, (int)MathF.Round(size * scale), colour, true, false, max * scale);
#if WEB
            var label = pool[used - 1];
            label.Alpha = opacity;
            if (alignRight) label.Detail = 2;
#else
            var label = labels[labelCount - 1];
            label.Alpha = opacity;
            if (alignRight) label.X -= label.Width * label.Scale.X;
#endif
        }

        void Pair(float x, float y, string name, string value, string tint, float opacity, int split)
        {
            TextAt(x + 12 * scale, y, name, 14, tint, split - 15, opacity);
            TextAt(x + width - 12 * scale, y, value, 15, bright, 169 - split, opacity, true);
        }

        // 全屏时间由控制条显示。分享画布不写入本地项目标题。
        if (full)
        {
            Box(left, bottom - 58 * scale, width, 58 * scale, "0B1213", .73f, 8);
            string song = sharing ? "MaiEditor" : ShortTitle(title, 20);
            string songInfo = sharing ? "AUTO" : $"{levels[doc.Level]} {level}  ·  {chart.At(timelineTime).Bpm:0.##} BPM  ·  AUTO";
            TextAt(left + 12 * scale, bottom - 38 * scale, song, 16, bright, 160, 1);
            TextAt(left + 12 * scale, bottom - 15 * scale, songInfo, 12, muted, 160, 1);
        }

        float judge = display.JudgeInfo;
        if (judge > .001f)
        {
            float top = bottom - (full ? 250 : 184) * scale;
            Box(left, top, width, 184 * scale, full ? "0B1213" : ink, (full ? .73f : .86f) * judge, 8);
            void Row(int y, string name, string value, string tint) =>
                Pair(left, top + y * scale, name, value, tint, judge, 121);
            Row(20, "Critical Perfect", hit.Total.ToString(), gold);
            Row(43, "Perfect", "0", gold);
            Row(66, "Great", "0", "FF8BBA");
            Row(89, "Good", "0", "95E596");
            Row(112, "Miss", "0", muted);
            Box(left + 12 * scale, top + 128 * scale, width - 24 * scale, 1, muted, .32f * judge);
            Row(143, "Fast", "0", "87CEEB");
            Row(165, "Late", "0", "FF8888");
        }

        float info = display.ComboInfo;
        if (info > .001f)
        {
            float top = bottom - 250 * scale;
            Box(right, top, width, 250 * scale, full ? "0B1213" : ink, (full ? .73f : .86f) * info, 8);
            void Row(int y, string name, string value, string tint, int split = 72) =>
                Pair(right, top + y * scale, name, value, tint, info, split);
            Row(21, "FiNALE Rate", $"{hit.Finale(total):0.00}%", gold, 98);
            Row(47, "DELUXE Rate", $"{hit.Deluxe(total):0.0000}%", cyan, 98);
            Box(right + 12 * scale, top + 66 * scale, width - 24 * scale, 1, muted, .32f * info);
            Row(86, "TAP", $"{hit.Tap} / {total.Tap}", "FFADCB");
            Row(109, "HOLD", $"{hit.Hold} / {total.Hold}", "FFD49B");
            Row(132, "SLIDE", $"{hit.Slide} / {total.Slide}", "87CEEB");
            Row(155, "TOUCH", $"{hit.Touch} / {total.Touch}", cyan);
            Row(178, "BREAK", $"{hit.Break} / {total.Break}", gold);
            Row(201, "ALL", $"{hit.Total} / {total.Total}", bright);
            Row(230, "MODE", "AUTO", muted);
        }
    }
}
