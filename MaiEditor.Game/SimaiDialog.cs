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
    void ShowEditorAt(int position)
    {
        var editing = InRoom ? new Document(doc.Text) { Level = doc.Level } : doc;
        Chart? draftChart = null;
        Chart Displayed() => draftChart ?? chart;
        string TextBody() => editing.Get(editing.Key);
#if !ANDROID
        if (InRoom) Reserve(null);
#endif
        var d = Popup($"Simai    /    {levels[doc.Level]}    {level}", 1160, 864);
        var newline = doc.Text.Contains("\r\n") ? "\r\n" : "\n";
        // 文档的换行符可能是 CRLF，文本控件和语法器统一使用 LF 坐标。
        static int Offset(string source, int index)
        {
            var prefix = source.AsSpan(0, Math.Clamp(index, 0, source.Length));
            return prefix.Length - prefix.Count('\r');
        }
        var buffer = new SimaiBuffer(body, Offset(body, position));
        var view = new CodeView(buffer, d) { Position = new(30, 159) };
        d.Card.Add(view);
        d.InitialFocus = view;
        var summary = d.Caption("", 30, 812, 17, muted);
        summary.MaxWidth = 650;
        ((SpriteText)summary).Truncate = true;
        d.Status.Y = 750;
        d.Status.MaxWidth = 1090;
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
        void Refresh()
        {
            var err = pendingChanges || view.Suggesting || errors.Count == 0 ? null : errors[currentError];
            string state = pendingChanges ? "正在检查" : roomDraft ? "本地草稿" : doc.Dirty ? "未保存" : "已保存";
            summary.Text = $"行 {buffer.Row + 1}    列 {buffer.Column + 1}      /      {Displayed().Notes.Count} 物件      ·      {state}";
            d.Status.Text = err == null ? "" : $"{currentError + 1} / {errors.Count}    {err.Message}";
            view.Error = err?.Position ?? -1;
        }

        // 后台只解析不可变的文本快照。窗口线程是唯一能修改文档、撤销栈和当前谱面的地方。
        Func<(string Source, Chart Parsed)> Snapshot()
        {
            string source = editing.Text, key = editing.Key, draft = buffer.Text;
            int difficulty = editing.Level;
            return () =>
            {
                var value = draft.TrimEnd().ReplaceLineEndings(newline);
                var next = Document.Set(source, key, value);
                return (next, new Document(next) { Level = difficulty }.Read());
            };
        }
        void Flush()
        {
            if (!pendingChanges) return;
            var (next, parsed) = checking == revision && worker != null ? worker.GetAwaiter().GetResult() : Snapshot()();
            worker = null;
            pendingChanges = false;
            editing.Change(next);
            draftChart = parsed;
            if (!roomDraft)
            {
                if (parsed.Errors.Count == 0)
                    ReloadChart(parsed);
                else
                {
                    // 语法暂时不完整时保留上一个可预览的圆盘，错误和原文照常更新。
                    body = Body;
                    chart.Errors.Clear();
                    chart.Errors.AddRange(parsed.Errors);
                    saveAt = Clock.CurrentTime + 1000;
                }
            }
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
            pendingChanges = true;
            int version = ++revision;
            if (buffer.Text.Length <= 32768) Flush();
            else Scheduler.AddDelayed(() => CheckLater(version), 180);
        }
        void UndoText(bool redo)
        {
            Flush();
            editing.Undo(redo);
            draftChart = editing.Read();
            if (!roomDraft) ReloadChart(draftChart);
            string text = TextBody();
            buffer.Restore(text);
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
            if (roomDraft)
            {
                if (Displayed().Errors.Count > 0) throw new FormatException("请先修复草稿中的语法错误");
                if (roomClient?.HasLease(reservation) != true) throw new InvalidOperationException("尚未获得难度独占，请等待或复制草稿");
                var value = buffer.Text.TrimEnd().ReplaceLineEndings(newline);
                if (value != body) SendRoom(MaiEditor.Collaboration.EditKind.Level, text: value, draft: value);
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
                dialogs.Peek().Closed = Refresh;
        }
        view.Changed = Changed;
        view.Status = Refresh;
        view.Locate = () =>
        {
            Flush();
            if (Displayed().Errors.Count > 0)
                return;
            int raw = buffer.Caret + (newline.Length - 1) * buffer.Row;
            var map = Displayed();
            // 叠加流可以比后面的正文更晚播放。按原文偏移定位，不能用播放顺序找最近的物件。
            var note = map.Notes.Where(n => n.Position <= raw).MaxBy(n => n.Position);
            var token = map.Alpha?.Tokens.Where(t => t.Position <= raw).MaxBy(t => t.Position);
            if (token != null && (note == null || note.Position < token.Position))
            {
                if (!InRoom)
                {
                    if (page == 1 && !IncludesStream(token.Stream)) ChooseStream(token.Stream);
                    selected.Clear();
                }
                Seek(token.Time);
                return;
            }
            if (note == null) return;
            if (!InRoom)
            {
                if (page == 1 && !IncludesStream(note.Stream)) ChooseStream(note.Stream);
                selected.Clear();
                selected.Add(note);
            }
            Seek(note.Time);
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
        query = d.Field("", 30, 93, 280, Find, "查找    Ctrl + F");
        replacement = d.Field("", 322, 93, 280, Find, "替换为");
        d.Button("查找下一个", 614, 93, 147, 44, Find);
        d.Button("全部替换", 773, 93, 131, 44, Replace);
        d.Button("撤销", 916, 93, 100, 44, () => { UndoText(false); d.Focus(view); });
        d.Button("重做", 1028, 93, 102, 44, () => { UndoText(true); d.Focus(view); });
        d.Button(InRoom ? "提交   Ctrl S" : "保存   Ctrl S", 826, 790, 145, 46, () => SaveText(false), InRoom);
        d.Button(InRoom ? "取消" : "完成", 984, 790, 146, 46, d.Close, !InRoom);
        var caption = d.Caption(InRoom ? "正在申请难度独占" : "Alpha 补全    Ctrl + 空格      ·      定位错误    F8", 770, 36, 16);
#if !ANDROID
        if (InRoom)
        {
            d.Button("复制草稿", 665, 790, 145, 46, () => { roomClipboard.SetText(buffer.Text); d.Status.Text = "草稿已复制"; });
            d.RefreshPanel = () => caption.Text = roomClient?.HasLease(reservation) == true
                ? "已独占本难度    ·    提交后同步" : "未取得独占    ·    仅本地草稿";
            d.Closed = () =>
            {
                if (reservation != default && (pendingChanges || editing.Dirty)) backupDraft = buffer.Text;
                ReleaseReservation();
            };
        }
#endif
        if (!roomDraft) d.Closed += Flush;
        d.Shortcut = e =>
        {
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
        const int rows = 20, columns = 98, cell = 10, height = 28, margin = 70;
        static readonly TextInputProperties inputProperties = new(TextInputType.Text, true, false);
        readonly EditorDialog dialog;
        readonly SimaiBuffer buffer;
        [Resolved] private TextInputSource input { get; set; } = null!;
        [Resolved] private Clipboard clipboard { get; set; } = null!;
        readonly Container content = new() { RelativeSizeAxes = Axes.Both };
        readonly Fill caret = new() { Size = new(2, 23), Colour = Col(cyan) };
        int top, left;
        public int Error = -1;
        public Action Changed = null!, Status = null!, Locate = null!;
        public override bool AcceptsFocus => true;
        public CodeView(SimaiBuffer text, EditorDialog owner)
        {
            buffer = text;
            dialog = owner;
            Size = new(1100, rows * height + 12);
            Masking = true;
            CornerRadius = 7;
            Children = [
                new Fill{RelativeSizeAxes=Axes.Both,Colour=Col("131A18")},
                new Fill{RelativeSizeAxes=Axes.Y,Width=58,Colour=Col("19221F")},
                content, caret, suggestions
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
        void Edit(Action action, bool offer = false)
        {
            action();
            Changed();
            Reveal(offer);
        }
        public void Reveal(bool offer = false)
        {
            HideOptions();
            top = Math.Clamp(top, Math.Max(0, buffer.Row - rows + 1), buffer.Row);
            left = Math.Clamp(left, Math.Max(0, buffer.Column - columns + 1), buffer.Column);
            if (offer) Suggest(false);
            Status();
            Render();
        }
        public void Redraw() => Render();
        void Render()
        {
            content.Clear();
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
                    Rect(0, y, 1090, height, cyan, .075f);
                TextRun((row + 1).ToString(), 48, y, row == buffer.Row ? cyan : muted, true);
                if (left > line.Length)
                    continue;
                int end = Math.Min(columns, line.Length - left);
                int a = Math.Max(0, buffer.Start - start), b = Math.Min(end + 1, buffer.End - start);
                Rect(margin + a * cell, y, (b - a) * cell, height, cyan, .28f);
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
            float bar = rows * height;
            if (buffer.Lines.Length > rows)
            {
                float thumb = Math.Max(20, bar * rows / buffer.Lines.Length);
                Rect(1090, 6 + (bar - thumb) * top / (buffer.Lines.Length - rows), 5, thumb, muted, .65f);
            }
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
        protected override void OnDrag(DragEvent e) => Point(ToLocalSpace(e.ScreenSpaceMousePosition), true);
        protected override bool OnScroll(ScrollEvent e)
        {
            if (options != null && ChoiceAt(e.ScreenSpaceMousePosition) >= 0)
            {
                choice = Math.Clamp(choice - Math.Sign(e.ScrollDelta.Y), 0, options.Choices.Length - 1);
                DrawOptions();
                return true;
            }
            HideOptions();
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
            if (input.ImeActive)
                return true;
            dialog.Run(() =>
            {
                if (SuggestionKey(e)) return;
                if (e.Key == Key.F8)
                {
                    dialog.Shortcut?.Invoke(e);
                    return;
                }
                if (e.Key == Key.Escape)
                {
                    dialog.Close();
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
