using MaiEditor.Collaboration;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    sealed class ReviewSession(string before, IEnumerable<ReviewMark> marks)
    {
        public string Before = before;
        public readonly List<ReviewMark> Marks = [.. marks];
        public bool Old;
        public ReviewMark? Conversation;
        public int Index;
        public string? Compared;
        public int Level;
        public ChartChange[] Changes = [];
        public bool Changed;
    }
    const int reviewToolbar = 50, reviewFooter = 50, reviewRail = 0;
    int ReviewLeft => W - 410;
    ReviewSession? review;
    bool Reviewing => page == 5 && review != null;
    bool ReviewDirty => review?.Changed == true;
    bool ReviewReadOnly => heldOriginal || review?.Old == true;
    bool ReviewEditing => Reviewing && !ReviewReadOnly;
    bool OverOriginal => Reviewing && mouse.X < ReviewLeft / 2;
    bool heldOriginal;
    bool EditingGesture => DrawingExtension || session != null || pending.Active || drag != "" || popup != null;
    ReviewData? CurrentReview() => review == null ? null : new(review.Before, doc.Text, [.. review.Marks], doc.Level, Time);
    void MarkReviewSaved(string text)
    {
        if (review != null && JsonSerializer.Serialize(CurrentReview()) == text) review.Changed = false;
    }
    void EnterReview(ReviewData? record = null)
    {
        if (record != null) review = new(record.Before, record.Marks);
        review ??= new(doc.SavedText, []);
        page = 5;
        RefreshDiff();
    }
    [System.Runtime.InteropServices.JavaScript.JSExport]
    public static void Compare(string before)
    {
        var a = Instance;
        var data = new ReviewData(before, a.doc.Text, [], a.doc.Level, a.Time);
        data.Validate();
        a.EnterReview(data);
    }
    void RefreshDiff()
    {
        var r = review!;
        if (r.Compared == doc.Text && r.Level == doc.Level) return;
        var old = new Document(r.Before) { Level = doc.Level };
        r.Changes = [.. ChartComparison.Fields(old, doc, doc.Level), .. ChartComparison.Compare(old.Read(), chart)];
        r.Compared = doc.Text;
        r.Level = doc.Level;
    }
    void ReviewStep(int direction)
    {
        var r = review!;
        RefreshDiff();
        if (r.Changes.Length == 0) return;
        r.Index = (r.Index + direction + r.Changes.Length) % r.Changes.Length;
        Seek(r.Changes[r.Index].Time);
    }
    void OriginalClick() => review!.Old = true;
    void FinishDiscussion() => review!.Conversation = null;
    void ReviewRightClick() => ShowPopup("审阅", [new("添加批注", MarkSelection), new("打开原稿", () => Signal("compare", ""))], mouse);
    void MarkSelection()
    {
        if (!Reviewing) EnterReview();
        var r = review!;
        var n = focus;
        Input("添加批注", "", text =>
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 480) throw new FormatException("请输入 1 至 480 字的批注");
            var mark = new ReviewMark(Guid.NewGuid(), doc.Level, n?.Time ?? Time, n == null ? 0 : NoteTracks.Lane(n),
                n?.Raw ?? "播放位置", doc.Get("des").Trim() is { Length: > 0 and <= 24 } author ? author : "谱师", text,
                Old: ReviewReadOnly, Created: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            r.Marks.Add(mark);
            r.Changed = true;
            r.Conversation = mark;
        });
    }
    void DrawReview()
    {
        RefreshDiff();
        var r = review!;
        Box(0, NoteTracks.Bottom, ReviewLeft, workHeight, ink);
        Label("原稿", 24, NoteTracks.Bottom + 28, 20, muted, true);
        Label("新版", ReviewLeft / 2 + 24, NoteTracks.Bottom + 28, 20, cyan, true);
        Btn("选择原稿", 124, NoteTracks.Bottom + 10, 150, () => Signal("compare", ""));
        Btn("批注", ReviewLeft - 236, NoteTracks.Bottom + 10, 100, MarkSelection);
        Btn("保存审阅", ReviewLeft - 128, NoteTracks.Bottom + 10, 116, SaveReviewDialog, true);
        for (int i = 0; i < 2; i++)
        {
            float x = (i + .5f) * ReviewLeft / 2;
            float y = NoteTracks.Bottom + workHeight / 2;
            float radius = Math.Min(ReviewLeft * .205f, workHeight * .37f);
            Pic("outline", x, y, radius * 2.04f);
            var map = i == 0 ? new Document(r.Before) { Level = doc.Level }.Read() : chart;
            foreach (var note in VisibleNotes(map, VisualTime))
            {
                var direction = Geometry.Key(note.Lane, note.Zone);
                var t = Math.Clamp(1 - (note.Time - VisualTime) / Lead(note, cfg), .1, 1);
                Pic(note.Star ? "star" : note.IsHold ? "hold" : "tap", x + (float)t * radius * direction.X,
                    y + (float)t * radius * direction.Y, radius * .2f);
            }
        }
        Panel(ReviewLeft, 410, $"审阅   /   {r.Changes.Length} 处差异");
        Btn("上一处", 18, 182, 105, () => ReviewStep(-1));
        Btn("下一处", 134, 182, 105, () => ReviewStep(1));
        Btn("继续编辑", 250, 182, 140, () => SwitchPage(1));
        int row = 0;
        foreach (var diff in r.Changes.Skip(Math.Max(0, r.Index - 3)).Take(6))
            Btn($"{Stamp(diff.Time)}   {diff.Before?.Raw}  →  {diff.After?.Raw}", 18, 231 + 39 * row++, 372,
                () => Seek(diff.Time));
        Label($"批注   {r.Marks.Count}", 18, 507, 17, muted, true);
        row = 0;
        foreach (var mark in r.Marks.TakeLast(6))
            Btn(mark.Author + "    " + mark.Text, 18, 535 + 42 * row++, 372, () =>
            {
                Seek(mark.Time);
                r.Conversation = mark;
                Input("回复   " + mark.Text, "", text =>
                {
                    if (text.Length is < 1 or > 480) throw new FormatException("请输入 1 至 480 字的回复");
                    var reply = new ReviewReply(Guid.NewGuid(), "谱师", text, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    r.Marks[r.Marks.IndexOf(mark)] = mark with { Replies = [.. mark.Replies ?? [], reply] };
                    r.Changed = true;
                });
            });
        shiftX = shiftY = 0;
    }
}
