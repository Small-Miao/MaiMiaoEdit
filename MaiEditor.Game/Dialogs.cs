using System.Globalization;
using osu.Framework.Input.Events;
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
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key != Key.Escape)
                return base.OnKeyDown(e);
            Cancel();
            return true;
        }
    }

    sealed partial class EditorDialog : OverlayContainer
    {
        readonly Studio owner;
        public readonly Container Card;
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
        public bool Current => owner.dialogs.TryPeek(out var top) && top == this;
        protected override bool BlockPositionalInput => true;
        protected override bool BlockNonPositionalInput => true;
        protected override bool BlockScrollInput => true;

        public EditorDialog(Studio studio, string? heading, int width, int height)
        {
            owner = studio;
            RelativeSizeAxes = Axes.Both;
            Depth = -100 - studio.dialogs.Count;
            Card = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(width, height), Masking = true, CornerRadius = 14 };
            Children = [
                new Fill { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = .62f },
                Card
            ];
            if (heading != null)
            {
                Card.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(panel) });
                Card.Add(new Fill { RelativeSizeAxes = Axes.X, Height = 72, Colour = Col("2D3935") });
                Caption(heading, 30, 36, 25, bright, true);
                Card.Add(new Fill { Position = new(30, 69), Size = new(62, 3), Colour = Col(cyan) });
                Button("×", width - 66, 16, 38, 40, Close);
            }
            Status = Caption("", 30, height - 47, 16, gold);
            Status.MaxWidth = width - 366;
            ((SpriteText)Status).Truncate = true;
        }
        public OsuSpriteText Caption(string name, float x, float y, int size = 17, string colour = muted, bool bold = false)
        {
            var t = new OsuSpriteText { Text = name, Position = new(x, y), Origin = Anchor.CentreLeft, Colour = Col(colour), Font = OsuFont.GetFont(size: size, weight: bold ? FontWeight.Bold : FontWeight.Medium) };
            Card.Add(t);
            return t;
        }
        public StudioButton Button(string title, float x, float y, int w, int h, Action click, bool primary = false, string accent = cyan)
        {
            var button = new StudioButton { Position = new(x, y), Size = new(w, h), BackgroundColour = Col(primary ? accent : "394942"), Action = () => Run(click) };
            button.Set(title, 16, w, primary);
            Card.Add(button);
            return button;
        }
        public void Actions(string name, Action onSubmit, string accent = cyan, string cancel = "取消")
        {
            Submit = onSubmit;
            Button(cancel, Card.Width - 316, Card.Height - 70, 128, 46, Close);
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
            owner.dialogs.Pop();
            Hide();
            Expire();
            Closed?.Invoke();
            if (owner.dialogs.TryPeek(out var parent))
                parent.Focus(parent.InitialFocus);
        }
        protected override void PopIn()
        {
            this.FadeInFromZero(150, Easing.OutQuint);
            Card.ScaleTo(.97f).ScaleTo(1, 190, Easing.OutQuint);
        }
        protected override void PopOut() => this.FadeOut(90, Easing.OutQuint);
        protected override bool OnScroll(ScrollEvent e)
        {
            if (Scroll != null)
                Run(() => Scroll(-Math.Sign(e.ScrollDelta.Y)));
            return true;
        }
        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (!e.Repeat && e.Key == Key.Escape)
                Run(Back ?? Close);
            else if (!e.Repeat && e.Key is Key.Enter or Key.KeypadEnter && Submit != null)
                Run(Submit);
            else if (Shortcut != null)
                Run(() => Shortcut(e));
            return true;
        }
    }

    EditorDialog Popup(string? title, int width, int height)
    {
        drag = "";
        moveSlider = null;
        fastMetronome = false;
        GetContainingFocusManager()?.ChangeFocus(null);
        var dialog = new EditorDialog(this, title, width, height);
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
        d.Actions("确定", CommitField);
    }

    void NumberDialog(string name, double current, Action<double> change) => Input(name, Number(current), s =>
    {
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            throw new FormatException("请输入有效数字");
        change(v);
    });

    void Confirm(string title, string description, string label, Action then, Action? completed = null)
    {
        var d = Popup(title, 680, 260);
        var caption = d.Caption(description, 30, 122, 19, bright);
        caption.MaxWidth = 620;
        ((SpriteText)caption).Truncate = true;
        d.Actions(label, () => { then(); d.Close(); completed?.Invoke(); }, gold);
    }
    void Discard(Action action)
    {
        if (!doc.Dirty)
            action();
        else
            Confirm("放弃未保存的更改？", title + "  ·  当前谱面有未保存的内容。", "放弃更改", action);
    }
    void CopyLevel(int id)
    {
        void Copy()
        {
            doc.Set("inote_" + id, body);
            Switch(id);
        }
        if (doc.Get("inote_" + id) == "")
            Copy();
        else
            Confirm("覆盖已有难度？", $"将 {levels[doc.Level]} 的谱面复制到 {levels[id]}。", "覆盖", Copy);
    }
    void NewDoc() => CreateProject();
    void Recover()
    {
        if (!File.Exists(recovery))
        {
            Msg("没有可用的恢复副本");
            return;
        }
        string recovered = File.ReadAllText(recovery);
        Discard(() =>
        {
            var next = new Document();
            next.Change(recovered);
            StartDocument(next, null, 1);
        });
    }
    bool exitConfirmed, exitPrompt;
    protected override bool OnExiting()
    {
        bool drafting = session?.Changed == true || pending.Complete;
        if (!smoke && (doc.Dirty || drafting) && !exitConfirmed)
        {
            if (!exitPrompt)
            {
                exitPrompt = true;
                Confirm("退出 MaiEditor？", drafting ? "未确认的 Slide 草稿将丢失，已确认的改动保留恢复副本。" : "当前谱面尚未保存。退出时将保留恢复副本。",
                    drafting ? "放弃草稿并退出" : "保留并退出", () =>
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
        doc.Level = id;
        if (Body == "")
            doc.Set(doc.Key, "\n(120){4},,,,E");
        timingIndex = -1;
        chart = new();
        Reload();
    }
}
