using System.Globalization;
using osu.Framework.Input.Events;
using osu.Framework.Allocation;
using osu.Game.Overlays;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    readonly Stack<EditorDialog> dialogs = new();
    bool modal => dialogs.Count != 0;

    sealed partial class DialogField : OsuTextBox
    {
        public Action Cancel = null!;
        public Action? Blurred, Focused;
        protected override void OnFocus(FocusEvent e)
        {
            base.OnFocus(e);
            Focused?.Invoke();
        }
        protected override void OnFocusLost(FocusLostEvent e)
        {
            base.OnFocusLost(e);
            Blurred?.Invoke();
        }
        public Func<KeyDownEvent, bool>? HandleShortcut;
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (HandleShortcut?.Invoke(e) == true) return true;
            if (e.Key != Key.Escape)
                return base.OnKeyDown(e);
            Cancel();
            return true;
        }
    }

    sealed partial class EditorDialog : OverlayContainer
    {
        readonly Studio owner;
        readonly OverlayColourProvider? theme;
        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var inherited = base.CreateChildDependencies(parent);
            if (theme == null) return inherited;
            var dependencies = new DependencyContainer(inherited);
            dependencies.Cache(theme);
            return dependencies;
        }
        public readonly Container Card;
        public readonly Fill Dim;
        public Action<MouseButton, Vector2>? Point;
        public Action<Vector2>? Motion, Release;
        public readonly OsuSpriteText Status;
        Drawable? pendingFocus;
        public Drawable? InitialFocus
        {
            get; set;
        }
        // 首帧可能仍处于淡入或子控件加载阶段。实际获得焦点后就停止请求。
        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            if (!Current || Alpha < .1f || pendingFocus is not { IsLoaded: true, IsPresent: true } target)
                return;
            if (target.HasFocus)
                pendingFocus = null;
            else
                GetContainingFocusManager()?.ChangeFocus(target);
        }
        public Action? Submit;
        public Action? Back;
        public Action<KeyDownEvent>? Shortcut;
        public Action<int>? Scroll { get; set; }
        public Action? Closed;
        public Action? RefreshPanel;
        public bool LiveRoom;
        public bool Docked;
        public Action<bool>? Drawers;
        public bool Current => Docked ? !owner.modal && State.Value == Visibility.Visible :
            owner.dialogs.TryPeek(out var top) && top == this;
        protected override bool BlockPositionalInput => !Docked;
        protected override bool BlockNonPositionalInput => !Docked;
        protected override bool BlockScrollInput => !Docked;
        public bool ScriptPane;
        bool InDrawer => owner.mouse.Y >= NoteTracks.Bottom && owner.mouse.Y < owner.H - 50 &&
                         (ScriptPane ? owner.mouse.X < owner.scriptWidth : owner.mouse.X < 240 || owner.mouse.X >= owner.W - 360);

        public EditorDialog(Studio studio, string? heading, int width, int height, IconUsage? symbol = null)
        {
            owner = studio;
            theme = symbol != null || studio.settings != null ? preferencesPalette : null;
            RelativeSizeAxes = Axes.Both;
            Depth = -100 - studio.dialogs.Count;
            Card = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(width, height), Masking = true, CornerRadius = 18 };
            Children = [
                Dim = new Fill { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = .62f },
                Card
            ];
            if (heading != null)
            {
                Card.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(panel) });
                Card.Add(new Fill { RelativeSizeAxes = Axes.X, Height = 72, Colour = Col(ink) });
                string accent = cyan;
                if (symbol != null) Card.Add(Glyph(symbol.Value, 42, 36, 23, accent));
                Caption(heading, symbol == null ? 30 : 70, 36, 25, bright, true);
                Card.Add(Block(30, 69, 62, 3, accent));
                Card.Add(new QuietAction("", width - 65, 14, 44, 44, Close, FontAwesome.Solid.Times, bright));
            }
            Status = Caption("", 30, height - 47, 16, gold);
            Status.MaxWidth = width - 366;
            ((SpriteText)Status).Truncate = true;
        }
        public OsuSpriteText Caption(string name, float x, float y, int size = 17, string colour = muted, bool bold = false)
        {
            if (theme != null && colour == muted) colour = PaletteHex(theme.Light1);
            var t = new OsuSpriteText { Text = name, Position = new(x, y), Origin = Anchor.CentreLeft, Colour = Col(colour), Font = OsuFont.GetFont(size: size, weight: bold ? FontWeight.Bold : FontWeight.Medium) };
            Card.Add(t);
            return t;
        }
        public StudioButton Button(string title, float x, float y, int w, int h, Action click, bool primary = false, string accent = cyan)
        {
            var key = Col(accent);
            var button = new StudioButton { Position = new(x, y), Size = new(w, h),
                BackgroundColour = primary ? key : theme?.Background2 ?? Col(EditorTheme.Button), Action = () => Run(click) };
            button.Set(title, 16, w, primary);
            Card.Add(button);
            return button;
        }
        public SettingSwitch Check(string name, float x, float y, float width, Func<bool> get, Action<bool> change, bool enabled = true)
        {
            var control = new SettingSwitch(width < 170 ? 36 : 50) { Read = get };
            control.Set(name, get(), x, y, width, 42, value => Run(() => change(value)), enabled);
            Card.Add(control);
            return control;
        }

        public void Actions(string name, Action onSubmit, string accent = cyan, string cancel = "取消")
        {
            Submit = onSubmit;
            Button(Ui.Tr(cancel), Card.Width - 316, Card.Height - 70, 128, 46, Close);
            Button(name, Card.Width - 176, Card.Height - 70, 146, 46, onSubmit, true, accent);
        }
        public DialogField Field(string text, int x, int y, int w, Action enter, string hint = "")
        {
            var field = new DialogField
            {
                Position = new(x, y),
                Size = new(w, 44),
                Text = text,
                PlaceholderText = hint,
                CommitOnFocusLost = false,
                ReleaseFocusOnCommit = false,
                SelectAllOnFocus = true,
                Cancel = Close
            };
            field.OnCommit += (_, _) => Run(enter);
            Card.Add(field);
            return field;
        }
        public void Run(Action action)
        {
            if (!Current)
                return;
            try
            {
                action();
            }
            catch (Exception ex) { if (Current) Status.Text = ex.Message; else owner.Msg(ex.Message); }
        }
        public void Focus(Drawable? target)
        {
            pendingFocus = target;
        }
        public void Close()
        {
            if (!Current)
                return;
            GetContainingFocusManager()?.ChangeFocus(null);
            if (!Docked) owner.dialogs.Pop();
            Hide();
            Expire();
            Closed?.Invoke();
            if (owner.dialogs.TryPeek(out var parent))
                parent.Focus(parent.InitialFocus);
        }
        protected override void PopIn()
        {
            if (Drawers != null) { Drawers(true); return; }
            this.FadeInFromZero(150, Easing.OutQuint);
            Card.ScaleTo(.94f).ScaleTo(1, 340, Easing.OutElasticHalf);
        }
        protected override void PopOut()
        {
            if (Drawers != null) Drawers(false);
            else this.FadeOut(90, Easing.OutQuint);
        }
        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (Docked) { owner.UpdateMouse(e); return InDrawer; }
            if (Point == null) return base.OnMouseDown(e);
            owner.UpdateMouse(e);
            Run(() => Point(e.Button, owner.mouse));
            return true;
        }
        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            if (Motion == null) return base.OnMouseMove(e);
            owner.UpdateMouse(e);
            Run(() => Motion(owner.mouse));
            return false;
        }
        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (Release == null || e.Button != MouseButton.Left) return;
            owner.UpdateMouse(e);
            Run(() => Release(owner.mouse));
        }
        protected override bool OnScroll(ScrollEvent e)
        {
            owner.UpdateMouse(e);
            if (Docked && !InDrawer) return false;
            if (Scroll != null)
                Run(() => Scroll(-Math.Sign(e.ScrollDelta.Y)));
            return true;
        }
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (Docked) return false;
            if (!e.Repeat && e.Key == Key.Escape)
                Run(Back ?? Close);
            else if (!e.Repeat && e.Key is Key.Enter or Key.KeypadEnter && Submit != null)
                Run(Submit);
            else if (Shortcut != null)
                Run(() => Shortcut(e));
            return true;
        }
    }

    EditorDialog Popup(string? title, int width, int height, IconUsage? symbol = null)
    {
        scriptFlush?.Invoke();
        drag = "";
        fastMetronome = false;
        GetContainingFocusManager()?.ChangeFocus(null);
        var dialog = new EditorDialog(this, title, width, height, symbol);
        dialogs.Push(dialog);
        stage.Add(dialog);
        dialog.Show();
        Scheduler.Add(() => { if (dialog.Current) dialog.Focus(dialog.InitialFocus); });
        return dialog;
    }

    void Input(string name, string current, Action<string> accept)
    {
        var d = Popup(name, 620, 250);
        DialogField? input = null;
        void CommitField()
        {
            accept(input!.Text);
            d.Close();
        }
        d.InitialFocus = input = d.Field(current, 30, 101, 560, CommitField);
        d.Actions(Ui.Tr("确定"), CommitField);
    }

    void NumberDialog(string name, double current, Action<double> change) => Input(name, Number(current), s =>
    {
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            throw new FormatException(Ui.Tr("请输入有效数字"));
        change(v);
    });

    static string[] WrapText(string message, int width)
    {
        var rows = new List<string>();
        int length = 0;
        var row = new System.Text.StringBuilder();
        var parts = System.Globalization.StringInfo.GetTextElementEnumerator(message);
        while (parts.MoveNext())
        {
            var s = parts.GetTextElement();
            int size = s[0] < 128 ? 1 : 2;
            if (length + size > width)
            {
                rows.Add(row.ToString());
                row.Clear();
                length = 0;
            }
            row.Append(s);
            length += size;
        }
        if (row.Length != 0) rows.Add(row.ToString());
        return rows.ToArray();
    }

    void Confirm(string title, string description, string label, Action then, Action? completed = null, string accent = EditorTheme.Danger)
    {
        var lines = WrapText(description, 67);
        int height = 264 + Math.Max(0, lines.Length - 1) * 28;
        var d = Popup(null, 740, height);
        d.Card.Add(Block(0, 0, 740, height, panel));
        d.Card.Add(new osu.Framework.Graphics.Shapes.Circle { Position = new(31, 26), Size = new(60), Colour = Col(EditorTheme.Button) });
        d.Card.Add(Glyph(FontAwesome.Solid.Exclamation, 61, 56, 29, gold));
        d.Caption(title, 115, 57, 25, bright, true).MaxWidth = 585;
        for (int i = 0; i < lines.Length; i++)
            d.Caption(lines[i], 40, 128 + i * 28, 18, bright).MaxWidth = 655;
        d.Card.Add(Block(0, height - 88, 740, 88, ink));
        d.Card.ChangeChildDepth(d.Status, -1);
        d.Actions(label, () => { then(); d.Close(); completed?.Invoke(); }, accent);
    }
    void Discard(Action action)
    {
        if (!UnsavedWork)
            action();
        else
            Confirm(Ui.Tr("放弃未保存的更改？"), title + Ui.Tr("  ·  当前谱面有未保存的内容。"), Ui.Tr("放弃更改"), action);
    }
    void CopyLevel(int id)
    {
        void Copy()
        {
            ApplySource(Document.Set(doc.Text, "inote_" + id, body), id);
        }
        if (doc.Get("inote_" + id) == "")
            Copy();
        else
            Confirm(Ui.Tr("覆盖已有难度？"), Ui.F($"将 {levels[doc.Level]} 的谱面复制到 {levels[id]}。"), Ui.Tr("覆盖"), Copy);
    }
    void Recover()
    {
        RequireOffline();
        if (!File.Exists(recovery))
        {
            Msg(Ui.Tr("没有可用的恢复副本"));
            return;
        }
        string recovered = File.ReadAllText(recovery);
        string warning = UnsavedWork ? Ui.Tr("打开恢复副本将放弃当前未保存的编辑和审阅内容。")
            : Ui.Tr("恢复副本会作为未保存的谱面打开，原文件不会被覆盖。");
        Confirm(Ui.Tr("打开恢复副本？"), warning, Ui.Tr("打开副本"), () =>
        {
            var next = new Document();
            next.Change(recovered);
            StartDocument(next, null, 1);
            if (!smoke) activeRecovery = (new(doc), recovery, recovered);
        }, accent: UnsavedWork ? EditorTheme.Danger : cyan);
    }
    bool exitConfirmed, exitPrompt;
    protected override bool OnExiting()
    {
#if !ANDROID
        if (movieExport != null)
        {
            movieExport.Cancel.Cancel();
            return true;
        }
#endif
        scriptFlush?.Invoke();
#if !ANDROID
        if (InRoom && !smoke && !exitConfirmed)
        {
            if (!exitPrompt)
            {
                exitPrompt = true;
                LeaveRoomDialog(true);
                dialogs.Peek().Closed += () => exitPrompt = false;
            }
            return true;
        }
#endif
        bool drafting = DrawingExtension || session?.Changed == true || pending.Complete || alphaDesk?.CanApply == true;
#if !ANDROID
        if (ReviewDirty && !smoke && !exitConfirmed)
        {
            if (!exitPrompt)
            {
                exitPrompt = true;
                Confirm(Ui.Tr("审阅包尚未保存"), Ui.Tr("直接退出将丢失未保存的对照和批注，可取消后先保存审阅包。"), Ui.Tr("仍然退出"), () =>
                {
                    Store();
                    exitConfirmed = true;
                    Scheduler.Add(Exit);
                });
                dialogs.Peek().Closed += () => exitPrompt = false;
            }
            return true;
        }
#endif
        if (!smoke && (doc.Dirty || drafting) && !exitConfirmed)
        {
            if (!exitPrompt)
            {
                exitPrompt = true;
                Confirm(Ui.Tr("退出 MaiEditor？"), drafting ? Ui.Tr("未确认的 Slide 草稿将丢失，已确认的改动保留恢复副本。") : Ui.Tr("当前谱面尚未保存。退出时将保留恢复副本。"),
                    drafting ? Ui.Tr("放弃草稿并退出") : Ui.Tr("保留并退出"), () =>
                {
                    Store();
                    exitConfirmed = true;
                    Scheduler.Add(Exit);
                });
                dialogs.Peek().Closed = () => exitPrompt = false;
            }
            return true;
        }
        Safe(Store);
        return base.OnExiting();
    }

    void NextLevel()
    {
        for (int i = 1; i < 8; i++)
        {
            int level = (doc.Level + i - 1) % 7 + 1;
            if (doc.Get("inote_" + level) != "")
            {
                Switch(level);
                return;
            }
        }
        page = 0;
    }
    void Switch(int id)
    {
        scriptFlush?.Invoke();
        if (doc.Get("inote_" + id) == "")
        {
            ApplySource(Document.Set(doc.Text, "inote_" + id, "\n(120){4},,,,E"), id);
            return;
        }
        doc.Level = id;
        timingIndex = -1;
        chart = new();
        Reload();
    }
}
