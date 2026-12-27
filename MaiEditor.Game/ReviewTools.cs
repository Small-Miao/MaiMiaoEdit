#if !ANDROID
using MaiEditor.Collaboration;
#if !WEB
using osu.Game.Graphics.Sprites;
using Fill = osu.Framework.Graphics.Shapes.Box;
#endif
namespace MaiEditor;

public partial class Studio
{
#if !WEB
    ReviewTools? reviewTools;
#endif
    const int reviewRail = 115, reviewToolbar = 64, reviewFooter = 77;
    double snippetEnd = -1, snippetReturn;
    // 审阅面板的提示行在左侧，避免悬浮消息遮住还原、试听和批注按钮。
    bool ReviewFooterMessage => Reviewing && welcome == null && !pending.Active && messageUntil > Clock.CurrentTime;
    ChartChange? ActiveChange => review?.Selected?.Change;

    void FilterReview(ReviewFilter next)
    {
        review!.Filter = next;
        UpdateReviewRows(review);
    }

    void FilterMenu() => ShowPopup(Ui.Tr("筛选审阅"), [
        new(Ui.Tr("全部"), () => FilterReview(ReviewFilter.All)),
        new(Ui.Tr("仅看删除"), () => FilterReview(ReviewFilter.Deleted)),
        new(Ui.Tr("仅看未解决的批注"), () => FilterReview(ReviewFilter.Unresolved))
    ], new(W - 285, NoteTracks.Bottom + 119));

    void ReviewOptions()
    {
        List<Option> options = [];
#if WEB
        if (toy)
        {
            ShowPopup(Ui.Tr("审阅选项"), [
                new(Ui.Tr("打开谱面包"), BrowseReview, ".maiz"), new(Ui.Tr("选择原稿"), PickBaseline, ".maiz"),
                new(Ui.Tr("匹配音乐"), MatchReviewAudio), new(Ui.Tr("导出含审阅的谱面包"), ExportPackageDialog, ".maiz"),
                new(Ui.Tr("结束审阅"), EndReview, Danger: true)
            ], new(W - 285, NoteTracks.Bottom + 60));
            return;
        }
#endif
        if (!InRoom) options.Add(new(Ui.Tr("打开审阅包"), BrowseReview, ".maireview"));
        if (!ReviewReadOnly)
        {
#if !WEB
            if (InRoom) options.Add(new(Ui.Tr("发送审阅到房间"), ShareReviewDialog));
#endif
            options.Add(new(Ui.Tr("选择原稿"), PickBaseline, "maidata.txt"));
        }
        options.Add(new(InRoom ? Ui.Tr("房间素材") : Ui.Tr("匹配音乐"), MatchReviewAudio));
        if (!InRoom) options.Add(new(Ui.Tr("另存新版谱面"), () => SaveDialog(true), "maidata.txt"));
        options.Add(new(Ui.Tr("结束审阅"), EndReview, Danger: true));
        ShowPopup(Ui.Tr("审阅选项"), options, new(W - 285, NoteTracks.Bottom + 60));
    }

    void ReviewLevelMenu()
    {
        var ids = ReviewLevels();
        if (ids.Length == 0) { Msg(Ui.Tr("没有其他难度")); return; }
        ShowPopup(Ui.Tr("切换难度"), ids.Select(i =>
        {
            int open = review!.Marks.Count(m => !m.Resolved && m.Level == i);
            return new Option((doc.Level == i ? "✓   " : "") + levels[i], () => ReviewLevel(i), open > 0 ? Ui.F($"{open} 条待解决") : doc.Get("lv_" + i));
        }), new(17, NoteTracks.Bottom + 59));
    }

    bool CanRestore(ChartChange change) => review is { } state && !ReviewReadOnly && state.ComparedChart == chart &&
        state.Compared == doc.Text && ChartComparison.Restore(state.Previous, chart, change) != null;

    // 只为刚写入的本地版本提供快捷撤销。切换难度、重载或发生其他编辑后不再展示。
    sealed record LocalRestore(ReviewState State, Chart Chart, string Text, int Level, double Until);
    LocalRestore? lastRestore;
    bool CanUndoRestore => lastRestore is { } last && Reviewing && !InRoom && !ReviewReadOnly && !EditingGesture &&
        last.State == review && last.Chart == chart && ReferenceEquals(last.Text, doc.Text) &&
        last.Level == doc.Level && Clock.CurrentTime < last.Until;

    void UndoRestore()
    {
        if (!CanUndoRestore) return;
        lastRestore = null;
        if (Playing) Toggle();
        UndoEdit(false);
    }

    void RestoreChange()
    {
        if (review is not { } state || ActiveChange is not { } change || !CanRestore(change) ||
            ChartComparison.Restore(state.Previous, chart, change) is not { } edit)
            throw new InvalidOperationException(Ui.Tr("这处更改已更新，请重新选择"));
        if (Playing) Toggle();
#if !WEB
        if (InRoom) RoomNotes(RoomChange(edit.Index < 0 ? null : chart.Notes[edit.Index], edit.Raw, edit.Time, edit.Stream), edit.Time);
        else
#endif
        {
            var result = SharedEdits.Apply(body, chart, (double)doc.FirstMilliseconds(doc.Level), [edit]);
            var before = doc.Text;
            Commit(result.Body);
            if (!ReferenceEquals(before, doc.Text))
                lastRestore = new(state, chart, doc.Text, doc.Level, Clock.CurrentTime + 5000);
            Seek(edit.Time);
        }
        state.Old = false;
        state.Selected = null;
        selected.Clear();
        Msg(InRoom ? Ui.Tr("已提交还原请求") : Ui.Tr("已还原这处改动    ·    ") + Shortcut(Cmd.Undo) + Ui.Tr(" 可撤销"));
    }

    void PlaySnippet()
    {
        if (snippetEnd >= 0) { EndSnippet(); return; }
        if (Playing) Toggle();
        var state = review!;
        var point = ShowingOriginal ? ActiveChange?.Before : ActiveChange?.After;
        var map = ShowingOriginal ? state.Previous : chart;
        double t = point?.Time ?? state.Selected?.Time ?? focus?.Time ?? Time;
        double beat = Math.Clamp(map.At(t).Beat, 180, 900);
        double end = point is { Index: >= 0 } p ? map.Notes[p.Index].End :
            !ShowingOriginal && focus is { } note && note.Time == t ? note.End : t;
        snippetReturn = t;
        Seek(Math.Max(0, t - Math.Max(700, 2 * beat)));
        Toggle();
        snippetEnd = Math.Min(Duration - 1, Math.Max(end + beat, t + beat * 2));
    }

    void EndSnippet()
    {
        if (Playing) Toggle();
        Seek(snippetReturn);
        snippetEnd = -1;
    }

    void SyncReviewTools()
    {
        if (lastRestore != null && !CanUndoRestore) lastRestore = null;
        if (snippetEnd >= 0)
        {
            if (!Reviewing || full) snippetEnd = -1;
            else if (Time >= snippetEnd) EndSnippet();
            else if (!Playing) snippetEnd = -1;
        }
#if WEB
        if (Reviewing && !full)
        {
            int start = used, firstHit = clicks.Count;
            DrawReviewTools();
            MoveWorkspaceItems(start, firstHit);
        }
    }
#else
        if (!Reviewing || full)
        {
            if (reviewTools != null) stage.Remove(reviewTools, true);
            reviewTools = null;
            return;
        }
        if (reviewTools == null) stage.Add(reviewTools = new ReviewTools(this));
        reviewTools.Refresh(review!);
        reviewTools.X = DrawerOffset(0);
    }

    sealed partial class ReviewTools : Container
    {
        readonly Studio app;
        readonly QuietAction[] modes = new QuietAction[3], tools = new QuietAction[7];
        readonly QuietAction difficulty, original, restore, undoRestore, listen, annotate;
        readonly Container rail, context, headings;
        readonly OsuSpriteText detail, hint, status, legend;
        public ReviewTools(Studio app)
        {
            this.app = app;
            Y = NoteTracks.Bottom;
            Depth = -3;
            void Run(Action action)
            {
                if (!app.Reviewing || app.modal || app.settings != null || app.EditingGesture || app.ChatVisible || app.full) return;
                app.Safe(action);
            }

            Add(headings = new Container { RelativeSizeAxes = Axes.X, Height = reviewToolbar });
            headings.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Heading) });
            headings.Add(difficulty = new QuietAction(Ui.Tr("难度"), 8, 10, 156, 44, () => Run(app.ReviewLevelMenu), FontAwesome.Solid.LayerGroup, bright));
            headings.Add(original = new QuietAction(Ui.Tr("原稿"), 170, 10, 181, 44, () => Run(app.PickBaseline), FontAwesome.Solid.FolderOpen, muted, 16));
            headings.Add(legend = UiText("", 373, 32, 15, muted, false, 265));
            string[] names = [Ui.Tr("原稿"), Ui.Tr("新版"), Ui.Tr("并排")];
            IconUsage[] glyphs = [FontAwesome.Solid.History, FontAwesome.Solid.Pen, FontAwesome.Solid.Columns];
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                headings.Add(modes[i] = new QuietAction(names[k], -350 + i * 112, 11, 104, 42, () => Run(() => app.SetReviewMode(k)),
                    glyphs[i], k == 0 ? oldTint : cyan, 17) { Anchor = Anchor.TopRight });
            }

            Add(rail = new Container { Width = reviewRail, Height = 421, Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft });
            rail.Add(Block(7, 0, reviewRail - 9, rail.Height, panel, .86f));
            string[] captions = [Ui.Tr("选择"), "Tap", "Hold", "Slide", "Touch", "T-Hold", "Simai"];
            for (int i = 0; i < tools.Length; i++)
            {
                var cmd = i == 6 ? Cmd.Text : (Cmd)((int)Cmd.Select + i);
                IconUsage symbol = i == 0 ? FontAwesome.Solid.MousePointer : i == 6 ? FontAwesome.Solid.Code : FontAwesome.Solid.Circle;
                var button = tools[i] = new QuietAction(captions[i], 11, 11 + 58 * i, 94, 50, () => Run(() => app.RunCommand(cmd)), symbol, cyan, 15);
                rail.Add(button);
                if (i is 0 or 6) continue;
                button.Symbol!.Alpha = 0;
                var icon = app.NoteToolIcon(i);
                icon.Size = new(24);
                icon.Origin = Anchor.Centre;
                icon.Position = new(20, 25);
                button.Add(icon);
            }
            Add(context = new Container { RelativeSizeAxes = Axes.X, Height = reviewFooter, Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft });
            context.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Base) });
            context.Add(detail = UiText("", 20, 23, 19, bright, true));
            context.Add(hint = UiText("", 20, 52, 15, muted));
            context.Add(restore = new QuietAction(Ui.Tr("还原这处"), -465, 16, 150, 44, () => Run(app.RestoreChange), FontAwesome.Solid.Undo, gold)
                { Anchor = Anchor.TopRight }.Framed(EditorTheme.Caution));
            context.Add(undoRestore = new QuietAction(Ui.Tr("已还原 · 撤销"), -465, 16, 150, 44, () => Run(app.UndoRestore), FontAwesome.Solid.Undo, cyan)
                { Anchor = Anchor.TopRight }.Framed(EditorTheme.Current));
            context.Add(listen = new QuietAction(Ui.Tr("试听"), -285, 16, 113, 44, () => Run(app.PlaySnippet), FontAwesome.Solid.Play, cyan)
                { Anchor = Anchor.TopRight });
            context.Add(annotate = new QuietAction(Ui.Tr("写批注"), -159, 16, 142, 44, () => Run(app.MarkSelection), FontAwesome.Solid.Comment, gold, 17)
                { Active = true, Anchor = Anchor.TopRight });
            Add(status = UiText("", 23, 91, 16, muted, true));
        }

        public void Refresh(ReviewState state)
        {
            Size = new(app.ReviewLeft, app.workHeight);
            bool canChange = !app.ReviewReadOnly && !app.EditingGesture;
            difficulty.Title.Text = levels[app.doc.Level];
            difficulty.Title.Colour = Col(colours[app.doc.Level]);
            original.Title.Text = state.SourceLabel;
            original.Alpha = app.ReviewReadOnly ? 0 : 1;
            legend.Text = app.Shortcut(Cmd.Panels) is { Length: > 0 } key ? Ui.F($"按住 {key} 快速对照") : Ui.Tr("点击右侧切换视图");
            int view = !state.Single ? 2 : app.ShowingOriginal ? 0 : 1;
            for (int i = 0; i < 3; i++) modes[i].Active = i == view;
            rail.Alpha = app.ReviewEditing ? 1 : 0;
            for (int i = 0; i < tools.Length; i++) tools[i].Active = i == app.tool;
            status.Text = state.Single ? app.ShowingOriginal ? Ui.Tr("原稿   /   只读") : app.ReviewReadOnly ? Ui.Tr("新版   /   旁观") : Ui.Tr("新版   /   编辑") : "";
            status.Colour = Col(app.ShowingOriginal ? oldTint : cyan);
            restore.Alpha = canChange && app.ActiveChange is { } change && app.CanRestore(change) ? 1 : 0;
            undoRestore.Alpha = restore.Alpha == 0 && app.CanUndoRestore ? 1 : 0;
            listen.Title.Text = app.snippetEnd >= 0 ? Ui.Tr("停止") : Ui.Tr("试听此拍");
            listen.Symbol!.Icon = app.snippetEnd >= 0 ? FontAwesome.Solid.Stop : FontAwesome.Solid.Play;
            annotate.Alpha = app.ReviewReadOnly ? 0 : 1;
            hint.MaxWidth = detail.MaxWidth = Width - 502;
            var row = state.Selected;
            var note = app.focus;
            if (app.pending.Active)
            {
                detail.Text = Ui.Tr("正在绘制 Slide");
                hint.Text = Ui.Tr("Enter 完成    ·    Backspace 撤点    ·    Esc 取消");
                restore.Alpha = undoRestore.Alpha = listen.Alpha = annotate.Alpha = 0;
            }
            else if (row?.Change is { } entry)
            {
                detail.Text = $"{row.Title}    {Stamp(row.Time)}    " + (row.Lane == 0 ? "" : Ui.F($"第 {row.Lane} 轨"));
                hint.Text = ShortReviewText(entry.Before?.Raw ?? Ui.Tr("无"), 29) + "    →    " + ShortReviewText(entry.After?.Raw ?? Ui.Tr("无"), 29);
            }
            else if (row?.Mark is { } m)
            {
                detail.Text = m.Author + "    ·    " + Stamp(m.Time);
                hint.Text = m.Text;
            }
            else
            {
                detail.Text = note == null ? Ui.Tr("在谱面上检查改动") : $"{Ui.Tr(note.Kind)}   ·   {Stamp(note.Time)}   ·   {ShortReviewText(note.Raw, 24)}";
                hint.Text = app.ReviewReadOnly ? Ui.Tr("点击右侧条目定位   ·   原稿只读") :
                    state.Single && app.ShowingOriginal ? Ui.Tr("切回新版即可编辑    ·    红边虚影表示删除") :
                    Ui.Tr("绿色描边表示改动    ·    红边虚影表示删除    ·    右键添加批注");
            }
            hint.Colour = Col(app.ReviewFooterMessage ? gold : muted);
            if (app.ReviewFooterMessage) hint.Text = app.message;
        }
    }
#endif
}
#endif
