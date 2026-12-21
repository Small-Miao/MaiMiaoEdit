namespace MaiEditor;

public partial class Studio
{
    AlphaWorkbench? alphaDesk, designShelf, extensionShelf;
    AlphaTool extensionTool;
    string extensionShape = "-", extensionSkin = "";
    int extensionTarget;
    readonly List<AlphaAnchor> extensionPoints = [];
    double extensionTime;
    bool DrawingExtension => extensionShelf != null && extensionPoints.Count > 0;
    void OpenExtensions()
    {
        if (Playing) Toggle();
        extensionShelf = new(this);
        tool = 0;
        compact = false;
        selected.Clear();
        ResetDrawing();
    }
    void CloseExtensions()
    {
        extensionShelf = null;
        ClearExtensionStroke();
    }
    void StreamMenu()
    {
        List<Option> options = [new("全部", () => ChooseStream(-1)), new("主谱", () => ChooseStream(0))];
        for (int i = 1; i <= chart.Alpha?.Streams.Length; i++)
        {
            int stream = i;
            options.Add(new(StreamCaption(i), () => ChooseStream(stream, true)));
        }
        options.Add(new("+ 叠加流", AddStream));
        ShowPopup("叠加流", options, mouse);
    }
    void OpenStreamBrowser(AlphaToken[] items, Vector2 location) => ShowPopup("跳到叠加流",
        items.Select(t => new Option(StreamCaption(t.Stream), () => ChooseStream(t.Stream, true))), location);
    string RoomPickHint(Note note) => "";
    void ShowAlpha(AlphaToken? token = null, Note? note = null, double? at = null, int category = -1,
        string? effect = null, bool inDesign = false)
    {
        if (Playing) Toggle();
        double when = at ?? token?.Time ?? note?.Time ?? Snap(Time);
        if (token == null && note == null)
        {
            (designShelf ?? new AlphaWorkbench(this)).ChooseEvent(when, category, effect);
            return;
        }
        alphaDesk = new(this) { Active = token, Selected = note };
        var raw = token?.Raw ?? note!.Raw;
        Input(note != null ? "扩展物件" : AlphaWorkbench.NameOf(token!.Name), raw, next =>
        {
            var changed = AlphaEditing.Write(body, chart, when, token?.Stream ?? note?.Stream ?? 0, next, token, note, note != null);
            Commit(changed);
            alphaDesk = null;
        });
    }
    void DrawWorkbenches()
    {
        if (alphaDesk != null && !modal) alphaDesk = null;
        if (extensionShelf != null) extensionShelf.Extensions();
        else if (page == 3) designShelf?.Design();
        shiftX = shiftY = 0;
    }

    sealed partial class AlphaWorkbench(Studio app)
    {
        public AlphaToken? Active;
        public Note? Selected;
        public bool Picking => Selected != null;
        public void Discard() => app.alphaDesk = null;
        public string? PreviewBody => app.body;
        public bool Matches(AlphaClip clip) => clip.Token == Active;
        public void Guides()
        {
            if (Selected != null) app.Ring(app.centre.X, app.centre.Y, app.R, gold, 4);
        }
        public void ChooseSkin() => app.Input("单物件贴图", app.extensionSkin, v => app.extensionSkin = v);
        int group = 1, offset;
        public void SelectEffect(bool reveal)
        {
            Active = app.designSelection.LastOrDefault();
            if (reveal && Active != null) group = GroupOf(Active.Name);
        }
        public void ChooseEvent(double when, int category, string? name)
        {
            var list = items.Where(x => name == null ? x.Group == (category < 0 ? group : category) : x.Name == name).ToArray();
            void Choose(Entry entry) => app.Input(entry.Label, entry.Variants[0], value => app.AddEffect(entry.Name, value, when));
            if (list.Length == 1) Choose(list[0]);
            else app.ShowPopup("添加事件", list.Select(e => new Option(e.Label, () => Choose(e), e.Name)), app.mouse);
        }
        public void Extensions()
        {
            app.Panel(0, 240, "扩展物件");
            app.Btn("返回物件工具", 16, 176, 208, app.CloseExtensions);
            foreach (var mode in Enum.GetValues<AlphaTool>())
            {
                int i = (int)mode;
                app.Btn(ToolName(mode), 16, 222 + i * 46, 208, () =>
                {
                    app.ClearExtensionStroke();
                    app.extensionTool = mode;
                }, app.extensionTool == mode, 39, ExtensionColour(mode));
            }
            app.Panel(app.W - 360, 360, "物件属性");
            app.Label(ToolName(app.extensionTool), 18, 207, 21, cyan, true);
            app.Btn("目标   " + new[] { "自动", "按键", "半键", "触摸区" }[app.extensionTarget], 18, 253, 324,
                () => app.extensionTarget = (app.extensionTarget + 1) % 4);
            app.Btn("路径   " + app.extensionShape, 18, 301, 324, () =>
                app.ShowPopup("路径", app.routes.Skip(1).Select(r => new Option(r, () => app.extensionShape = r)), app.mouse));
            app.Btn("撤点", 18, 380, 154, app.UndoExtensionPoint);
            app.Btn("采用", 182, 380, 160, () => app.FinishExtension(), true);
            app.Btn("取消", 18, 428, 324, app.ClearExtensionStroke);
            app.Btn("编辑 Simai", 18, 485, 324, app.ShowEditor);
        }
        public void Design()
        {
            app.Panel(0, 240, "谱面事件");
            for (int i = 1; i < groups.Length; i++)
            {
                int k = i;
                app.Btn(groups[i], 12 + (i - 1) % 3 * 73, 176 + (i - 1) / 3 * 38, 69,
                    () => { group = k; offset = 0; }, group == k, 32);
            }
            var choices = items.Where(x => x.Group == group).ToArray();
            foreach (var entry in choices.Skip(offset).Take(11).Select((item, index) => (item, index)))
            {
                int y = 270 + entry.index * 43;
                app.Btn(entry.item.Label, 14, y, 212, () => ChooseEvent(app.Snap(app.Time), group, entry.item.Name),
                    Active?.Name == entry.item.Name, 35, EventTint(entry.item.Name), 14);
            }
            app.Btn("‹", 14, 762, 64, () => offset = Math.Max(0, offset - 11));
            app.Btn("›", 162, 762, 64, () => { if (offset + 11 < choices.Length) offset += 11; });
            app.Panel(app.W - 360, 360, "事件属性");
            app.Label(Active == null ? "选择或添加事件" : NameOf(Active.Name), 18, 210, 21, cyan, true);
            if (Active is { } token)
            {
                app.Label(Stamp(token.Time), 18, 255, 17, muted);
                app.Btn(token.Raw, 18, 290, 324, () => app.ShowAlpha(token));
                app.Btn("复制一份", 18, 350, 156, () => app.RunCommand(Cmd.Duplicate));
                app.Btn("删除", 188, 350, 154, app.DeleteEffects);
            }
            app.Btn("编辑 Simai", 18, 764, 324, app.ShowEditor);
        }
    }
}
