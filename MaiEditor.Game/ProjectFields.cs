// 项目页只为当前键入的字段创建原生输入框。两端共用字段次序、校验和撤销边界。
#if WEB
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
#else
using osuTK.Input;
#endif

namespace MaiEditor;

public partial class Studio
{
    readonly record struct ProjectSlot(string Key, string Hint, int X, int Y, int Width);
    readonly List<ProjectSlot> projectSlots = [];
    int projectFocus = -1;
    string projectOriginal = "";
    string projectKey = "";
#if WEB
    int projectFieldId;
    ProjectSlot currentSlot;
#else
    DialogField? projectField;
#endif

    void ProjectField(string key, string hint, float x, float y, float width)
    {
        int index = projectSlots.Count;
        var field = new ProjectSlot(key, hint, (int)Math.Round(x + shiftX + DrawerOffset(x + shiftX)), (int)Math.Round(y + shiftY), (int)width);
        projectSlots.Add(field);
        if (projectFocus == index)
        {
            PlaceProjectField(field);
            return;
        }
        var value = doc.Get(key);
        bool over = !modal && popup == null && Over(field.X, field.Y, field.Width, 40);
        Box(x, y, width, 40, over ? EditorTheme.Hover : line, 1, 6);
        Box(x + 1, y + 1, width - 2, 38, EditorTheme.Input, 1, 5);
        Label(value.Length == 0 ? hint : ShortTitle(value, (int)(width / 8)), x + 11, y + 20, 15,
            value.Length == 0 ? muted : bright, false, false, width - 20);
        Hit(x, y, width, 40, () => BeginProjectField(index));
    }

    void BeginProjectField(int index)
    {
        if (page != 0 || modal || index < 0 || index >= projectSlots.Count) return;
#if !WEB && !ANDROID
        if (InRoom && roomHost == null) { Msg(Ui.Tr("只有房主可以更改项目信息")); return; }
#endif
        if (projectFocus != -1) EndProjectField();
        var slot = projectSlots[index];
        projectFocus = index;
        projectKey = slot.Key;
        projectOriginal = doc.Get(projectKey);
#if WEB
        projectFieldId = ++serial;
        PlaceProjectField(slot, true);
#else
        var input = projectField = new DialogField
        {
            Text = projectOriginal,
            PlaceholderText = slot.Hint,
            SelectAllOnFocus = true,
            CommitOnFocusLost = false,
            ReleaseFocusOnCommit = false,
            Depth = -9,
            Cancel = EndProjectField
        };
        input.HandleShortcut = e =>
        {
            if (e.Key == Key.Tab)
            {
                if (!e.Repeat) CommitProjectField(input.Text, e.ShiftPressed ? -1 : 1);
                return true;
            }
            if (e.ControlPressed && e.Key == Key.S)
            {
                if (!e.Repeat && CommitProjectField(input.Text)) Safe(() => SaveDialog(e.ShiftPressed));
                return true;
            }
            return false;
        };
        input.OnCommit += (_, _) => { if (projectField == input) CommitProjectField(input.Text); };
        input.Blurred = () => { if (projectField == input) CommitProjectField(input.Text, blur: true); };
        PlaceProjectField(slot);
        stage.Add(input);
        Scheduler.Add(() => { if (projectField == input) GetContainingFocusManager()?.ChangeFocus(input); });
#endif
    }

    void PlaceProjectField(ProjectSlot slot, bool initial = false)
    {
#if WEB
        if (initial || currentSlot != slot)
        {
            currentSlot = slot;
            var state = new DialogState(projectFieldId, slot.X, slot.Y, initial ? 0 : -1,
                [new(projectOriginal, 0, 0, slot.Width, slot.Hint,
                    canProfile && (slot.Key == "des" || slot.Key.StartsWith("des_", StringComparison.Ordinal)))]);
            Signal("project-field", JsonSerializer.Serialize(state, WebJson.Default.DialogState));
        }
#else
        if (projectField == null) return;
        projectField.Position = new(slot.X, slot.Y);
        projectField.Size = new(slot.Width, 40);
#endif
    }

    void EndProjectField()
    {
        if (projectFocus < 0) return;
        projectFocus = -1;
#if WEB
        Signal("project-field", "");
#else
        if (projectField is not { } field) return;
        projectField = null;
        field.Blurred = null;
        field.Expire();
#endif
    }

    bool CommitProjectField(string value, int step = 0, bool blur = false)
    {
        if (projectFocus < 0) return false;
        int index = projectFocus;
        string key = projectKey;
        try
        {
            if (page != 0 || doc.Get(key) != projectOriginal)
                throw new InvalidOperationException(Ui.Tr("字段已更新，请重新编辑"));
            if (value.IndexOfAny(['\r', '\n', '\0']) >= 0) throw new FormatException(Ui.Tr("项目信息不能包含换行或空字符"));
            if (value != projectOriginal)
            {
                value = value.Trim();
                string next = Document.Set(doc.Text, key, value);
                if (key == "first" || key.StartsWith("first_", StringComparison.Ordinal))
                {
                    if (value.Length == 0)
                        next = key == "first" ? Document.Set(doc.Text, key, "0") : Document.WithoutField(doc.Text, key);
                    new Document(next).FirstMilliseconds(key == "first" ? null : doc.Level);
                }
                if (next != doc.Text) ApplySource(next);
            }
            EndProjectField();
            if (step != 0) BeginProjectField((index + projectSlots.Count + step) % projectSlots.Count);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or OverflowException)
        {
            if (blur) EndProjectField();
            Msg(ex.Message);
            return false;
        }
    }

#if WEB
    [JSExport]
    public static bool ProjectInput(int id, string value, int step, bool cancel, bool blur)
    {
        var app = Instance;
        if (app.projectFocus < 0 || app.projectFieldId != id) return false;
        if (cancel) { app.EndProjectField(); return true; }
        return app.CommitProjectField(value, Math.Sign(step), blur);
    }
#endif
}
