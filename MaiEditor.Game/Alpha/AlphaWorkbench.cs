using MajdataCore;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Sprites;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    AlphaWorkbench? alphaDesk;

    void ShowAlpha(AlphaToken? token = null, Note? note = null, double? at = null, int category = -1, string? effect = null, bool inDesign = false)
    {
        if (alphaDesk != null || modal || session != null || pending.Active) return;
        if (chart.Errors.Count > 0) { ShowEditorAt(chart.Errors[0].Position); return; }
        if (token != null && AlphaClip.IsDesignEvent(token) && !inDesign)
        {
            OpenDesignEvent(token);
            return;
        }
        if (page == 3 && designShelf != null && token == null && note == null && category is >= 1 and <= 4 or 6)
        {
            designShelf.AddEffect(category, effect, at);
            return;
        }
        if (Playing) Toggle();
        ClosePopup();
        ResetPicks();
        if (ObjectDrag) ClearObjectDrag();
        if (note != null) page = 1;
        if (token != null && !inDesign)
        {
            page = 2;
            eventsTab = true;
            eventPosition = token.Position;
        }
        compact = false;
        tool = 0;
        bool swap = extensionShelf != null || designShelf != null && page == 3;
        CloseExtensions(swap);
        CloseDesign(swap);
        var panel = new AlphaWorkbench(this, swap: swap);
        alphaDesk = panel;
        panel.Open(token, note, at ?? token?.Time ?? note?.Time ?? Snap(Time), category, effect);
    }

    void UseChart(Chart view)
    {
        shapes.Clear();
        RefreshPreview(view);
        PrepareStream();
    }

    // 双侧工具只维护预览草稿。点击应用时才写入 Document 和撤销栈。
    sealed partial class AlphaWorkbench
    {
        readonly Studio app;
        readonly EditorDialog dialog;
        string SidebarColour => dialog.Docked ? EditorTheme.Base : EditorTheme.Elevated;
        Chart original;
        string source;
        double first;
        readonly Note[] selection;
        readonly Container left = new(), right = new();
        readonly record struct Snapshot(string Raw, int Index, double Time, int Stream, string? Body);
        readonly List<Snapshot> undo = [], redo = [];
        AlphaToken? token;
        Note? note;
        bool isNote, discarded;
        string title = "", raw = "", hint = "";
        string? preview;
        int stream, current, page, group, offset, variant;
        string[] examples = [];
        double time;
        string search = "";
        bool browsing;
        public string Raw => raw;
        public int Stream => stream;
        public double At => time;
        public bool CanApply => preview != null;
        public bool Picking => isNote && raw.Length > 0;
        public int Current => current;
        public bool Browsing => browsing;

        bool swapDrawers;
        public AlphaWorkbench(Studio studio, bool shelf = false, bool swap = false)
        {
            app = studio;
            original = studio.chart;
            source = studio.body;
            first = (double)studio.doc.FirstMilliseconds(studio.doc.Level);
            selection = studio.selected.ToArray();
            swapDrawers = swap;
            dialog = new EditorDialog(studio, null, studio.W, studio.H) { Docked = shelf };
            if (shelf) dialog.Depth = -4;
            else
            {
                studio.drag = "";
                studio.fastMetronome = false;
                studio.selected.Clear();
                studio.dialogs.Push(dialog);
            }
            dialog.Dim.Alpha = 0;
            dialog.Drawers = Animate;
            right.Anchor = right.Origin = Anchor.TopRight;
            var root = dialog.Card;
            root.CornerRadius = 0;
            root.Anchor = root.Origin = Anchor.TopLeft;
            root.Add(left);
            root.Add(right);
            root.ChangeChildDepth(dialog.Status, -1);
            dialog.Status.MaxWidth = 322;
            dialog.Submit = () => { if (!Scrubbing) Apply(); };
            dialog.Shortcut = Shortcut;
            dialog.Closed = End;
            dialog.Point = Click;
            if (!shelf)
            {
                dialog.Motion = p =>
                {
                    if (dragPoint != null) MovePoint(p);
                    else app.MoveDesign(p);
                };
                dialog.Release = p =>
                {
                    if (dragPoint != null) EndPoint(p);
                    else { app.MoveDesign(p); app.EndDesignDrag(); }
                };
                dialog.Back = () =>
                {
                    if (Scrubbing) FinishScrub(true);
                    else if (dragPoint != null) CancelPoint();
                    else if (app.designDrag != null) app.EndDesignDrag(true);
                    else dialog.Close();
                };
            }
            dialog.Scroll = Scroll;
            Layout();
            studio.stage.Add(dialog);
            dialog.Show();
        }

        void Animate(bool opening)
        {
            if (dialog.Docked || swapDrawers || !opening && app.page == 3)
            {
                dialog.Alpha = opening ? 1 : 0;
                swapDrawers = false;
                return;
            }
            if (opening)
            {
                dialog.FadeInFromZero(155, Easing.OutQuint);
                left.MoveToX(-240).MoveToX(0, 340, Easing.OutQuint);
                right.MoveToX(360).MoveToX(0, 340, Easing.OutQuint);
            }
            else
            {
                left.MoveToX(-240, 210, Easing.InCubic);
                right.MoveToX(360, 210, Easing.InCubic);
                dialog.FadeOut(210, Easing.InCubic);
            }
        }

        public void Layout()
        {
            if (!Scrubbing && (sliderPending != null && app.Clock.CurrentTime >= nextSlide || (sliderPending != null || changing) && bar?.IsDragged != true)) FlushBar();
            dialog.Card.Size = new(app.W, app.H);
            if (dialog.Docked)
            {
                left.X = app.DrawerOffset(0);
                right.X = app.DrawerOffset(app.W - 360);
            }
            left.Y = right.Y = NoteTracks.Bottom;
            left.Size = new(240, app.workHeight);
            right.Size = new(360, app.workHeight);
            dialog.Status.Position = new(app.W - 342 + right.X, NoteTracks.Bottom + 648);
        }

        public void Open(AlphaToken? selected, Note? hit, double when, int category = -1, string? effect = null)
        {
            time = when;
            token = selected;
            note = hit;
            stream = token?.Name == "叠加流" ? 0 : token?.Stream ?? note?.Stream ?? 0;
            if (token != null)
            {
                int peers = original.Alpha!.Tokens.Count(t => AlphaClip.IsMarker(t) && Math.Abs(t.Time - token.Time) < .001);
                browsing = app.page == 2;
                if (!browsing) group = items.FirstOrDefault(x => x.Name == token.Name)?.Group ?? 1;
                indexOfToken = original.Alpha.Tokens.Where(AlphaClip.IsMarker).OrderBy(t => t.Time).TakeWhile(t => t != token).Count();
                if (browsing) offset = Math.Max(0, indexOfToken - (peers > 1 ? 1 : 4));
                LoadToken(token);
            }
            else if (note != null)
            {
                group = 0;
                Set(note.Kind, [note.Raw], true);
            }
            else
            {
                group = category >= 0 ? category : app.page switch { 1 => 0, 2 => 5, _ => 1 };
                stream = group == 0 ? app.EditStream : 0;
                var item = items.First(x => x.Group == group && (effect == null || x.Name == effect));
                Set(item.Name, item.Variants, group == 0);
            }
        }

        void LoadToken(AlphaToken item)
        {
            note = null;
            token = item;
            stream = item.Name == "叠加流" ? 0 : item.Stream;
            time = item.Time;
            string[] variants = item.Command == null ? [] : Templates(item.Command);
            Set(item.Name, [item.Raw, ..variants.Where(s => s != item.Raw)], false);
            app.Seek(time);
        }

        void Set(string name, string[] variants, bool objectMode)
        {
            title = name;
            examples = variants;
            variant = 0;
            isNote = objectMode;
            undo.Clear();
            redo.Clear();
            ResetFields();
            page = current = 0;
            raw = examples[0];
            Preview();
            Library();
            Properties();
        }

        Snapshot State() => new(raw, current, time, stream, preview);
        void Remember()
        {
            if (dialog.Docked) return;
            undo.Add(State());
            if (undo.Count > 64) undo.RemoveAt(0);
            redo.Clear();
        }

        void Change(string value, int index = -1)
        {
            if (value == raw) return;
            Remember();
            raw = value;
            if (index >= 0) current = index;
            Preview();
            if (!dialog.Docked) Properties();
        }

        void History(bool forward)
        {
            if (dialog.Docked) { app.UndoEdit(forward); return; }
            var from = forward ? redo : undo;
            if (from.Count == 0) return;
            (forward ? undo : redo).Add(State());
            (raw, current, time, stream, preview) = from[^1];
            from.RemoveAt(from.Count - 1);
            if (preview == null) Preview();
            else
            {
                hint = "";
                app.UseChart(new Codec().Parse(preview, first));
            }
            Properties();
        }

        void Preview()
        {
            if (dialog.Docked && !changing) { CommitFieldEdit(); return; }
            preview = null;
            try
            {
                if (app.page == 2 && !isNote && raw.Length > 0 && !IsMarkerText(raw))
                    throw new FormatException(Ui.Tr("请在演出页编辑效果事件"));
                if (note != null) app.EnsureLayerWritable(note.Stream);
                if (token != null) app.EnsureLayerWritable(token.Stream);
                if (raw.Length > 0 && app.layers.Locked(stream)) app.EnsureLayerWritable(stream);
                string body = AlphaEditing.Write(source, original, time, stream, raw, token, note, isNote);
                if (raw.Length == 0 && token == null && note == null)
                    throw new FormatException(Ui.Tr("请先选择一个指令或物件"));
                Chart trial = body == source ? original : new Codec().Parse(body, first);
                if (trial.Errors.Count != 0) throw new FormatException(trial.Errors[0].DisplayMessage);
                if (isNote && raw.Length != 0 && app.FindPlacement(trial, stream, time, raw) == null)
                    throw new FormatException(Ui.Tr("请检查物件语法和所在拍格"));
                if (!isNote && raw.Length != 0 && trial.Alpha?.Tokens.Any(t =>
                        (app.page != 2 || AlphaClip.IsMarker(t)) && t.Raw == raw && Math.Abs(t.Time - time) < .01 && (t.Stream == stream || t.Name == "叠加流")) != true)
                    throw new FormatException(Ui.Tr("未能识别该指令，请检查语法"));
                preview = body;
                if (!ReferenceEquals(trial, app.chart)) app.UseChart(trial);
                hint = "";
            }
            catch (FormatException ex)
            {
                hint = ex.Message;
            }
        }

        public void Apply()
        {
            if (!dialog.Current || discarded) return;
            FlushBar();
            if (preview == null) { dialog.Status.Text = hint == "" ? Ui.Tr("先在左侧选择一项") : hint; return; }
            if (app.Body != source) throw new InvalidOperationException(Ui.Tr("谱面已更新，请重新打开"));
            string body = preview;
#if !ANDROID
            if (app.InRoom && !isNote && app.roomHost == null) throw new InvalidOperationException(Ui.Tr("仅房主可编辑全谱事件"));
#endif
            dialog.Close();
            if (body == source) return;
#if !ANDROID
            if (app.InRoom && isNote)
            {
                app.RoomNotes(app.RoomChange(note, raw, time, stream), time);
                return;
            }
#endif
            app.Commit(body);
            if (isNote && !app.IncludesStream(stream)) app.ChooseStream(stream);
            if (isNote && raw.Length > 0 && app.FindPlacement(app.chart, stream, time, raw) is { } added) app.Select(added);
            app.Msg(raw.Length == 0 ? Ui.Tr("已删除") : Ui.Tr("已应用"));
        }

        void End()
        {
            if (dialog.Docked) return;
            if (app.Playing) app.Toggle();
            app.EndDesignDrag(true);
            app.alphaStopAt = -1;
            app.skipDesignEntry = app.page == 3;
            app.alphaDesk = null;
            if (discarded) return;
            app.UseChart(original);
            foreach (var item in selection) app.selected.Add(item);
        }

        public void Discard()
        {
            discarded = true;
            while (!dialog.Current && app.dialogs.Count > 0) app.dialogs.Peek().Close();
            if (dialog.Current) dialog.Close();
        }

        void Shortcut(KeyDownEvent e)
        {
            if (dragPoint != null || Scrubbing) return;
            if (e.Key == Key.Space && !e.Repeat) app.Toggle();
            else if (e.Key is Key.Left or Key.Right) app.Step(e.Key == Key.Left ? -1 : 1);
            else if (e.ControlPressed && e.Key is Key.Z or Key.Y) History(e.Key == Key.Y);
            else if (e.Key == Key.Delete && !e.Repeat && (note != null || token != null)) Change("");
        }

        void Scroll(int direction)
        {
            if (app.mouse.Y < NoteTracks.Bottom || app.mouse.X is >= 240 && app.mouse.X < app.W - 360)
            {
                app.Step(direction);
                return;
            }
            if (app.mouse.X < 240)
                scrollLibrary?.Invoke(direction * 3);
            else if (dialog.Docked && app.designShelf == this && app.designSelection.Count == 0)
                ScrollList(ListFirst() + direction * 3);
            else if (!dialog.Docked || app.designSelection.Count == 1 && app.designShelf == this)
            {
                if (isNote) TurnPage(direction);
                else if (!Scrubbing) inspectorScroll?.ScrollBy(direction * 72);
            }
        }

        void Click(MouseButton button, Vector2 p)
        {
            if (button == MouseButton.Right)
            {
                if (dragPoint != null) CancelPoint();
                else if (app.designDrag != null) app.EndDesignDrag(true);
                else History(false);
                return;
            }
            if (button != MouseButton.Left) return;
            if (p.Y is >= NoteTracks.MenuHeight and < NoteTracks.Bottom && p.X < app.timelineW)
            {
                if (app.StartDesignDrag(p)) return;
                var target = app.Snap(app.Ms(p.X));
                app.Seek(target);
                return;
            }
            if (p.Y >= app.H - 50)
            {
                if (p.X >= app.W - 340) app.Toggle();
                else if (p.X >= 150) app.Seek((p.X - 150) / app.summaryW * app.Duration);
                return;
            }
            if (p.X < 240 || p.X >= app.W - 360 || p.Y < NoteTracks.Bottom) return;
            if (app.StartCoordinateDrag(p)) return;
            if (Picking) StartPoint(p);

        }
    }

}
