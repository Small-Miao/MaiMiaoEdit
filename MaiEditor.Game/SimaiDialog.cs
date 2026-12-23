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

    void SyncSimaiPage()
    {
        bool visible = page == simaiPage && !full && welcome == null;
        if (modal) return;
        // 协作时其他难度的提交也会更换 Document，不能因此关闭本地正文草稿。
        bool same = scriptLevel == doc.Level && scriptRoom == InRoom && SameScriptRevision &&
            (scriptDoc == doc && scriptSnapshot == doc.Text || InRoom && scriptDoc?.Get(doc.Key) == body);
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
            OpenProjectScript();
            int at = focus?.Position ?? chart.Notes.LastOrDefault(n => n.Time <= Time)?.Position ?? 0;
            scriptCaret = projectScript?.FromReference(at) ?? at;
            scriptDraft = null;
        }
        scriptDoc = doc;
        scriptLevel = doc.Level;
        scriptSnapshot = doc.Text;
        scriptRoom = InRoom;
        int? repair = repairOffset.HasValue && projectScript != null
            ? projectScript.FromReference(repairOffset.Value) : repairOffset;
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
        if (!IsProjectScript)
        {
            pane.Caption("Simai", 21, 30, 24, violet, true);
            pane.Caption(levels[doc.Level] + "    " + level, 111, 31, 16, colours[doc.Level], true).MaxWidth = scriptWidth - 505;
        }
        stage.Add(pane);
        pane.Show();
        return simaiPane = pane;
    }

    void ShowEditorAt(int position, bool side = false, bool selectError = false)
    {
        if (!side && OpenProjectEditorAt(position)) return;
        if (!side && InRoom && simaiPane != null)
        {
            simaiPane.Focus(simaiPane.InitialFocus);
            return;
        }
        var editing = InRoom ? new Document(doc.Text) { Level = doc.Level } : doc;
        Chart? draftChart = null;
        Chart Displayed() => draftChart ?? chart;
        bool project = side && IsProjectScript;
        bool readOnly = project && StandardPreview;
        string TextBody() => project && projectScript != null ? projectScript!.Text : editing.Get(editing.Key);
#if !ANDROID
        if (InRoom) Reserve(null);
#endif
        var d = side ? OpenScriptPane() : Popup($"Simai    /    {levels[doc.Level]}    {level}", 1160, 864);
        var newline = (project ? TextBody() : doc.Text).Contains("\r\n") ? "\r\n" : "\n";
        // 文档的换行符可能是 CRLF，文本控件和语法器统一使用 LF 坐标。
        static int Offset(string source, int index)
        {
            var prefix = source.AsSpan(0, Math.Clamp(index, 0, source.Length));
            return prefix.Length - prefix.Count('\r');
        }
        string initial = side && scriptDraft != null ? scriptDraft.ReplaceLineEndings(newline) : TextBody();
        var buffer = new SimaiBuffer(initial, Offset(initial, position));
        void SelectProblem(int raw)
        {
            int start = Offset(project ? buffer.Text.ReplaceLineEndings(newline) : TextBody(), raw);
            buffer.Move(start);
            if (start < buffer.Text.Length) buffer.Move(start + (char.IsSurrogatePair(buffer.Text, start) ? 2 : 1), true);
        }
        if (selectError) SelectProblem(position);
        string accepted = buffer.Text;
        bool rejectedField = false;
        int x = side ? 16 : 30;
        var view = new CodeView(buffer, d, side ? scriptWidth - 32 : 1100, side ? workHeight - 216 : 572)
        { Position = new(x, side ? 129 : 159), ReadOnly = readOnly, Plus = project };
        d.Card.Add(view);
        d.InitialFocus = view;
        var summary = d.Caption("", x, side ? workHeight - 25 : 812, side ? 15 : 17, muted);
        summary.MaxWidth = side ? scriptWidth - 194 : 650;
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
        IndexErrors(initial);
        int revision = 0, checking = 0;
        bool pendingChanges = false;
        Task<(string Source, Chart Parsed, AlphaBuild? Build)>? worker = null;
        var roomDraft = InRoom;
        StudioButton? inlineSave = null;
        void Refresh()
        {
            var err = pendingChanges || view.Suggesting || errors.Count == 0 ? null : errors[currentError];
            if (inlineSave != null)
            {
                bool active = roomDraft || pendingChanges || doc.Dirty;
                inlineSave.BackgroundColour = Col(active ? cyan : EditorTheme.Button);
                inlineSave.Set(roomDraft ? "提交" : "保存", 16, 90, active);
            }
            string state = pendingChanges ? "正在检查" : roomDraft ? "本地草稿" : doc.Dirty ? "未保存" : "已保存";
            summary.Text = $"行 {buffer.Row + 1}    列 {buffer.Column + 1}      /      {Displayed().Notes.Count} 物件      ·      {state}";
            d.Status.Text = err == null ? side ? "Ctrl + 空格 补全    ·    点击正文定位    ·    Ctrl + Enter 试听" : "" :
                $"{currentError + 1} / {errors.Count}    {err.Message}" + (side ? "    ·    预览上一有效版本" : "");
            if (project && err == null && !pendingChanges)
                d.Status.Text = projectScript!.Summary + (readOnly ? "    ·    只读" : "    ·    Ctrl + 空格 补全");
            if (rejectedField) d.Status.Text = "这里只能编辑当前难度正文，完整谱面请使用「打开项目」";
            view.Error = err?.Position ?? -1;
        }

        // 后台只解析不可变的文本快照。窗口线程是唯一能修改文档、撤销栈和当前谱面的地方。
        Func<(string Source, Chart Parsed, AlphaBuild? Build)> Snapshot()
        {
            string source = editing.Text, key = editing.Key, draft = buffer.Text;
            int difficulty = editing.Level;
            if (project)
            {
                var previous = editing.ProjectLevel!;
                var presets = editing.Project!.Presets;
                double first = (double)editing.FirstMilliseconds(editing.Level);
                return () => ExpandDraft(draft.ReplaceLineEndings(newline),first,previous,presets);
            }
            return () =>
            {
                var value = draft.TrimEnd().ReplaceLineEndings(newline);
                var next = Document.Set(source, key, value);
                return (next, new Document(next) { Level = difficulty }.Read(), null);
            };
        }
        void Flush()
        {
            if (!pendingChanges) return;
            if (side && !roomDraft && (editing.Text != scriptSnapshot || editing != doc || editing.Level != scriptLevel || !SameScriptRevision))
            {
                pendingChanges = false;
                worker = null;
                return;
            }
            var (next, parsed, build) = checking == revision && worker != null ? worker.GetAwaiter().GetResult() : Snapshot()();
            worker = null;
            pendingChanges = false;
            draftChart = parsed;
            if (project) ApplyProjectDraft(parsed,build);
            else
            {
                editing.Change(next);
                if (side && !roomDraft) scriptSnapshot = next;
                if (!roomDraft) ApplyScriptSnapshot(parsed);
            }
            IndexErrors(project ? next : TextBody());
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
            if (editing.EditingLocked) { buffer.Restore(accepted); return; }
            rejectedField = side && Document.ContainsField(buffer.Text);
            if (rejectedField)
            {
                buffer.Restore(accepted);
                return;
            }
            accepted = buffer.Text;
            pendingChanges = true;
            int version = ++revision;
            if (!project && buffer.Text.Length <= 32768) Flush();
            else Scheduler.AddDelayed(() => CheckLater(version), 180);
        }
        void UndoText(bool redo)
        {
            Flush();
            if (readOnly) return;
            if (!project || !ProjectDraftError) editing.Undo(redo);
            if (project)
            {
                OpenProjectScript();
                if (!IsProjectScript) scriptDoc = null;
            }
            if (side && !roomDraft) scriptSnapshot = editing.Text;
            draftChart = project ? editing.Reference?.Chart ?? editing.Read() : editing.Read();
            if (!roomDraft) ApplyScriptSnapshot(draftChart);
            string text = TextBody();
            buffer.Restore(text);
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
            if (Displayed().Errors.FirstOrDefault() is { } issue)
            {
                ShowSyntaxProblem(new ChartSyntaxException(editing.Level, project ? buffer.Text.ReplaceLineEndings(newline) : TextBody(), issue.Position, issue.Message), () =>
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
                if (roomClient?.HasLease(reservation) != true) throw new InvalidOperationException("尚未获得难度独占，请等待或复制草稿");
                var value = buffer.Text.TrimEnd().ReplaceLineEndings(newline);
                if (value != body) SendRoom(MaiEditor.Collaboration.EditKind.Level, text: value, draft: value);
                if (side) page = lastVmPage;
                d.Close();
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
        view.Locate = () =>
        {
            Flush();
            if (Displayed().Errors.Count > 0)
                return;
            if (project) { LocateProjectScript(buffer.Caret); return; }
            int row = buffer.Row;
            int raw = side && !roomDraft && row < offsets.Length ? offsets[row] + buffer.Column
                : buffer.Caret + (newline.Length - 1) * row;
            var locator = side && !roomDraft ? scriptPlayhead : new SimaiPlayhead(Displayed());
            if (locator.Locate(raw) is not { } target) return;
            if (!InRoom)
            {
                if (page == 1 && !IncludesStream(target.Stream)) ChooseStream(target.Stream);
                selected.Clear();
                if (target.Note != null) selected.Add(target.Note);
            }
            Seek(target.Time);
        };
        DialogField query = null!, replacement = null!;
        void Find()
        {
            if (buffer.Find(query.Text))
            {
                view.Reveal();
                d.Focus(view);
            }
            else
                d.Status.Text = "未找到匹配项";
        }
        void Replace()
        {
            if (readOnly) return;
            int count = buffer.ReplaceAll(query.Text, replacement.Text);
            if (count > 0)
            {
                Changed();
                view.Reveal();
            }
            if (Displayed().Errors.Count == 0)
                d.Status.Text = count == 0 ? "未找到匹配项" : $"已替换 {count} 处";
            d.Focus(view);
        }
        if (side)
        {
            void SwitchText(bool preview)
            {
                if (preview == readOnly) { d.Focus(view); return; }
                Flush();
                if (!CheckProjectDraft()) { LocateError(false); return; }
                SwitchProjectScript(buffer.Caret,preview,next =>
                {
                    d.Close();
                    scriptCaret = next;
                    scriptDraft = null;
                });
            }
            if (project)
            {
                d.Button("Alpha+ 编辑",x,12,118,37,() => SwitchText(false),!readOnly);
                d.Button("标准 Simai 预览",x+124,12,151,37,() => SwitchText(true),readOnly);
            }
            int fieldWidth = readOnly ? scriptWidth-160 : (scriptWidth - 298) / 2;
            query = d.Field("", x, 73, fieldWidth, Find, "查找    Ctrl + F");
            query.Cancel = () => d.Focus(view);
            d.Button("查找下一个", scriptWidth - (readOnly ? 135 : 262), 73, 119, 44, Find);
            if (!readOnly)
            {
                replacement = d.Field("", x + fieldWidth + 8, 73, fieldWidth, Find, "替换为");
                replacement.Cancel = query.Cancel;
                d.Button("全部替换", scriptWidth - 135, 73, 119, 44, Replace);
                d.Button("撤销", scriptWidth - 377, 12, 74, 37, () => { UndoText(false); d.Focus(view); });
                d.Button("重做", scriptWidth - 295, 12, 74, 37, () => { UndoText(true); d.Focus(view); });
                d.Button("定位  F8", scriptWidth - 213, 12, 99, 37, () => LocateError(false));
            }
            else d.Caption("只读    ·    点击反查图层", scriptWidth-312,31,16,cyan,true);
            inlineSave = d.Button(InRoom ? "提交" : "保存", scriptWidth - 106, 12, 90, 37, () => SaveText(false), InRoom || doc.Dirty);
            d.Button("从光标试听", scriptWidth - 154, workHeight - 55, 138, 40, PlayHere);
            scriptFlush = Flush;
            d.Closed += () =>
            {
                scriptCaret = buffer.Caret + (newline.Length - 1) * buffer.Row;
                scriptDraft = project && !pendingChanges && !ProjectDraftError ? null : buffer.Text;
                scriptFlush = null;
                simaiPane = null;
            };
        }
        else
        {
            query = d.Field("", 30, 93, 280, Find, "查找    Ctrl + F");
            replacement = d.Field("", 322, 93, 280, Find, "替换为");
            d.Button("查找下一个", 614, 93, 147, 44, Find);
            d.Button("全部替换", 773, 93, 131, 44, Replace);
            d.Button("撤销", 916, 93, 100, 44, () => { UndoText(false); d.Focus(view); });
            d.Button("重做", 1028, 93, 102, 44, () => { UndoText(true); d.Focus(view); });
            d.Button(InRoom ? "提交   Ctrl S" : "保存   Ctrl S", 826, 790, 145, 46, () => SaveText(false), InRoom);
            d.Button(InRoom ? "取消" : "完成", 984, 790, 146, 46, d.Close, !InRoom);
        }
        void PlayHere()
        {
            if (Playing) { Toggle(); return; }
            view.Locate();
            if (Displayed().Errors.Count == 0) Toggle();
            else LocateError(false);
        }
        var caption = side ? summary : d.Caption(InRoom ? "正在申请难度独占" : "Alpha 补全    Ctrl + 空格      ·      定位错误    F8", 770, 36, 16);
#if !ANDROID
        if (InRoom)
        {
            if (!side) d.Button("复制草稿", 665, 790, 145, 46, () => { roomClipboard.SetText(buffer.Text); d.Status.Text = "草稿已复制"; });
            d.RefreshPanel = () => caption.Text = roomClient?.HasLease(reservation) == true
                ? "已独占本难度    ·    提交后同步" : "未取得独占    ·    仅本地草稿";
            d.Closed += () =>
            {
                if (reservation != default && (pendingChanges || editing.Dirty)) backupDraft = buffer.Text;
                ReleaseReservation();
            };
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
                    d.Focus(query);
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
            d.RefreshPanel += () => view.SetPlayhead(pendingChanges || roomDraft && editing.Dirty
                ? default : ScriptHighlight());
            if (roomDraft && initial.TrimEnd() != body || project && !readOnly && initial != TextBody()) Changed();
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
        readonly int rows, columns;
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
        readonly RowScrollbar scrollbar;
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
            rows = Math.Max(4, (available - 12) / height);
            columns = width == 1100 ? 98 : Math.Max(20, (width - margin - 20) / cell);
            Size = new(width, rows * height + 12);
            Masking = true;
            CornerRadius = 7;
            scrollbar = new RowScrollbar(width - railWidth, 6, rows * height,
                first => { top = first; Render(); },
                held =>
                {
                    HideOptions();
                    manualScrollUntil = Clock.CurrentTime + 1500;
                    if (!held) dialog.Focus(this);
                });
            Children = [
                new Fill{RelativeSizeAxes=Axes.Both,Colour=Col(EditorTheme.Input)},
                new Fill{RelativeSizeAxes=Axes.Y,Width=58,Colour=Col(ink)},
                playRow, playCell, content, playBar, playLine, caret, suggestions, scrollbar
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
            HideOptions();
            input.OnTextInput -= Type;
            input.OnImeResult -= Type;
            input.Deactivate();
            caret.Alpha = 0;
            base.OnFocusLost(e);
        }
        void Type(string value)
        {
            if (string.IsNullOrEmpty(value) || value.All(char.IsControl))
                return;
            Scheduler.Add(() => { if (HasFocus) dialog.Run(() => Edit(() => buffer.Insert(value), true)); });
        }
        public bool ReadOnly { get; init; }
        public bool Plus { get; init; }
        void Edit(Action action, bool offer = false)
        {
            if (ReadOnly) return;
            action();
            Changed();
            Reveal(offer);
        }
        public void Reveal(bool offer = false)
        {
            HideOptions();
            top = Math.Clamp(top, Math.Max(0, buffer.Row - rows + 1), Math.Min(buffer.Row, Math.Max(0, buffer.Lines.Length - rows)));
            left = Math.Clamp(left, Math.Max(0, buffer.Column - columns + 1), buffer.Column);
            if (offer) Suggest(false);
            Status();
            Render();
        }
        public void SetPlayhead(SimaiHighlight next)
        {
            if (next == playhead) return;
            playhead = next;
            if (next.Length > 0 && !scrollbar.Held && !Suggesting && IsLoaded && !input.ImeActive && Clock.CurrentTime >= manualScrollUntil)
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
        void Render()
        {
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
            }
            scrollbar.Sync(buffer.Lines.Length, rows, top);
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
            if (scrollbar.Held) return true;
            if (options != null && ChoiceAt(e.ScreenSpaceMousePosition) >= 0)
            {
                choice = Math.Clamp(choice - Math.Sign(e.ScrollDelta.Y), 0, options.Choices.Length - 1);
                DrawOptions();
                return true;
            }
            HideOptions();
            manualScrollUntil = Clock.CurrentTime + 1500;
            int delta = -Math.Sign(e.ScrollDelta.Y) * 3;
            if (e.ShiftPressed)
                left = Math.Clamp(left + delta, 0, Math.Max(0, buffer.Lines.Max(x => x.Length) - columns));
            else
                top = Math.Clamp(top + delta, 0, Math.Max(0, buffer.Lines.Length - rows));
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
