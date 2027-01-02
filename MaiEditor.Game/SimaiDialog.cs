using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Platform;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;
namespace MaiEditor;

public partial class Studio
{
    void ShowEditor() => ShowEditorAt((page == 3 ? designSelection.FirstOrDefault()?.Position : focus?.Position)
        ?? EditMap.Notes.LastOrDefault(n => n.Time <= Time)?.Position
        ?? (EditStream > 0 ? chart.Alpha!.Streams[EditStream - 1].Position : 0));
    EditorDialog? simaiPane;
    Document? scriptDoc;
    int scriptLevel;
    string scriptSnapshot = "";
    int scriptCaret;
    bool scriptRoom;
    string? scriptDraft;
    Action? scriptFlush;
    Action? refreshScriptLanguage;

    void SyncSimaiPage()
    {
        bool visible = page == simaiPage && !full && welcome == null;
        if (modal) return;
#if !ANDROID
        // F5 暂时隐藏正文，保留输入、选择和同步基线。退出后再追上房间版本。
        if (simaiPane != null && scriptRoom && InRoom && page == simaiPage)
        {
            simaiPane.Alpha = full ? 0 : 1;
            if (full) return;
        }
#endif
        // 同难度更新由 RoomScriptDraft 合并，不能因此重建编辑器。
        bool same = scriptLevel == doc.Level && scriptRoom == InRoom &&
            (scriptDoc == doc && scriptSnapshot == doc.Text || InRoom);
        if (simaiPane != null && (!visible || !same || repairOffset.HasValue || simaiPane.Card.Width != scriptWidth || simaiPane.Card.Height != workHeight))
            simaiPane.Close();
        if (!visible)
        {
            if (!same)
            {
                scriptDoc = null;
                scriptDraft = null;
                scriptSnapshot = "";
            }
            return;
        }
        if (simaiPane != null)
        {
            simaiPane.RefreshPanel?.Invoke();
            return;
        }
        if (!same)
        {
            scriptCaret = chart.Notes.LastOrDefault(n => n.Time <= Time)?.Position ?? 0;
            scriptDraft = null;
        }
        scriptDoc = doc;
        scriptLevel = doc.Level;
        scriptSnapshot = doc.Text;
        scriptRoom = InRoom;
        int? repair = repairOffset;
        repairOffset = null;
        try { ShowEditorAt(repair ?? scriptCaret, true, repair.HasValue); }
        catch (InvalidOperationException error) when (InRoom)
        {
            page = lastVmPage;
            Msg(error.Message);
        }
    }

    EditorDialog OpenScriptPane()
    {
        var pane = new EditorDialog(this, null, scriptWidth, workHeight)
            { Docked = true, ScriptPane = true, Depth = -4 };
        pane.Dim.Alpha = 0;
        pane.Drawers = opening => pane.Alpha = opening ? 1 : 0;
        var card = pane.Card;
        card.Anchor = card.Origin = Anchor.TopLeft;
        card.Position = new(0, NoteTracks.Bottom);
        card.CornerRadius = 0;
        card.Add(Block(0, 0, scriptWidth, workHeight, EditorTheme.Base));
        card.Add(Block(0, 0, scriptWidth, 61, EditorTheme.Heading));
        card.Add(Block(scriptWidth - 2, 0, 2, workHeight, EditorTheme.Border));
        card.ChangeChildDepth(pane.Status, -1);
        pane.Caption("Simai", 21, 30, 24, violet, true);
        pane.Caption(levels[doc.Level] + "    " + level, 111, 31, 16, colours[doc.Level], true).MaxWidth = Math.Max(0, scriptWidth - 610);
        stage.Add(pane);
        pane.Show();
        return simaiPane = pane;
    }

    void ShowEditorAt(int position, bool side = false, bool selectError = false)
    {
        if (!side && InRoom && simaiPane != null)
        {
            simaiPane.Focus(simaiPane.InitialFocus);
            return;
        }
        var editing = InRoom ? new Document(doc.Text) { Level = doc.Level } : doc;
        Chart? draftChart = null;
        SimaiPlayhead? draftHead = null;
        int[] draftOffsets = [];
        string draftBody = "";
        Chart Displayed() => draftChart ?? chart;
        string TextBody() => editing.Get(editing.Key);
#if !ANDROID
        RoomScriptDraft? live = null;
        if (InRoom && (roomScript != null || reservation != default || EditingGesture))
            throw new InvalidOperationException(Ui.Tr("请先结束当前编辑"));
#endif
        var d = side ? OpenScriptPane() : Popup($"Simai    /    {levels[doc.Level]}    {level}", 1160, 864);
        var newline = doc.Text.Contains("\r\n") ? "\r\n" : "\n";
        // 文档的换行符可能是 CRLF，文本控件和语法器统一使用 LF 坐标。
        static int Offset(string source, int index)
        {
            var prefix = source.AsSpan(0, Math.Clamp(index, 0, source.Length));
            return prefix.Length - prefix.Count('\r');
        }
        string initial = side && !InRoom && scriptDraft != null ? scriptDraft.ReplaceLineEndings(newline) : body;
        var buffer = new SimaiBuffer(initial, Offset(initial, position));
        void SelectProblem(int raw)
        {
            int start = Offset(TextBody(), raw);
            buffer.Move(start);
            if (start < buffer.Text.Length) buffer.Move(start + (char.IsSurrogatePair(buffer.Text, start) ? 2 : 1), true);
        }
        if (selectError) SelectProblem(position);
        string accepted = buffer.Text;
        bool rejectedField = false;
        int x = side ? 16 : 30;
        var view = new CodeView(buffer, d, side ? scriptWidth - 32 : 1100, side ? workHeight - 216 : 572)
        { Position = new(x, side ? 129 : 159) };
        d.Card.Add(view);
        d.InitialFocus = view;
        var summary = d.Caption("", x, side ? workHeight - 25 : 812, side ? 15 : 17, muted);
        summary.MaxWidth = side ? scriptWidth - 194 : 510;
        ((SpriteText)summary).Truncate = true;
        d.Status.X = x;
        d.Status.Y = side ? workHeight - 63 : 750;
        d.Status.MaxWidth = side ? scriptWidth - 175 : 1090;
        d.Status.Colour = Col(gold);
        int currentError = 0;
        List<Issue> errors = [];
        void IndexErrors(string text)
        {
            currentError = 0;
            errors.Clear();
            int from = 0, removed = 0;
            foreach (var error in Displayed().Errors.OrderBy(e => e.Position))
            {
                int offset = Math.Clamp(error.Position, from, text.Length);
                removed += text.AsSpan(from, offset - from).Count('\r');
                errors.Add(new(offset - removed, error.Message));
                from = offset;
            }
        }
        IndexErrors(body);
        int revision = 0, checking = 0;
        bool pendingChanges = false;
        Task<(string Source, Chart Parsed)>? worker = null;
        var roomDraft = InRoom;
        StudioButton? inlineSave = null;
        void Refresh()
        {
            if (side && d == simaiPane)
            {
                // 大谱等待当前版本解析完成，协作草稿使用自己的位置，不定位到上一份正文。
                scriptCaretTime = pendingChanges ? null : roomDraft
                    ? (draftHead ??= new(Displayed())).CaretTime(buffer.Caret + (newline.Length - 1) * buffer.Row)
                    : scriptPlayhead.CaretTime(ScriptPosition(buffer.Row, buffer.Column));
            }
            var err = pendingChanges || view.Suggesting || errors.Count == 0 ? null : errors[currentError];
            string action = Ui.Tr("保存");
            string state = doc.Dirty ? Ui.Tr("未保存") : Ui.Tr("已保存");
#if !ANDROID
            if (live != null)
            {
                action = live.Conflict ? Ui.Tr("取最新") : Ui.Tr("同步");
                state = live.State;
            }
#endif
            if (inlineSave != null)
            {
                bool active = roomDraft || pendingChanges || doc.Dirty;
                inlineSave.BackgroundColour = Col(active ? cyan : EditorTheme.Button);
                inlineSave.Set(action, 16, 90, active);
            }
            if (pendingChanges) state = Ui.Tr("正在检查");
            summary.Text = Ui.F($"行 {buffer.Row + 1}    列 {buffer.Column + 1}      /      {Displayed().Notes.Count} 物件      ·      {state}");
            d.Status.Text = err == null ? side ? Ui.Tr("Ctrl + 空格 补全    ·    紫线指示编辑位置    ·    Ctrl + Enter 试听") : "" :
                $"{currentError + 1} / {errors.Count}    {err.DisplayMessage}" + (side ? Ui.Tr("    ·    预览上一有效版本") : "");
            if (rejectedField) d.Status.Text = Ui.Tr("这里只能编辑当前难度正文，完整谱面请使用「打开项目」");
            view.Error = err?.Position ?? -1;
        }

        // 后台只解析不可变的文本快照。窗口线程是唯一能修改文档、撤销栈和当前谱面的地方。
        Func<(string Source, Chart Parsed)> Snapshot()
        {
            string source = editing.Text, key = editing.Key, draft = buffer.Text;
            int difficulty = editing.Level;
            string lineEnding = newline;
            return () =>
            {
                var value = draft.TrimEnd().ReplaceLineEndings(lineEnding);
                var next = Document.Set(source, key, value);
                return (next, new Document(next) { Level = difficulty }.Read());
            };
        }
        void Flush()
        {
            if (!pendingChanges) return;
            if (side && !roomDraft && (editing.Text != scriptSnapshot || editing != doc || editing.Level != scriptLevel))
            {
                pendingChanges = false;
                worker = null;
                return;
            }
            var (next, parsed) = checking == revision && worker != null ? worker.GetAwaiter().GetResult() : Snapshot()();
            worker = null;
            pendingChanges = false;
            editing.Change(next);
            if (side && !roomDraft) scriptSnapshot = next;
            draftChart = parsed;
            draftHead = null;
            draftOffsets = [];
            if (!roomDraft) ApplyScriptSnapshot(parsed);
#if !ANDROID
            else live?.Parsed(parsed);
#endif
            IndexErrors(TextBody());
            Refresh();
        }

        void CheckLater(int version)
        {
            if (version != revision || !pendingChanges || !d.Current) return;
            if (worker is { IsCompleted: false })
            {
                // 同一对话框至多有一份大谱在解析，合并这段时间内的连续输入。
                Scheduler.AddDelayed(() => CheckLater(version), 80);
                return;
            }
            checking = version;
            worker = Task.Run(Snapshot());
            _ = worker.ContinueWith(done =>
            {
                _ = done.Exception;
                Scheduler.Add(() =>
                {
                    if (worker != done || version != revision || !pendingChanges) return;
                    d.Run(() => { Flush(); view.Redraw(); });
                });
            }, TaskScheduler.Default);
        }
        void Changed()
        {
#if !ANDROID
            if (roomDraft && roomClient?.Self?.Role == MaiEditor.Collaboration.RoomRole.Viewer)
            {
                buffer.Restore(accepted);
                d.Status.Text = Ui.Tr("旁观者只能查看");
                return;
            }
#endif
            rejectedField = side && Document.ContainsField(buffer.Text);
            if (rejectedField)
            {
                buffer.Restore(accepted);
                return;
            }
            accepted = buffer.Text;
            pendingChanges = true;
#if !ANDROID
            live?.Changed();
#endif
            int version = ++revision;
            if (buffer.Text.Length <= 32768) Flush();
            else Scheduler.AddDelayed(() => CheckLater(version), 180);
        }
        void FormatMeasures()
        {
            Flush();
            if (Displayed().Errors.Count != 0) { LocateError(false); return; }
            if (buffer.FormatMeasures(meter))
            {
                Changed();
                Flush();
            }
            view.Reveal();
            d.Focus(view);
        }
        void UndoText(bool redo)
        {
            Flush();
#if !ANDROID
            if (live?.CanUndoRoom == true && (redo ? !editing.CanRedo : !editing.CanUndo))
            {
                UndoEdit(redo);
                return;
            }
#endif
            editing.Undo(redo);
            if (side && !roomDraft) scriptSnapshot = editing.Text;
            draftChart = editing.Read();
            draftHead = null;
            draftOffsets = [];
            if (!roomDraft) ApplyScriptSnapshot(draftChart);
            string text = TextBody();
            buffer.Restore(text);
#if !ANDROID
            live?.Changed();
            live?.Parsed(draftChart);
#endif
            accepted = buffer.Text;
            rejectedField = false;
            IndexErrors(text);
            view.Reveal();
        }
        void LocateError(bool previous)
        {
            Flush();
            if (errors.Count == 0) return;
            if (errors[currentError].Position == buffer.Caret)
                currentError = (currentError + errors.Count + (previous ? -1 : 1)) % errors.Count;
            else
            {
                currentError = previous ? errors.FindLastIndex(e => e.Position < buffer.Caret) :
                    errors.FindIndex(e => e.Position > buffer.Caret);
                if (currentError < 0) currentError = previous ? errors.Count - 1 : 0;
            }
            buffer.Move(errors[currentError].Position);
            view.Reveal();
            d.Focus(view);
        }
        void SaveText(bool copy)
        {
            Flush();
#if !ANDROID
            if (live?.Conflict == true) { live.Synchronize(); return; }
#endif
            if (Displayed().Errors.FirstOrDefault() is { } issue)
            {
                ShowSyntaxProblem(new ChartSyntaxException(editing.Level, TextBody(), issue.Position, issue.DisplayMessage), () =>
                {
                    SelectProblem(issue.Position);
                    view.Reveal();
                    d.Focus(view);
                });
                return;
            }
#if !ANDROID
            if (roomDraft)
            {
                live?.Synchronize();
                return;
            }
#endif
            SaveDialog(copy);
            if (d.Current)
            {
                Refresh();
                d.Focus(view);
            }
            else
                dialogs.Peek().Closed += Refresh;
        }
        view.Changed = Changed;
        view.Status = Refresh;
        view.Locate = () => { if (cfg.FollowSimai) LocateCaret(); };
        void LocateCaret()
        {
            Flush();
            if (Displayed().Errors.Count > 0)
                return;
            int row = buffer.Row;
            int raw = side && !roomDraft ? ScriptPosition(row, buffer.Column)
                : buffer.Caret + (newline.Length - 1) * row;
            var locator = side && !roomDraft ? scriptPlayhead : draftHead ??= new SimaiPlayhead(Displayed());
            if (locator.Locate(raw) is not { } target) return;
            if (!InRoom)
            {
                if (page == 1 && !IncludesStream(target.Stream)) ChooseStream(target.Stream);
                selected.Clear();
                if (target.Note != null && LayerEditable(target.Note.Stream)) selected.Add(target.Note);
            }
            Seek(target.Time);
        }
        DialogField query = null!, replacement = null!;
        void Find()
        {
            if (buffer.Find(query.Text))
            {
                view.Reveal();
                d.Focus(view);
            }
            else
                d.Status.Text = Ui.Tr("未找到匹配项");
        }
        void Replace()
        {
            int count = buffer.ReplaceAll(query.Text, replacement.Text);
            if (count > 0)
            {
                Changed();
                view.Reveal();
            }
            if (Displayed().Errors.Count == 0)
                d.Status.Text = count == 0 ? Ui.Tr("未找到匹配项") : Ui.F($"已替换 {count} 处");
            d.Focus(view);
        }
        if (side)
        {
            int fieldWidth = (scriptWidth - 298) / 2;
            query = d.Field("", x, 73, fieldWidth, Find, Ui.Tr("查找    Ctrl + F"));
            replacement = d.Field("", x + fieldWidth + 8, 73, fieldWidth, Find, Ui.Tr("替换为"));
            query.Cancel = replacement.Cancel = () => d.Focus(view);
            var nextMatch = d.Button(Ui.Tr("查找下一个"), scriptWidth - 262, 73, 119, 44, Find);
            var replaceAll = d.Button(Ui.Tr("全部替换"), scriptWidth - 135, 73, 119, 44, Replace);
            var formatCode = d.Button(Ui.Tr("格式化"), scriptWidth - 483, 12, 98, 37, FormatMeasures);
            var undoCode = d.Button(Ui.Tr("撤销"), scriptWidth - 377, 12, 74, 37, () => { UndoText(false); d.Focus(view); });
            var redoCode = d.Button(Ui.Tr("重做"), scriptWidth - 295, 12, 74, 37, () => { UndoText(true); d.Focus(view); });
            var jumpError = d.Button(Ui.Tr("定位  F8"), scriptWidth - 213, 12, 99, 37, () => LocateError(false));
            inlineSave = d.Button(InRoom ? Ui.Tr("同步") : Ui.Tr("保存"), scriptWidth - 106, 12, 90, 37, () => SaveText(false), InRoom || doc.Dirty);
            var playHere = d.Button(Ui.Tr("从光标试听"), scriptWidth - 154, workHeight - 55, 138, 40, PlayHere);
            refreshScriptLanguage = () =>
            {
                query.PlaceholderText = Ui.Tr("查找    Ctrl + F");
                replacement.PlaceholderText = Ui.Tr("替换为");
                nextMatch.Set(Ui.Tr("查找下一个"), 16, 119, false);
                replaceAll.Set(Ui.Tr("全部替换"), 16, 119, false);
                formatCode.Set(Ui.Tr("格式化"), 16, 98, false);
                undoCode.Set(Ui.Tr("撤销"), 16, 74, false);
                redoCode.Set(Ui.Tr("重做"), 16, 74, false);
                jumpError.Set(Ui.Tr("定位  F8"), 16, 99, false);
                playHere.Set(Ui.Tr("从光标试听"), 16, 138, false);
                Refresh();
            };
            scriptFlush = () =>
            {
                view.FlushTypedText();
                Flush();
            };
            d.Closed += () =>
            {
                scriptCaret = buffer.Caret + (newline.Length - 1) * buffer.Row;
                scriptDraft = roomDraft ? null : buffer.Text;
                scriptFlush = refreshScriptLanguage = null;
                simaiPane = null;
                scriptCaretTime = null;
            };
        }
        else
        {
            query = d.Field("", 30, 93, 280, Find, Ui.Tr("查找    Ctrl + F"));
            replacement = d.Field("", 322, 93, 280, Find, Ui.Tr("替换为"));
            d.Button(Ui.Tr("查找下一个"), 614, 93, 147, 44, Find);
            d.Button(Ui.Tr("全部替换"), 773, 93, 131, 44, Replace);
            d.Button(Ui.Tr("格式化"), 554, 790, 100, 46, FormatMeasures);
            d.Button(Ui.Tr("撤销"), 916, 93, 100, 44, () => { UndoText(false); d.Focus(view); });
            d.Button(Ui.Tr("重做"), 1028, 93, 102, 44, () => { UndoText(true); d.Focus(view); });
            var save = d.Button(InRoom ? Ui.Tr("同步") : Ui.Tr("保存   Ctrl S"), 826, 790, 145, 46, () => SaveText(false), InRoom);
            if (InRoom) inlineSave = save;
            d.Button(Ui.Tr("完成"), 984, 790, 146, 46, d.Close, !InRoom);
        }
        void PlayHere()
        {
            if (Playing) { Toggle(); return; }
            LocateCaret();
            if (Displayed().Errors.Count == 0) Toggle();
            else LocateError(false);
        }
        var caption = side ? summary : d.Caption(InRoom ? Ui.Tr("自动同步") : Ui.Tr("Alpha 补全    Ctrl + 空格      ·      定位错误    F8"), 770, 36, 16);
#if !ANDROID
        if (InRoom)
        {
            if (!side) d.Button(Ui.Tr("复制草稿"), 665, 790, 145, 46, () => { roomClipboard.SetText(buffer.Text); d.Status.Text = Ui.Tr("草稿已复制"); });
            d.LiveRoom = true;
            void ResetFromRoom()
            {
                revision++;
                worker = null;
                editing = new Document(doc.Text) { Level = doc.Level };
                newline = doc.Text.Contains("\r\n") ? "\r\n" : "\n";
                accepted = buffer.Text;
                pendingChanges = true;
                Flush();
                view.Reveal();
                view.Redraw();
            }
            live = roomScript = new(this, buffer, ResetFromRoom, Refresh);
            double nextPresence = 0;
            string? lastState = null;
            d.RefreshPanel = () =>
            {
                if (Clock.CurrentTime < nextPresence) return;
                nextPresence = Clock.CurrentTime + 120;
                view.SetPeerCarets(live.PeerCarets().ToArray());
                if (lastState == live.State) return;
                lastState = live.State;
                if (!side) caption.Text = lastState;
                Refresh();
            };
            d.Closed += () =>
            {
                Flush();
                live.Close();
            };
            Refresh();
        }
#endif
        if (!roomDraft) d.Closed += Flush;
        d.Shortcut = e =>
        {
            if (side && e.ControlPressed && e.Key is Key.Enter or Key.KeypadEnter)
            {
                PlayHere();
                return;
            }
            if (e.Key == Key.F8)
            {
                LocateError(e.ShiftPressed);
                return;
            }
            if (!e.ControlPressed)
                return;
            switch (e.Key)
            {
                case Key.F:
                    if (e.ShiftPressed) FormatMeasures();
                    else d.Focus(query);
                    break;
                case Key.S:
                    SaveText(e.ShiftPressed);
                    break;
                case Key.Z:
                    UndoText(e.ShiftPressed);
                    break;
                case Key.Y:
                    UndoText(true);
                    break;
            }
        };
        if (side)
        {
            SimaiHighlight Highlight()
            {
                if (pendingChanges || !Playing || full) return default;
                if (!roomDraft || !editing.Dirty) return ScriptHighlight();
                if (draftOffsets.Length == 0)
                {
                    draftOffsets = newline.Length == 1 ? buffer.Offsets : buffer.Offsets.Select((p, i) => p + i).ToArray();
                    draftBody = TextBody();
                }
                return (draftHead ??= new(Displayed())).At(timelineTime - cfg.GlobalOffset, draftBody, draftOffsets);
            }
            d.RefreshPanel += () => view.SetPlayhead(Highlight());
            if (roomDraft && initial.TrimEnd() != body) Changed();
            if (settings == null) d.Focus(view);
        }
        view.Reveal();
    }

    sealed partial class CodeRun(int pixels) : OsuSpriteText
    {
        protected override char[] FixedWidthExcludeCharacters => [];
        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (pixels > 0)
                Scale = new Vector2(pixels / Math.Max(1, Width), 1);
        }
    }

    sealed partial class CodeView : Container
    {
        const int cell = 10, height = 28, margin = 70;
        readonly int columns;
        int rows => Math.Max(4, ((int)Height - 12 - (buffer.LongestLine > columns ? railWidth : 0)) / height);
        int lastColumn => Math.Max(0, buffer.LongestLine - columns);
        static readonly TextInputProperties inputProperties = new(TextInputType.Text, true, false);
        readonly EditorDialog dialog;
        readonly SimaiBuffer buffer;
        [Resolved] private TextInputSource input { get; set; } = null!;
        [Resolved] private Clipboard clipboard { get; set; } = null!;
        readonly Container content = new() { RelativeSizeAxes = Axes.Both };
        readonly Fill playRow = new() { Colour = Col(EditorTheme.PlayRow), Alpha = 0 };
        readonly Fill playBar = new() { Colour = Col(cyan), Alpha = 0 };
        readonly Fill playCell = new() { Colour = Col(EditorTheme.PlayCell), Alpha = 0 };
        readonly Fill playLine = new() { Colour = Col(gold), Alpha = 0 };
        readonly RowScrollbar scrollbar, horizontal;
        readonly Fill caret = new() { Size = new(2, 23), Colour = Col("E8FFF8") };
        SimaiHighlight playhead;
        double manualScrollUntil;
        int top, left;
        public int Error = -1;
        public Action Changed = null!, Status = null!, Locate = null!;
        public override bool AcceptsFocus => true;
        public CodeView(SimaiBuffer text, EditorDialog owner, int width = 1100, int available = 572)
        {
            buffer = text;
            dialog = owner;
            columns = width == 1100 ? 98 : Math.Max(20, (width - margin - 20) / cell);
            Size = new(width, available);
            Masking = true;
            CornerRadius = 7;
            void ScrollFocus(bool held)
            {
                HideOptions();
                manualScrollUntil = Clock.CurrentTime + 1500;
                if (!held) dialog.Focus(this);
            }
            scrollbar = new RowScrollbar(width - railWidth, 6, available - 12,
                first => { top = first; Render(); }, ScrollFocus);
            horizontal = new RowScrollbar(58, available - railWidth, width - 58 - railWidth,
                first => { left = first; Render(); }, ScrollFocus, horizontal: true);
            Children = [
                new Fill{RelativeSizeAxes=Axes.Both,Colour=Col(EditorTheme.Input)},
                new Fill{RelativeSizeAxes=Axes.Y,Width=58,Colour=Col(ink)},
                playRow, playCell, content, playBar, playLine, caret, suggestions, scrollbar, horizontal
            ];
        }
        protected override void OnFocus(FocusEvent e)
        {
            base.OnFocus(e);
            input.OnTextInput += Type;
            input.OnImeResult += Type;
            input.Activate(inputProperties, caret.ScreenSpaceDrawQuad.AABBFloat);
            Render();
        }
        protected override void OnFocusLost(FocusLostEvent e)
        {
            FlushTypedText();
            HideOptions();
            input.OnTextInput -= Type;
            input.OnImeResult -= Type;
            input.Deactivate();
            caret.Alpha = 0;
            base.OnFocusLost(e);
        }
        // 输入源可能先于下一帧的焦点切换到达。失焦或离开当前页面前先应用已收到的文字。
        readonly System.Collections.Concurrent.ConcurrentQueue<string> typed = new();
        void Type(string value)
        {
            if (string.IsNullOrEmpty(value) || value.All(char.IsControl))
                return;
            typed.Enqueue(value);
            Scheduler.Add(FlushTypedText);
        }
        public void FlushTypedText()
        {
            while (typed.TryDequeue(out string? value))
                dialog.Run(() => Edit(() => buffer.Insert(value), true));
        }
        void Edit(Action action, bool offer = false)
        {
            action();
            Changed();
            Reveal(offer);
        }
        public void Reveal(bool offer = false)
        {
            HideOptions();
            top = Math.Clamp(top, Math.Max(0, buffer.Row - rows + 1), Math.Min(buffer.Row, Math.Max(0, buffer.Lines.Length - rows)));
            left = Math.Clamp(left, Math.Max(0, buffer.Column - columns), buffer.Column);
            if (offer) Suggest(false);
            Status();
            Render();
        }
        public void SetPlayhead(SimaiHighlight next)
        {
            if (next == playhead) return;
            playhead = next;
            if (next.Length > 0 && !scrollbar.Held && !horizontal.Held && !Suggesting && IsLoaded && !input.ImeActive && Clock.CurrentTime >= manualScrollUntil)
            {
                int y = top, x = left;
                if (next.Row < top || next.Row >= top + rows)
                    y = Math.Clamp(next.Row - rows / 3, 0, Math.Max(0, buffer.Lines.Length - rows));
                if (next.Column < left || next.Column + next.Length > left + columns)
                    x = Math.Max(0, next.Column - Math.Clamp(columns - next.Length, 0, columns / 4));
                if (y != top || x != left)
                {
                    top = y;
                    left = x;
                    Render();
                    return;
                }
            }
            PositionPlayhead();
        }

        // 普通换拍只移动四个矩形，不重排文字，也不改变光标、选择或撤销记录。
        void PositionPlayhead()
        {
            bool visible = playhead.Length > 0 && playhead.Row >= top && playhead.Row < top + rows;
            playRow.Alpha = playBar.Alpha = visible ? 1 : 0;
            int a = Math.Max(0, playhead.Column - left);
            int b = Math.Min(columns, playhead.Column + playhead.Length - left);
            playCell.Alpha = playLine.Alpha = visible && b > a ? 1 : 0;
            if (!visible) return;
            int y = 6 + (playhead.Row - top) * height;
            playRow.Position = new(0, y);
            playRow.Size = new(Width - 10, height);
            playBar.Position = new(1, y);
            playBar.Size = new(4, height);
            if (b <= a) return;
            playCell.Position = new(margin + a * cell, y);
            playCell.Size = new((b - a) * cell, height);
            playLine.Position = new(playCell.X, y + height - 2);
            playLine.Size = new(playCell.Width, 2);
        }

        public void Redraw() => Render();
        (int Offset, string Colour)[] peers = [];
        public void SetPeerCarets((int Offset, string Colour)[] next)
        {
            if (peers.SequenceEqual(next)) return;
            peers = next;
            Render();
        }

        void Render()
        {
            left = Math.Clamp(left, 0, lastColumn);
            top = Math.Clamp(top, 0, Math.Max(0, buffer.Lines.Length - rows));
            content.Clear();
            PositionPlayhead();
            void Rect(float x, float y, float w, float h, string colour, float alpha = 1)
            {
                if (w > 0)
                    content.Add(new Fill { Position = new(x, y), Size = new(w, h), Colour = Col(colour), Alpha = alpha });
            }
            void TextRun(string text, int x, int y, string colour, bool number = false)
            {
                if (text.Length == 0)
                    return;
                var line = new CodeRun(number ? 0 : text.Length * cell)
                {
                    Position = new(x, y + height / 2),
                    Origin = number ? Anchor.CentreRight : Anchor.CentreLeft,
                    Text = text.Replace('\t', ' '),
                    Font = OsuFont.GetFont(size: number ? 16 : 21, fixedWidth: true),
                    Colour = Col(colour),
                    Shadow = false
                };
                content.Add(line);
            }
            for (int row = top; row < Math.Min(buffer.Lines.Length, top + rows); row++)
            {
                int y = 6 + (row - top) * height;
                string line = buffer.Lines[row];
                int offset = buffer.Offsets[row], start = offset + left;
                if (row == buffer.Row)
                    Rect(0, y, Width - 10, height, cyan, .075f);
                TextRun((row + 1).ToString(), 48, y, row == buffer.Row ? cyan : muted, true);
                if (left > line.Length)
                    continue;
                int end = Math.Min(columns, line.Length - left);
                int a = Math.Max(0, buffer.Start - start), b = Math.Min(end + 1, buffer.End - start);
                Rect(margin + a * cell, y, (b - a) * cell, height, "4A90E2", .38f);
                void Run(int from, int to, string colour)
                {
                    int u = Math.Max(from, left), v = Math.Min(to, left + end);
                    if (v > u)
                        TextRun(line[u..v], margin + (u - left) * cell, y, colour);
                }
                var syntax = buffer.Syntax.Range(start, end);
                for (int u = 0; u < syntax.Length;)
                {
                    int v = u + 1;
                    while (v < syntax.Length && syntax[v] == syntax[u]) v++;
                    Run(left + u, left + v, Ink(syntax[u]));
                    u = v;
                }
                if (Error >= start && Error <= start + end)
                    Rect(margin + (Error - start) * cell, y + height - 3, cell, 2, "FF6888");
                foreach (var peer in peers)
                    if (peer.Offset >= start && peer.Offset <= start + end)
                    {
                        int x = margin + (peer.Offset - start) * cell;
                        Rect(x, y + 2, 2, 23, peer.Colour);
                        Rect(x, y + 2, 7, 4, peer.Colour);
                    }
            }
            scrollbar.Height = Height - 12 - (lastColumn > 0 ? railWidth : 0);
            scrollbar.Sync(buffer.Lines.Length, rows, top);
            horizontal.Sync(buffer.LongestLine, columns, left);
            caret.Position = new(margin + (buffer.Column - left) * cell, 8 + (buffer.Row - top) * height);
            if (Suggesting) DrawOptions();
            caret.Alpha = HasFocus && buffer.Row >= top && buffer.Row < top + rows && buffer.Column >= left && buffer.Column <= left + columns ? 1 : 0;
            if (HasFocus)
                input.SetImeRectangle(caret.ScreenSpaceDrawQuad.AABBFloat);
        }
        void Point(Vector2 p, bool extend)
        {
            int r = top + (int)Math.Floor((p.Y - 6) / height);
            int c = left + (int)Math.Round((p.X - margin) / cell);
            buffer.Move(buffer.At(r, c), extend);
            Reveal();
        }
        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left)
                return true;
            int index = ChoiceAt(e.ScreenSpaceMousePosition);
            if (index >= 0)
            {
                dialog.Run(() => Accept(index));
                dialog.Focus(this);
                return true;
            }
            GetContainingFocusManager()?.ChangeFocus(this);
            Point(ToLocalSpace(e.ScreenSpaceMousePosition), e.ShiftPressed);
            dialog.Run(Locate);
            return true;
        }
        protected override bool OnClick(ClickEvent e)
        {
            // 框架在松开鼠标后按 Click 的接收者分配焦点。定位已在按下时完成，保留选区。
            if (e.Button != MouseButton.Left) return false;
            if (HasFocus) input.EnsureActivated(inputProperties);
            return true;
        }
        protected override bool OnDragStart(DragStartEvent e) => e.Button == MouseButton.Left;
        protected override void OnDrag(DragEvent e)
        {
            manualScrollUntil = Clock.CurrentTime + 1500;
            Point(ToLocalSpace(e.ScreenSpaceMousePosition), true);
        }
        protected override bool OnScroll(ScrollEvent e)
        {
            if (scrollbar.Held || horizontal.Held) return true;
            if (options != null && ChoiceAt(e.ScreenSpaceMousePosition) >= 0)
            {
                choice = Math.Clamp(choice - Math.Sign(e.ScrollDelta.Y), 0, options.Choices.Length - 1);
                DrawOptions();
                return true;
            }
            HideOptions();
            manualScrollUntil = Clock.CurrentTime + 1500;
            if (e.ShiftPressed || Math.Abs(e.ScrollDelta.X) > Math.Abs(e.ScrollDelta.Y))
            {
                float delta = e.ScrollDelta.X != 0 ? e.ScrollDelta.X : e.ScrollDelta.Y;
                left = Math.Clamp(left - Math.Sign(delta) * 3, 0, lastColumn);
            }
            else
                top = Math.Clamp(top - Math.Sign(e.ScrollDelta.Y) * 3, 0, Math.Max(0, buffer.Lines.Length - rows));
            Render();
            return true;
        }
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (dialog.ScriptPane && !HasFocus) return false;
            if (input.ImeActive)
                return true;
            if (dialog.ScriptPane && (e.Key is Key.F1 or Key.F2 or Key.F3 or Key.F4 or Key.F5 or Key.F6 or Key.F10 or Key.F11 ||
                e.ControlPressed && e.Key == Key.T))
                return false;
            dialog.Run(() =>
            {
                if (dialog.ScriptPane && e.ControlPressed && e.Key is Key.Enter or Key.KeypadEnter)
                {
                    HideOptions();
                    if (!e.Repeat) dialog.Shortcut?.Invoke(e);
                    return;
                }
                if (SuggestionKey(e)) return;
                if (e.Key == Key.F8)
                {
                    dialog.Shortcut?.Invoke(e);
                    return;
                }
                if (e.Key == Key.Escape)
                {
                    if (dialog.ScriptPane) GetContainingFocusManager()?.ChangeFocus(null);
                    else dialog.Close();
                    return;
                }
                if (e.ControlPressed)
                {
                    switch (e.Key)
                    {
                        case Key.A:
                            buffer.Move(0);
                            buffer.Move(buffer.Text.Length, true);
                            Reveal();
                            return;
                        case Key.C:
                        case Key.X:
                            if (buffer.End > buffer.Start)
                            {
                                clipboard.SetText(buffer.Selection);
                                if (e.Key == Key.X)
                                    Edit(() => buffer.Insert(""));
                            }
                            return;
                        case Key.V:
                            if (clipboard.GetText() is { Length: > 0 } paste)
                                Edit(() => buffer.Insert(paste));
                            return;
                        case Key.Home:
                        case Key.End:
                            break;
                        default:
                            dialog.Shortcut?.Invoke(e);
                            return;
                    }
                }
                int row = buffer.Row, col = buffer.Column;
                switch (e.Key)
                {
                    case Key.BackSpace:
                    case Key.Delete:
                        Edit(() => buffer.Delete(e.Key == Key.BackSpace), true);
                        return;
                    case Key.Enter:
                    case Key.KeypadEnter:
                        Edit(() => buffer.Insert("\n"));
                        return;
                    case Key.Tab:
                        Edit(() => buffer.Insert("\t"));
                        return;
                    case Key.Left:
                        buffer.Move(!e.ShiftPressed && buffer.End > buffer.Start ? buffer.Start : buffer.Caret - 1, e.ShiftPressed);
                        break;
                    case Key.Right:
                        buffer.Move(!e.ShiftPressed && buffer.End > buffer.Start ? buffer.End : buffer.Caret + 1, e.ShiftPressed);
                        break;
                    case Key.Up:
                    case Key.Down:
                    case Key.PageUp:
                    case Key.PageDown:
                        int delta = e.Key switch
                        {
                            Key.Up => -1,
                            Key.Down => 1,
                            Key.PageDown => rows,
                            _ => -rows
                        };
                        buffer.Move(buffer.At(row + delta, col), e.ShiftPressed);
                        break;
                    case Key.Home:
                        buffer.Move(e.ControlPressed ? 0 : buffer.At(row, 0), e.ShiftPressed);
                        break;
                    case Key.End:
                        buffer.Move(e.ControlPressed ? buffer.Text.Length : buffer.At(row, int.MaxValue), e.ShiftPressed);
                        break;
                    default:
                        return;
                }
                Reveal();
            });
            return true;
        }
    }
}
