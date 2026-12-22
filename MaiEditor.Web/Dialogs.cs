using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    readonly Stack<EditorDialog> dialogs = [];
    bool modal => dialogs.Count > 0;

    sealed class CaptionText(string value)
    {
        public string Text = value;
        public float MaxWidth = 900;
    }
    sealed class DialogField(string text, int x, int y, int width, Action enter, string hint)
    {
        Action<string>? changed;
        public DialogField Current => this;
        public string Text
        {
            get => text;
            set
            {
                if (text == value) return;
                text = value;
                changed?.Invoke(value);
            }
        }
        public void BindValueChanged(Action<string> action, bool runOnceImmediately = false)
        {
            changed += action;
            if (runOnceImmediately) action(text);
        }
        public FieldValue State() => new(text, x, y, width, hint);
        public void Enter() => enter();
    }

    sealed class EditorDialog(Studio app, string title, int width, int height)
    {
        static int next;
        readonly int id = ++next;
        readonly List<Action> draw = [];
        public readonly List<DialogField> Fields = [];
        public readonly CaptionText Status = new("");
        public DialogField? InitialFocus;
        Action? accept;
        public Action? Back;
        public Action? Accept { set => accept = value; }
        public void Decorate(Action render) => draw.Add(render);
        int focus = -2;
        string lastState = "";
        public CaptionText Caption(string value, float x, float y, int size = 17, string colour = muted, bool bold = false)
        {
            var label = new CaptionText(value) { MaxWidth = width - x - 18 };
            draw.Add(() => app.Label(label.Text, x, y, size - 1, colour, bold, false, label.MaxWidth));
            return label;
        }
        public DialogField Field(string value, int x, int y, int w, Action enter, string hint = "")
        {
            var field = new DialogField(value, x, y, w, enter, hint);
            Fields.Add(field);
            return field;
        }
        public void Focus(DialogField field) => focus = Fields.IndexOf(field);
        public void Button(string name, int x, int y, int w, int h, Action run, bool active = false, string color = cyan)
            => draw.Add(() => app.Btn(name, x, y, w, run, active, h, color, 16));
        public void Option(string name, int x, int y, int w, int h, Action run, Func<bool> active)
            => draw.Add(() => app.Btn(name, x, y, w, run, active(), h, cyan, 16));
        public void Check(string name, int x, int y, int w, Func<bool> get, Action<bool> set) =>
            draw.Add(() => app.CheckSetting(name, x, y, w, () => set(!get()), get()));
        public void Actions(string name, Action run, string color = cyan)
        {
            accept = run;
            Button("取消", width - 336, height - 64, 130, 44, Close);
            Button(name, width - 194, height - 64, 164, 44, run, true, color);
        }
        public void Submit() { if (accept != null) app.Safe(accept); }
        public void Close()
        {
            if (!app.dialogs.TryPeek(out var current) || current != this) return;
            app.dialogs.Pop();
            Signal("fields", "null");
            if (app.dialogs.TryPeek(out current)) current.lastState = "";
        }
        public void Render()
        {
            app.clicks.Clear();
            app.shiftX = app.shiftY = 0;
            app.Box(0, 0, app.W, app.H, "050907", .76f);
            app.shiftX = (app.W - width) / 2f;
            if (app.shownOverlay != this) app.overlayStarted = Clock.CurrentTime;
            float t = app.Progress(app.overlayStarted, 340);
            app.dialogScale = .94f + .06f * Elastic(t);
            if (t < 1) app.PushTransform(System.Numerics.Matrix3x2.CreateScale(app.dialogScale, new System.Numerics.Vector2(app.W / 2f, app.H / 2f)));
            app.shiftY = (app.H - height) / 2f;
            app.Box(0, 0, width, height, "21312C", 1, 16);
            app.Box(0, 0, width, 76, "2C4039", 1, 16);
            app.Label(title, 30, 38, 24, bright, true, false, width - 98);
            if (Back == null) app.Btn("×", width - 60, 17, 42, Close, false, 42, cyan, 23);
            app.Box(0, height - 84, width, 1, line);
            app.Label(Status.Text, 30, height - 40, 14, gold, false, false, width - 380);
            foreach (var element in draw) element();
            if (t < 1) app.Plane(Primitive.EndClip);
            if (Fields.Count != 0)
            {
                if (focus == -2) focus = InitialFocus == null ? 0 : Fields.IndexOf(InitialFocus);
                var state = JsonSerializer.Serialize(new DialogState(id, app.shiftX, app.shiftY, focus,
                    Fields.Select(f => f.State()).ToArray()), WebJson.Default.DialogState);
                if (state != lastState) Signal("fields", lastState = state);
                focus = -1;
            }
            app.shiftX = app.shiftY = 0;
        }
    }

    [JSExport]
    public static void FieldChanged(int index, string value, bool enter)
    {
        if (!Instance.dialogs.TryPeek(out var d) || index < 0 || index >= d.Fields.Count) return;
        Instance.Safe(() =>
        {
            var field = d.Fields[index];
            field.Text = value;
            if (enter) field.Enter();
        });
    }

    EditorDialog Popup(string title, int width, int height)
    {
        ClosePopup();
        var dialog = new EditorDialog(this, title, width, height);
        dialogs.Push(dialog);
        return dialog;
    }

    void Input(string name, string current, Action<string> accept)
    {
        var d = Popup(name, 620, 252);
        DialogField field = null!;
        void Apply() { accept(field.Text); d.Close(); }
        d.InitialFocus = field = d.Field(current, 30, 101, 560, Apply);
        if (canProfile && (name == "des" || name == "des_" + doc.Level))
            d.Button("使用 B 站昵称", 30, 188, 192, 44, () =>
            {
                var prior = field.Text;
                Request("profile", null, result =>
                {
                    if (dialogs.TryPeek(out var currentDialog) && currentDialog == d && field.Text == prior)
                        field.Text = result;
                });
            });
        d.Actions("确定", Apply);
    }

    void NumberDialog(string name, double current, Action<double> change) => Input(name, Number(current), s =>
    {
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            throw new FormatException("请输入有效数字");
        change(value);
    });

    void Confirm(string title, string description, string label, Action then, Action? completed = null)
    {
        var d = Popup(title, 740, 264);
        d.Caption(description, 36, 128, 18, bright);
        d.Actions(label, () => { d.Close(); then(); completed?.Invoke(); }, gold);
    }
    void Discard(Action action)
    {
        if (UnsavedWork) Confirm("放弃未保存的更改？", title + "  ·  当前谱面有未保存的内容。", "放弃更改", action);
        else action();
    }
    void CheckSetting(string text, float x, float y, float width, Action change, bool active)
    {
        float amount = Emphasis(new(shiftX + x, shiftY + y, width, 42), active, 170, 170, 1);
        Label(text, x, y + 21, 15, muted, true, false, width - 59);
        MixLast(bright, Math.Max(amount, Hover(x, y, width, 42)));
        Box(x + width - 49, y + 11, 45, 20, "3A4A44", 1, 10);
        MixLast("3DAF8A", amount);
        Dot(shiftX + x + width - 39 + 25 * amount, shiftY + y + 21, 8, muted);
        MixLast(bright, amount);
        Hit(x, y, width, 42, change);
    }

    void NewDoc()
    {
        var d = Popup("新建项目", 650, 425);
        d.Caption("曲名", 30, 121, 18, bright);
        d.Caption("艺术家", 30, 185, 18, bright);
        d.Caption("初始 BPM", 30, 249, 18, bright);
        DialogField song = null!, artist = null!, tempo = null!;
        d.InitialFocus = song = d.Field("", 166, 99, 454, () => d.Focus(artist), "未命名谱面");
        artist = d.Field("", 166, 163, 454, () => d.Focus(tempo), "选填");
        tempo = d.Field("120", 166, 227, 454, Create);
        d.Caption("创建后可在 Setup 页面载入音乐和背景。", 30, 306);
        d.Actions("创建项目", Create);
        void Create()
        {
            if (!double.TryParse(tempo.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var bpm) ||
                !double.IsFinite(bpm) || bpm is < 1 or > 1000)
                throw new FormatException("BPM 范围为 1 至 1000");
            var text = Document.Set(Document.Empty, "title", string.IsNullOrWhiteSpace(song.Text) ? "未命名谱面" : song.Text.Trim());
            text = Document.Set(text, "artist", artist.Text.Trim());
            text = Document.Set(text, "inote_5", "\n(" + Number(bpm) + "){4},,,,E");
            Discard(() =>
            {
                d.Close();
                if (hasProject && UnsavedWork) Signal("switch", Snapshot(false));
                StartDocument(text, 5, 0, 0, true);
                Signal("new", "");
            });
        }
    }
    void CopyLevel(int id)
    {
        void Copy() => ApplySource(Document.Set(doc.Text, "inote_" + id, body), id);
        if (doc.Get("inote_" + id) == "") Copy();
        else Confirm("覆盖已有难度？", $"将 {levels[doc.Level]} 的谱面复制到 {levels[id]}。", "覆盖", Copy);
    }
    void NextLevel()
    {
        for (int i = 1; i < 8; i++)
        {
            int next = (doc.Level + i - 1) % 7 + 1;
            if (doc.Get("inote_" + next) != "") { Switch(next); return; }
        }
        page = 0;
    }
    void Switch(int id)
    {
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
