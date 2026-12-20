using System.Text.RegularExpressions;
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
        int Offset(int index) => TextBody()[..Math.Clamp(index, 0, TextBody().Length)].Replace("\r", "").Length;
        var buffer = new SimaiBuffer(body, Offset(position));
        var view = new CodeView(buffer, d) { Position = new(30, 159) };
        d.Card.Add(view);
        d.InitialFocus = view;
        var summary = d.Caption("", 30, 812, 17, muted);
        summary.MaxWidth = 650;
        ((SpriteText)summary).Truncate = true;
        d.Status.Y = 750;
        d.Status.Colour = Col(gold);
        void Refresh()
        {
            var err = Displayed().Errors.FirstOrDefault();
            summary.Text = $"行 {buffer.Row + 1}    列 {buffer.Column + 1}      /      {Displayed().Notes.Count} 物件      ·      " + (InRoom ? "本地草稿" : doc.Dirty ? "未保存" : "已保存");
            d.Status.Text = err?.Message ?? "";
            view.Error = err == null ? -1 : Offset(err.Position);
        }
        void Changed()
        {
            // 字段间的换行由文档保留，避免输入时重复追加分隔空白。
            var value = buffer.Text.TrimEnd().ReplaceLineEndings(newline);
            editing.Set(editing.Key, value);
            var parsed = editing.Read();
            if (InRoom)
                draftChart = parsed;
            else if (parsed.Errors.Count == 0)
                Reload();
            else
            {
                body = Body;
                chart.Errors.Clear();
                chart.Errors.AddRange(parsed.Errors);
                saveAt = Clock.CurrentTime + 1000;
            }
            Refresh();
        }
        void UndoText(bool redo)
        {
            editing.Undo(redo);
            if (InRoom) draftChart = editing.Read();
            else Reload();
            buffer.Reset(TextBody(), buffer.Caret);
            view.Reveal();
        }
        void SaveText(bool copy)
        {
#if !ANDROID
            if (InRoom)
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
        var caption = d.Caption(InRoom ? "正在申请难度独占" : "实时同步    ·    Esc 返回编辑器", 801, 36, 16);
#if !ANDROID
        if (InRoom)
        {
            d.Button("复制草稿", 665, 790, 145, 46, () => { roomClipboard.SetText(buffer.Text); d.Status.Text = "草稿已复制"; });
            d.RefreshPanel = () => caption.Text = roomClient?.HasLease(reservation) == true
                ? "已独占本难度    ·    提交后同步" : "未取得独占    ·    仅本地草稿";
            d.Closed = () =>
            {
                if (reservation != default && editing.Dirty) backupDraft = buffer.Text;
                ReleaseReservation();
            };
        }
#endif
        d.Shortcut = e =>
        {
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
        readonly EditorDialog dialog;
        readonly SimaiBuffer buffer;
        [Resolved] private TextInputSource input { get; set; } = null!;
        [Resolved] private Clipboard clipboard { get; set; } = null!;
        readonly Container content = new() { RelativeSizeAxes = Axes.Both };
        readonly Fill caret = new() { Size = new(2, 23), Colour = Col(cyan) };
        static readonly Regex syntax = new(@"\|\|[^\n]*|\([^)]+\)|\{[^}]+\}|\[[^\]]+\]|[bxm$!?@]+|[A-E]\d?");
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
                content,caret
            ];
        }
        protected override void OnFocus(FocusEvent e)
        {
            base.OnFocus(e);
            input.OnTextInput += Type;
            input.OnImeResult += Type;
            input.Activate(new TextInputProperties(TextInputType.Text, true, false), caret.ScreenSpaceDrawQuad.AABBFloat);
            Render();
        }
        protected override void OnFocusLost(FocusLostEvent e)
        {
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
            Scheduler.Add(() => { if (HasFocus) dialog.Run(() => Edit(() => buffer.Insert(value))); });
        }
        void Edit(Action action)
        {
            action();
            Changed();
            Reveal();
        }
        public void Reveal()
        {
            top = Math.Clamp(top, Math.Max(0, buffer.Row - rows + 1), buffer.Row);
            left = Math.Clamp(left, Math.Max(0, buffer.Column - columns + 1), buffer.Column);
            Status();
            Render();
        }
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
                int cursor = 0;
                foreach (Match match in syntax.Matches(line))
                {
                    if (match.Index >= left + end)
                        break;
                    Run(cursor, match.Index, bright);
                    cursor = match.Index + match.Length;
                    Run(match.Index, cursor, match.Value[0] switch
                    {
                        '|' => muted,
                        '(' or '{' => "81CEFF",
                        '[' => cyan,
                        _ => gold
                    });
                }
                Run(cursor, line.Length, bright);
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
            GetContainingFocusManager()?.ChangeFocus(this);
            Point(ToLocalSpace(e.ScreenSpaceMousePosition), e.ShiftPressed);
            dialog.Run(Locate);
            return true;
        }
        protected override bool OnDragStart(DragStartEvent e) => e.Button == MouseButton.Left;
        protected override void OnDrag(DragEvent e) => Point(ToLocalSpace(e.ScreenSpaceMousePosition), true);
        protected override bool OnScroll(ScrollEvent e)
        {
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
                        Edit(() => buffer.Delete(e.Key == Key.BackSpace));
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
