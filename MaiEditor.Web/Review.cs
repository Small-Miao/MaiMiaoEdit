using MaiEditor.Collaboration;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    const int reviewSide = 416, reviewRowHeight = 79;
    int ReviewLeft => W - reviewSide;
    bool ReviewReadOnly => false;
    double reviewEnd;
    int reviewOffset, replyOffset, lastNavigation = -1;

    void UpdateReviewSounds()
    {
        if (reviewSoundMap != (Reviewing && ShowingOriginal ? review!.Previous : null)) BuildSounds();
    }
    void EnsureReviewLength()
    {
        var state = review!;
        reviewEnd = Math.Max(state.Previous.End, state.Threads.Select(m => m.Time).DefaultIfEmpty().Max());
        BuildSounds();
    }
    void BrowseReview() => Discard(() => Signal("open", toy ? "project" : "review"));
    void PickBaseline() => Signal("compare", "");
    void MatchReviewAudio() => OpenDialog(1);
    ReviewData? CurrentReview() => review == null ? null : new(review.Baseline, doc.Text, [.. review.Marks], doc.Level, Time);
    void MarkReviewSaved(string text)
    {
        if (review == null || JsonSerializer.Deserialize(text, ArchiveJson.Strict.ReviewData) is not { } saved) return;
        var current = CurrentReview()! with { Position = saved.Position };
        if (JsonSerializer.Serialize(current, WebJson.Default.ReviewData) != JsonSerializer.Serialize(saved, WebJson.Default.ReviewData)) return;
        review.Changed = false;
        review.Written = doc.Text;
    }
    void EnterReview(ReviewData record)
    {
        review = new(record.Before, doc.Text) { Marks = [.. record.Marks], SourceLabel = Ui.Tr("审阅原稿") };
        reviewOffset = replyOffset = 0;
        lastNavigation = -1;
        EnterReview();
    }
    [JSExport]
    public static void Compare(string before)
    {
        var a = Instance;
        var state = new ReviewData(before, a.doc.Text, a.review?.Marks.ToArray() ?? [], a.doc.Level, a.Time);
        state.Validate();
        a.EnterReview(state);
        a.review!.Changed = true;
        a.saveAt = Clock.CurrentTime + 250;
    }

    void ReviewScroll(int direction)
    {
        if (review?.Conversation != null) replyOffset = Math.Max(0, replyOffset + direction);
        else reviewOffset = Math.Max(0, reviewOffset + direction);
    }

    void DrawReviewTools()
    {
        var state = review!;
        int top = NoteTracks.Bottom, width = ReviewLeft, bottom = H - 50 - reviewFooter;
        Box(0, top, width, reviewToolbar, EditorTheme.Heading);
        Btn(levels[doc.Level], 8, top + 10, 156, ReviewLevelMenu, true, 44, colours[doc.Level]);
        Btn(state.SourceLabel, 170, top + 10, 181, PickBaseline, false, 44);
        Label(Ui.F($"按住 {Shortcut(Cmd.Panels)} 快速对照"), 373, top + 32, 15, muted, max: width - 732);
        string[] modes = [Ui.Tr("原稿"), Ui.Tr("新版"), Ui.Tr("并排")];
        for (int i = 0; i < 3; i++)
        {
            int mode = i;
            Btn(modes[i], width - 350 + i * 112, top + 11, 104, () => SetReviewMode(mode),
                (!state.Single ? 2 : ShowingOriginal ? 0 : 1) == i, 42, i == 0 ? oldTint : cyan);
        }
        if (state.Single) Label(ShowingOriginal ? Ui.Tr("原稿   /   只读") : Ui.Tr("新版   /   编辑"), 20, top + 92, 15, ShowingOriginal ? oldTint : cyan, true);
        if (ReviewEditing)
        {
            float y = top + (workHeight - 421) * .5f;
            Box(7, y, reviewRail - 9, 421, panel, .86f);
            string[] tools = [Ui.Tr("选择"), "Tap", "Hold", "Slide", "Touch", "T-Hold", "Simai"];
            for (int i = 0; i < tools.Length; i++)
            {
                var cmd = i == 6 ? Cmd.Text : Cmd.Select + i;
                Btn(tools[i], 11, y + 11 + 58 * i, 94, () => { if (!EditingGesture) RunCommand(cmd); }, tool == i, 50);
            }
        }
        Box(0, bottom, width, reviewFooter, EditorTheme.Base);
        if (pending.Active)
        {
            Label(Ui.Tr("正在绘制 Slide"), 20, bottom + 23, 19, bright, true);
            Label(Ui.Tr("Enter 完成    ·    Backspace 撤点    ·    Esc 取消"), 20, bottom + 52, 15, muted);
            Btn(Ui.Tr("撤点"), width - 434, bottom + 16, 128, UndoDraftPoint);
            Btn(Ui.Tr("取消"), width - 287, bottom + 16, 113, CancelDrawing);
            Btn(Ui.Tr("完成"), width - 159, bottom + 16, 142, FinishSlide, true);
        }
        else
        {
            var row = state.Selected;
            var detail = row != null ? row.Title + "    " + Stamp(row.Time) + (row.Lane > 0 ? Ui.F($"    第 {row.Lane} 轨") : "") :
                focus == null ? Ui.Tr("在谱面上检查改动") : Ui.Tr(focus.Kind) + "    " + Stamp(focus.Time) + "    " + focus.Raw;
            var hint = row?.Mark?.Text ?? (row?.Change is { } c ? ChangeDescription(c) :
                ShowingOriginal && state.Single ? Ui.Tr("切回新版即可编辑    ·    红边虚影表示删除") : Ui.Tr("绿色描边表示改动    ·    红边虚影表示删除    ·    右键添加批注"));
            Label(detail, 20, bottom + 23, 17, bright, true, max: width - 502);
            Label(ReviewFooterMessage ? message : hint, 20, bottom + 52, 15, ReviewFooterMessage ? gold : muted, max: width - 502);
            if (ActiveChange is { } change && CanRestore(change))
                OutlineButton(Ui.Tr("还原这处"), width - 465, bottom + 16, 150, 44, RestoreChange, EditorTheme.Caution);
            else if (CanUndoRestore)
                OutlineButton(Ui.Tr("已还原 · 撤销"), width - 465, bottom + 16, 150, 44, UndoRestore, EditorTheme.Current);
            Btn(snippetEnd >= 0 ? Ui.Tr("停止") : Ui.Tr("试听此拍"), width - 285, bottom + 16, 113, PlaySnippet, false, 44);
            Btn(Ui.Tr("写批注"), width - 159, bottom + 16, 142, MarkSelection, true, 44, gold);
        }
        Box(width, top, reviewSide, workHeight, EditorTheme.Base);
        Box(width, top, reviewSide, 65, EditorTheme.Heading);
        if (state.Conversation != null) DrawThread(state, state.Conversation, width, top);
        else DrawReviewRows(state, width, top);
    }

    static string ChangeDescription(ChartChange c) => ShortReviewText(c.Before?.Raw ?? Ui.Tr("无"), 29) +
        "    →    " + ShortReviewText(c.After?.Raw ?? Ui.Tr("无"), 29);
    void DrawReviewRows(ReviewState state, int x, int top)
    {
        Label(Ui.Tr("审阅"), x + 21, top + 33, 23, bright, true);
        Label(ReviewDirty ? Ui.Tr("未保存") : Ui.F($"{state.Rows.Length} 条"), x + 106, top + 33, 14, muted);
        Btn(Ui.Tr("保存"), x + 237, top + 12, 108, SaveReviewDialog, ReviewDirty, 41);
        Btn("…", x + 352, top + 12, 49, ReviewOptions, false, 41);
        string[] labels = [Ui.Tr("全部"), Ui.Tr("改动"), Ui.Tr("讨论")];
        for (int i = 0; i < 3; i++)
        {
            var filter = (ReviewFilter)i;
            Btn(labels[i], x + 12 + i * 114, top + 74, 109, () => FilterReview(filter), state.Filter == filter, 39, i == 2 ? gold : cyan);
        }
        Btn(Ui.Tr("筛选"), x + 357, top + 74, 46, FilterMenu, false, 39);
        int count = Math.Max(1, (workHeight - 189) / reviewRowHeight);
        if (lastNavigation != state.Navigation)
        {
            lastNavigation = state.Navigation;
            reviewOffset = state.Index < 0 ? 0 : Math.Clamp(reviewOffset, state.Index - count + 1, state.Index);
            replyOffset = 0;
        }
        reviewOffset = Math.Clamp(reviewOffset, 0, Math.Max(0, state.Rows.Length - count));
        if (state.Rows.Length == 0)
        {
            var mid = top + workHeight / 2;
            Icon(0xf058, x + 208, mid - 80, 42, cyan);
            Label(Ui.Tr("没有匹配的审阅条目"), x + 208, mid - 22, 19, bright, true, true);
            Label(Ui.Tr("可选择原稿对照，或在谱面上写批注"), x + 208, mid + 11, 15, muted, false, true);
            Btn(Ui.Tr("选择原稿"), x + 124, mid + 49, 168, PickBaseline, true, 44);
        }
        for (int i = 0; i < count && i + reviewOffset < state.Rows.Length; i++)
        {
            var row = state.Rows[i + reviewOffset];
            var y = top + 124 + i * reviewRowHeight;
            Box(x + 12, y, 391, 73, EditorTheme.Elevated, 1, 6);
            MixLast(EditorTheme.Button, Hover(x + 12, y, 391, 73, 100, 150));
            MixLast(EditorTheme.Selected, Emphasis(new(x + 12, y, 391, 73), state.Selected == row, 100, 150, 1));
            Box(x + 12, y + 6, 3, 61, row.Tint);
            Label(row.Title, x + 27, y + 22, 17, row.Tint, true);
            Label(Stamp(row.Time), x + 120, y + 22, 15, muted);
            Label(row.Mark is { } m ? m.Author : row.Lane > 0 ? Ui.F($"第 {row.Lane} 轨") : "", x + 264, y + 22, 14, muted, max: 121);
            Label(row.Change != null ? ChangeDescription(row.Change) : row.Mark!.Text, x + 27, y + 51, 15, bright, max: 360);
            Hit(x + 12, y, 391, 73, () => OpenReviewRow(row));
        }
        var bottom = H - 115;
        Box(x,bottom,reviewSide,1,line);
        Btn(Ui.Tr("上一处"),x+12,bottom+11,123,() => ReviewStep(-1),false,43);
        Label($"{state.Index+1} / {state.Rows.Length}",x+208,bottom+32,14,muted,true,true);
        Btn(Ui.Tr("下一处"),W-126,bottom+11,114,() => ReviewStep(1),false,43);
    }

    void DrawThread(ReviewState state, ReviewMark mark, int x, int top)
    {
        Btn(Ui.Tr("返回"), x + 12, top + 12, 86, () => FinishDiscussion(), false, 41);
        Label(state.Writing ? Ui.Tr("写批注") : Ui.Tr("讨论"), x + 115, top + 33, 20, gold, true);
        Btn(Stamp(mark.Time), x + 216, top + 12, 135, () => JumpToMark(mark), false, 41);
        if (!state.Writing) Btn("…", x + 355, top + 12, 46, () => DiscussionOptions(state, mark, mouse), false, 41);
        Btn(Ui.Tr("署名   ") + reviewer, x + 16, top + 81, 183, () => Input(Ui.Tr("审阅署名"), reviewer, name =>
        {
            if (name.Trim().Length is 0 or > 24 || name.Any(char.IsControl)) throw new FormatException(Ui.Tr("请填写 1 至 24 字的署名"));
            reviewer = name.Trim();
        }));
        if (!state.Writing) Btn(mark.Resolved ? Ui.Tr("重新打开") : Ui.Tr("标记解决"), x + 216, top + 81, 184,
            () => UpdateMark(state, mark with { Resolved = !mark.Resolved }), mark.Resolved);
        Label((mark.Old ? Ui.Tr("原稿") : Ui.Tr("新版")) + "   ·   " + (mark.Subject == "" ? Ui.Tr("播放位置") : mark.Subject), x + 20, top + 143, 16, muted, max: 375);
        var lines = new List<(string Text, string Tint)>();
        void Append(string author, string text)
        {
            lines.Add((author, cyan));
            var part = "";
            int units = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                int length = rune.Value < 128 ? 1 : 2;
                if (units + length > 45) { lines.Add((part, bright)); part = ""; units = 0; }
                part += rune;
                units += length;
            }
            if (part != "") lines.Add((part, bright));
        }
        if (!state.Writing) Append(mark.Author, mark.Text);
        foreach (var reply in mark.Replies ?? []) Append(reply.Author, reply.Text);
        int capacity = Math.Max(1,(workHeight - 280) / 25);
        replyOffset = Math.Clamp(replyOffset, 0, Math.Max(0,lines.Count - capacity));
        for (int i = 0; i < capacity && i + replyOffset < lines.Count; i++)
        {
            var entry = lines[i + replyOffset];
            Label(entry.Text,x+23,top+186+25*i,16,entry.Tint,max:372);
        }
        if (lines.Count > capacity)
        {
            Btn("↑",x+16,H-148,61,() => ReviewScroll(-capacity));
            Btn("↓",x+85,H-148,61,() => ReviewScroll(capacity));
        }
        var action = state.Writing ? Ui.Tr("添加批注") : state.Editing ? Ui.Tr("修改批注") : Ui.Tr("回复");
        Btn(action, x + 16, H - 106, 384, () => Input(action, state.Draft,
            text => SubmitDiscussion(state,mark,text)), true, 42);
    }
}
