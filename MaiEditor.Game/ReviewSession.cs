#if !ANDROID
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    const int reviewPage = 6;
    enum ReviewFilter { All, Changes, Discussions, Unresolved, Deleted }
    sealed class ReviewState(string before, string current)
    {
        public string Baseline = before;
        public string SourceLabel = "本次起点";
        public string Written = current;
#if !WEB
        public string? File;
        public ReviewMusic? Music;
#endif
        public bool Changed, Single = true, Old;
        public List<ReviewMark> Marks = [];
        public string? Compared;
        public Chart? ComparedChart;
        public AlphaProject? Project;
        public Chart Output = new();
        public readonly Dictionary<Note,Note> ReferenceByOutput = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Note,Note> OutputByReference = new(ReferenceEqualityComparer.Instance);
        public Note ReferenceNote(Note n) => ReferenceByOutput.GetValueOrDefault(n,n);
        public Note PlayerNote(Note n) => OutputByReference.GetValueOrDefault(n,n);
        public int Level;
        public ReviewFilter Filter;
        public Chart Previous = new();
        public ChartChange[] Changes = [];
        public readonly List<Note> Removed = [];
        public readonly Dictionary<Note, NoteHighlight> BeforeNotes = new(ReferenceEqualityComparer.Instance), AfterNotes = new(ReferenceEqualityComparer.Instance);
        public ReviewRow[] Rows = [];
        public ReviewMark[] Threads = [];
        public ReviewMarker[] Pins = [];
        public ReviewRow? Selected;
        public Note? Focus;
        public int SelectionCount;
        public int Index = -1;
        public int Navigation;
        public ReviewMark? Conversation;
        public bool Writing, Editing;
        public string Draft = "";
        public bool HasDraft => !string.IsNullOrWhiteSpace(Draft) && (!Editing || Draft != Conversation?.Text);
    }

    sealed record ReviewRow(ChartChange? Change, ReviewMark? Mark)
    {
        public double Time => Mark?.Time ?? Change!.Time;
        public int Lane => Mark?.Lane ?? Change!.Lane;
        public bool Old => Mark?.Old ?? (Change?.After == null);
        public string Title => Mark != null ? Mark.Resolved ? "已解决" : "讨论" : Change?.Kind switch
        {
            ChangeKind.Added => "新增", ChangeKind.Removed => "删除", ChangeKind.Moved => "调时",
            ChangeKind.Timing => "节拍", ChangeKind.Field => "信息", _ => "修改"
        };
        public string Tint => Mark != null ? Mark.Resolved ? muted : gold : Change?.Kind switch
        {
            ChangeKind.Removed => removedColour, ChangeKind.Timing or ChangeKind.Field => "88D9FF", _ => changeColour
        };
    }

    readonly record struct ReviewMarker(double Time, int Lane, ReviewRow Row, bool Old);

    ReviewState? review;
#if !WEB
    ReviewState? suspendedReview;
#endif
    string reviewer = "谱师";
    bool heldOriginal;
    bool Reviewing => page == reviewPage && review != null;
    Chart? ReviewAudioMap => !Reviewing ? null : ShowingOriginal ? review!.Previous :
        review!.ComparedChart == chart && review.Output != chart ? review.Output : null;
    bool ReviewEditing => Reviewing && !ReviewReadOnly && (!review!.Single || !ShowingOriginal);
    bool ShowingOriginal => review!.Old ^ heldOriginal;
    bool ReviewDirty => review != null && (review.Changed || review.HasDraft || !ReviewReadOnly && review.Written != doc.PlayerText);
#if !WEB
    string reviewAudioCache => Path.Combine(smoke ? Path.GetFullPath("MaiEditor.VisualTests/review") : data, "ReviewAudio");
#endif

    void EnterReview()
    {
        if (EditingGesture || full || chart.Errors.Count > 0)
        {
            Msg("请先完成当前编辑并检查 Simai 语法");
            return;
        }
        if (review == null)
        {
#if WEB
            bool saved = doc.Dirty;
#else
            bool saved = doc.Path != null && doc.Dirty;
#endif
            review = new(saved ? doc.SavedStandard : doc.PlayerText, doc.PlayerText) { SourceLabel = saved ? "上次保存" : "本次起点" };
        }
        page = reviewPage;
        heldOriginal = false;
        tool = 0;
#if !WEB
        following = default;
#endif
        ClosePopup();
        RefreshReview();
    }

    void EndReview()
    {
        void Close()
        {
            review = null;
            if (page == reviewPage) page = 1;
        }
        if (ReviewDirty) Confirm("结束这次审阅？", "尚未保存的对照和讨论将丢失。新版谱面保留在编辑器中。", "结束审阅", Close);
        else Close();
    }

    void RefreshReview()
    {
        if (review is not { } state || state.Compared == doc.Text && state.ComparedChart == chart && state.Level == doc.Level && state.Project == doc.Project) return;
        if (state.Level != doc.Level)
        {
            if (!state.HasDraft) state.Conversation = null;
            state.Selected = null;
            if (!state.HasDraft) state.Writing = state.Editing = false;
            heldOriginal = false;
        }
        var baseline = new Document(state.Baseline) { Level = doc.Level };
        if (state.Compared == null || state.Level != doc.Level) state.Previous = baseline.Read();
        state.Level = doc.Level;
        state.Compared = doc.Text;
        state.ComparedChart = chart;
        state.Project = doc.Project;
        state.ReferenceByOutput.Clear();
        state.OutputByReference.Clear();
        state.Output = chart;
        if (doc.Compiled is { } build && build.OutputInReferenceOrder.Count == chart.Notes.Count)
        {
            state.Output = build.Chart;
            for (int i = 0; i < chart.Notes.Count; i++)
            {
                var note = build.OutputInReferenceOrder[i];
                state.ReferenceByOutput.Add(note,chart.Notes[i]);
                state.OutputByReference.Add(chart.Notes[i],note);
            }
        }
        state.Changes = ChartComparison.Fields(baseline, doc, doc.Level)
            .Concat(ChartComparison.Compare(state.Previous, state.Output)).ToArray();
        state.Removed.Clear();
        state.BeforeNotes.Clear();
        state.AfterNotes.Clear();
        foreach (var change in state.Changes)
        {
            if (change.Before is { Index: >= 0 } a)
            {
                var note = state.Previous.Notes[a.Index];
                bool removed = change.Kind == ChangeKind.Removed;
                if (removed) state.Removed.Add(note);
                state.BeforeNotes.Add(note, new(removed ? removedColour : changeColour, removed));
            }
            if (change.After is { Index: >= 0 } b) state.AfterNotes.Add(state.Output.Notes[b.Index], new(changeColour));
        }
        UpdateReviewRows(state);
        EnsureReviewLength();
    }

    void UpdateReviewRows(ReviewState state, Guid? active = null)
    {
        state.Threads = state.Marks.Where(m => m.Level == doc.Level).OrderBy(m => m.Time).ToArray();
        IEnumerable<ReviewRow> items = state.Filter switch
        {
            ReviewFilter.Changes or ReviewFilter.Deleted => [],
            ReviewFilter.Unresolved => state.Threads.Where(m => !m.Resolved).Select(m => new ReviewRow(null, m)),
            _ => state.Threads.Select(m => new ReviewRow(null, m))
        };
        if (state.Filter is ReviewFilter.All or ReviewFilter.Changes or ReviewFilter.Deleted)
            items = items.Concat(state.Changes.Where(c => state.Filter != ReviewFilter.Deleted || c.Kind == ChangeKind.Removed)
                .Select(c => new ReviewRow(c, null)));
        state.Rows = items.OrderBy(r => r.Time).ThenBy(r => r.Lane).ToArray();
        var pins = new List<ReviewMarker>(state.Rows.Length);
        foreach (var row in state.Rows)
        {
            if (row.Change?.Before is { } a && (row.Change.After is not { } b || a.Time != b.Time || a.Lane != b.Lane))
                pins.Add(new(a.Time, a.Lane, row, true));
            if (row.Change?.After != null || row.Mark != null)
                pins.Add(new(row.Time, row.Lane, row, row.Old));
        }
        state.Pins = pins.OrderBy(p => p.Time).ToArray();
        state.Selected = state.Rows.FirstOrDefault(r => active != null ? r.Mark?.Id == active : r == state.Selected);
        state.Index = Array.IndexOf(state.Rows, state.Selected);
        state.Navigation++;
    }

    // 原有编辑工具直接更新 selected。跟随实际选区，避免还原操作指向上一次点击的改动。
    void SyncReviewSelection(ReviewState state)
    {
        Note? current = selected.Count == 1 ? focus : null;
        if (ReferenceEquals(state.Focus, current) && state.SelectionCount == selected.Count) return;
        state.Focus = current;
        state.SelectionCount = selected.Count;
        if (state.Conversation != null && state.Selected?.Mark == state.Conversation) return;
        int index = current == null ? -1 : state.Output.Notes.FindIndex(n => ReferenceEquals(state.ReferenceNote(n), current));
        int row = index < 0 ? -1 : Array.FindIndex(state.Rows, r => r.Change?.After?.Index == index);
        if (row == state.Index && (row >= 0 || state.Selected == null)) return;
        state.Index = row;
        state.Selected = row < 0 ? null : state.Rows[row];
        state.Navigation++;
        if (current != null && !state.Single) state.Old = false;
    }

    void SelectReviewRow(ReviewRow row, bool? old = null)
    {
        if (review is not { } state || pending.Active || ObjectDrag) return;
        if (Playing) Toggle();
#if !WEB
        following = default;
#endif
        int index = Array.IndexOf(state.Rows, row);
        if (row.Change != null && index < 0) { Msg("对照已更新，请重新选择"); return; }
        state.Selected = row;
        state.Index = index;
        state.Navigation++;
        state.Old = old ?? row.Old;
        heldOriginal = false;
        var point = state.Old ? row.Change?.Before : row.Change?.After;
        Seek(point?.Time ?? row.Time);
        tool = 0;
        selected.Clear();
        if (row.Change?.After is { Index: >= 0 } n && n.Index < state.Output.Notes.Count)
            selected.Add(state.ReferenceNote(state.Output.Notes[n.Index]));
        if (row.Mark is { Old: false } mark && FindAnchor(state.Output, mark) is { } note)
            selected.Add(state.ReferenceNote(note));
        state.Focus = selected.Count == 1 ? focus : null;
        state.SelectionCount = selected.Count;
        ResetPicks();
    }

    static Note? FindAnchor(Chart map, ReviewMark mark)
    {
        if (mark.Lane == 0 || mark.Subject == "") return null;
        return map.Notes.Where(n => Math.Abs(n.Time - mark.Time) < .001 && NoteTracks.Lane(n) == mark.Lane &&
            ShortReviewText(n.Raw, 256) == mark.Subject).Skip(mark.Occurrence).FirstOrDefault();
    }

    void ReviewStep(int direction)
    {
        if (review is not { Rows.Length: > 0 } state || EditingGesture) return;
        int index = state.Index;
        if (index < 0)
        {
            index = direction > 0 ? Array.FindIndex(state.Rows, r => r.Time >= Time - .001)
                : Array.FindLastIndex(state.Rows, r => r.Time <= Time + .001);
            if (index < 0) index = direction > 0 ? 0 : state.Rows.Length - 1;
        }
        else index = (index + direction + state.Rows.Length) % state.Rows.Length;
        OpenReviewRow(state.Rows[index]);
    }

    void OpenReviewRow(ReviewRow row)
    {
        if (review is not { } state || pending.Active || ObjectDrag) return;
        FinishDiscussion(() =>
        {
            SelectReviewRow(row);
            state.Conversation = row.Mark;
        });
    }

    void SetReviewMode(int mode)
    {
        if (review is not { } state || EditingGesture) return;
        heldOriginal = false;
        state.Single = mode != 2;
        state.Old = mode == 0;
        if (state.Old) tool = 0;
        if (!Playing && state.Selected?.Change is { } change &&
            (state.Old ? change.Before : change.After) is { } point &&
            Math.Abs((state.Old ? change.After : change.Before)?.Time - Time ?? double.MaxValue) < 1)
            Seek(point.Time);
    }

    void ReviewLevel(int id)
    {
        if (review == null || doc.Level == id || EditingGesture) return;
        FinishDiscussion(() =>
        {
            doc.Level = id;
            timingIndex = -1;
            Reload();
            RefreshReview();
        });
    }

    int[] ReviewLevels()
    {
        var previous = new Document(review!.Baseline);
        return Enumerable.Range(1, 7).Where(id => doc.Get("inote_" + id) != "" ||
            previous.Get("inote_" + id) != "" || review.Marks.Any(m => m.Level == id)).ToArray();
    }

    void NextReviewLevel()
    {
        var ids = ReviewLevels();
        if (ids.Length > 0) ReviewLevel(ids[(Array.IndexOf(ids, doc.Level) + 1) % ids.Length]);
    }

    static string ShortReviewText(string value, int max)
    {
        value = value.ReplaceLineEndings(" ").Replace('\t', ' ');
        if (value.Length <= max) return value;
        int n = max - 1;
        if (n > 0 && char.IsHighSurrogate(value[n - 1])) n--;
        return value[..n] + "…";
    }

}
#endif
