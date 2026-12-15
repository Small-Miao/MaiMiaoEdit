namespace MaiEditor;

public partial class Studio
{
    AutoPreview previewStats = new([]);

    void DrawPreviewStats()
    {
        var total = previewStats.Total;
        var hit = previewStats.At(VisualTime);
        float scale = Math.Clamp((W / 2f - R) / 290, .75f, 1.15f);
        float width = 214 * scale, margin = 26 * scale;
        float left = margin, right = W - margin - width;
        float top = H - margin - 306 * scale;
        void Card(float x, float y)
        {
            Box(x, y, width, H - margin - y, "0B1213", .81f, 10);
            Box(x + 16 * scale, y + 40 * scale, width - 32 * scale, 1, muted, .35f);
        }
        void TextAt(float x, float y, string text, int size, string tint, bool bold = false, float max = 184)
            => Label(text, x, top + y * scale, (int)Math.Round(size * scale), tint, bold, false, max * scale);
        void Row(float x, float y, string name, string value, string tint, bool strong = false)
        {
            TextAt(x + 16 * scale, y, name, 14, tint, strong, 105);
            TextAt(x + 126 * scale, y, value, 15, bright, true, 73);
        }
        Card(left, top);
        TextAt(left + 16 * scale, 21, "JUDGEMENT", 14, cyan, true);
        Row(left, 61, "Critical Perfect", hit.Total.ToString(), gold, true);
        Row(left, 85, "Perfect", "0", gold);
        Row(left, 109, "Great", "0", "FF8BBA");
        Row(left, 133, "Good", "0", "95E596");
        Row(left, 157, "Miss", "0", muted);
        Row(left, 190, "Fast", "0", "87CEEB");
        Row(left, 214, "Late", "0", "FF8888");
        Box(left + 16 * scale, top + 233 * scale, width - 32 * scale, 1, muted, .35f);
        long ticks = (long)Math.Floor(Math.Max(0, timelineTime) * 10);
        TextAt(left + 16 * scale, 258, $"{ticks / 600000}:{ticks / 10000 % 60:00}.{ticks % 10000:0000}", 22, bright, true);
        TextAt(left + 16 * scale, 285, "MaiEditor   ·   AUTO", 12, muted, true);

        Card(right, top);
        TextAt(right + 16 * scale, 21, "ACHIEVEMENT", 14, cyan, true);
        Row(right, 63, "FiNALE Rate", $"{hit.Finale(total):0.00}%", gold, true);
        Row(right, 91, "DELUXE Rate", $"{hit.Deluxe(total):0.0000}%", cyan, true);
        Box(right + 16 * scale, top + 112 * scale, width - 32 * scale, 1, muted, .35f);
        void CountAt(float y, string label, int count, int sum, string tint)
        {
            TextAt(right + 16 * scale, y, label, 14, tint, true);
            TextAt(right + 96 * scale, y, $"{count} / {sum}", 15, bright, true, 102);
        }
        CountAt(134, "TAP", hit.Tap, total.Tap, "FFADCB");
        CountAt(157, "HOLD", hit.Hold, total.Hold, "FFD49B");
        CountAt(180, "SLIDE", hit.Slide, total.Slide, "87CEEB");
        CountAt(203, "TOUCH", hit.Touch, total.Touch, cyan);
        CountAt(226, "BREAK", hit.Break, total.Break, gold);
        CountAt(253, "ALL", hit.Total, total.Total, bright);
        Row(right, 283, "MODE", "AUTO", muted, true);
    }
}
