#if !ANDROID
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
#if WEB
    string DiscussionAuthor => reviewer;
#else
    string DiscussionAuthor => roomClient?.Self?.Name ?? reviewer;
#endif

    void FinishDiscussion(Action? next = null)
    {
        if (review is not { } state) return;
        void Back()
        {
            state.Conversation = null;
            state.Writing = state.Editing = false;
            state.Draft = "";
            next?.Invoke();
        }
        if (state.HasDraft) Confirm(Ui.Tr("放弃未发送的文字？"), Ui.Tr("已发布的批注和回复仍会保留。"), Ui.Tr("放弃草稿"), () => { }, Back);
        else Back();
    }

    void ViewMark(ReviewMark mark) => OpenReviewRow(new(null, mark));

    void MarkNote(Note note, bool old = false)
    {
        if (!Reviewing) EnterReview();
        if (!Reviewing) return;
        RefreshReview();
        var notes = old ? review!.Previous.Notes : chart.Notes;
        int index = notes.FindIndex(n => ReferenceEquals(n, note));
        if (index < 0) throw new InvalidOperationException(Ui.Tr("物件已变化，请重新选择"));
        int occurrence = notes.Take(index).Count(n => n.Time == note.Time && n.Raw == note.Raw);
        EditMark(note.Time, NoteTracks.Lane(note), note.Raw, old, occurrence);
    }

    void MarkSelection()
    {
        if (!Reviewing) EnterReview();
        if (!Reviewing) return;
        if (focus is { } n && !ShowingOriginal) { MarkNote(n); return; }
        var row = review!.Selected;
        var point = ShowingOriginal ? row?.Change?.Before : row?.Change?.After;
        if (point is { Index: >= 0 } && Math.Abs(point.Time - Time) < 1)
        {
            MarkNote((ShowingOriginal ? review.Previous : chart).Notes[point.Index], ShowingOriginal);
            return;
        }
        EditMark(Time, old: ShowingOriginal);
    }

    void EditMark(double time, int lane = 0, string subject = "", bool old = false, int occurrence = 0)
    {
        if (!Reviewing) EnterReview();
        if (!Reviewing || review is not { } state || EditingGesture) return;
        if (ReviewReadOnly) throw new InvalidOperationException(Ui.Tr("旁观者只能查看讨论"));
        if (state.Marks.Count >= 2000) throw new FormatException(Ui.Tr("已达 2000 条批注上限"));
        FinishDiscussion(() =>
        {
            if (Playing) Toggle();
            heldOriginal = false;
#if !WEB
            following = default;
#endif
            state.Old = old;
            state.Conversation = new(Guid.Empty, doc.Level, time, lane, ShortReviewText(subject, 256),
                DiscussionAuthor, "", Old: old, Occurrence: occurrence);
            state.Writing = true;
        });
    }

    void UpdateMark(ReviewState state, ReviewMark mark)
    {
        if (ReviewReadOnly) throw new InvalidOperationException(Ui.Tr("旁观者只能查看讨论"));
        int index = state.Marks.FindIndex(m => m.Id == mark.Id);
        if (index < 0) state.Marks.Add(mark);
        else state.Marks[index] = mark;
        state.Conversation = mark;
        state.Changed = true;
#if WEB
        saveAt = Clock.CurrentTime + 250;
#endif
        state.Editing = state.Writing = false;
        state.Draft = "";
        if (state.Filter is ReviewFilter.Changes or ReviewFilter.Deleted || mark.Resolved && state.Filter == ReviewFilter.Unresolved)
            state.Filter = ReviewFilter.Discussions;
        UpdateReviewRows(state, mark.Id);
        EnsureReviewLength();
    }

    void SubmitDiscussion(ReviewState state, ReviewMark current, string raw)
    {
        if (review != state || state.Conversation != current) throw new InvalidOperationException(Ui.Tr("讨论内容已变化，请重新选择"));
        string text = raw.Trim();
        if (text.Length is 0 or > 480 || text.Any(char.IsControl)) throw new FormatException(Ui.Tr("请输入 1 至 480 字的单行内容"));
        if (!state.Editing && state.Marks.Sum(m => 1 + (m.Replies?.Length ?? 0)) >= 4000)
            throw new FormatException(Ui.Tr("审阅的批注和回复已达总数上限"));
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (state.Writing)
            UpdateMark(state, current with { Id = Guid.NewGuid(), Text = text, Author = DiscussionAuthor, Created = now });
        else if (state.Editing)
            UpdateMark(state, current with { Text = text });
        else
        {
            if (current.Replies?.Length >= 100) throw new FormatException(Ui.Tr("这条讨论的回复已满，请另开一条批注"));
            var reply = new ReviewReply(Guid.NewGuid(), DiscussionAuthor, text, now);
            UpdateMark(state, current with { Resolved = false, Replies = [.. current.Replies ?? [], reply] });
        }
    }

    void DiscussionOptions(ReviewState state, ReviewMark current, Vector2 at)
    {
        if (ReviewReadOnly || state.Writing || state.Editing) return;
        ShowPopup(Ui.Tr("讨论"), [
            new(Ui.Tr("编辑批注"), () =>
            {
                if (state.HasDraft) throw new InvalidOperationException(Ui.Tr("请先发送或清空回复草稿"));
                state.Editing = true;
                state.Draft = current.Text;
            }),
            new(Ui.Tr("删除讨论"), () => Confirm(Ui.Tr("删除这条讨论？"), Ui.Tr("这条批注、回复和未发送文字会一起删除。"), Ui.Tr("删除"), () =>
            {
                state.Marks.Remove(current);
                state.Changed = true;
#if WEB
                saveAt = Clock.CurrentTime + 250;
#endif
                state.Draft = "";
                FinishDiscussion();
                UpdateReviewRows(state);
            }), Danger: true)
        ], at);
    }

    void JumpToMark(ReviewMark mark)
    {
        if (review == null || EditingGesture) return;
        if (doc.Level != mark.Level)
        {
            doc.Level = mark.Level;
            Reload();
            RefreshReview();
        }
        SelectReviewRow(new(null, mark));
        if (mark.Subject != "" && mark.Lane != 0 && FindAnchor(mark.Old ? review.Previous : chart, mark) == null)
            Msg(Ui.Tr("原物件已变化，已回到批注记录的时间"));
    }
}
#endif
