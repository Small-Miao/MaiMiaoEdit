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
        void Pick(int stream)
        {
            if (page == 3) ChooseDesignStream(stream);
            else ChooseStream(stream, stream > 0);
        }
        List<Option> options = [new(Ui.Tr("全部"), () => Pick(-1)), new(LayerName(0), () => Pick(0))];
        for (int i = 1; i <= chart.Alpha?.Streams.Length; i++)
        {
            int stream = i;
            options.Add(new(LayerName(i), () => Pick(stream)));
        }
        options.Add(new(Ui.Tr("+ 叠加流"), AddStream));
        ShowPopup(Ui.Tr("叠加流"), options, mouse);
    }
    void OpenStreamBrowser(AlphaToken[] items, Vector2 location) => ShowPopup(Ui.Tr("跳到叠加流"),
        items.Select(t => new Option(LayerName(t.Stream), () => ChooseStream(t.Stream, true))), location);
    string RoomPickHint(Note note) => "";
    void ShowAlpha(AlphaToken? token = null, Note? note = null, double? at = null, int category = -1,
        string? effect = null, bool inDesign = false)
    {
        if (token != null && AlphaClip.IsDesignEvent(token) && !inDesign)
        {
            OpenDesignEvent(token);
            return;
        }
        if (Playing) Toggle();
        double when = at ?? token?.Time ?? note?.Time ?? Snap(Time);
        if (token == null && note == null)
        {
            (designShelf ?? new AlphaWorkbench(this)).ChooseEvent(when, page == 2 ? 5 : category, effect);
            return;
        }
        alphaDesk = new(this) { Active = token, Selected = note };
        var raw = token?.Raw ?? note!.Raw;
        Input(note != null ? Ui.Tr("扩展物件") : AlphaWorkbench.NameOf(token!.Name), raw, next =>
        {
            if (note == null && page == 2 && next.Length > 0 && !IsMarkerText(next.Trim()))
                throw new FormatException(Ui.Tr("请在演出页编辑效果事件"));
            if (note == null) next = next.Trim();
            EnsureLayerWritable(token?.Stream ?? note?.Stream ?? 0);
            var changed = AlphaEditing.Write(body, chart, when, token?.Name == "叠加流" ? 0 : token?.Stream ?? note?.Stream ?? 0, next, token, note, note != null);
            if (page == 2 && note == null) ValidateMarker(changed, next, when);
            Commit(changed);
            alphaDesk = null;
        });
    }
    void ValidateMarker(string source, string raw, double time)
    {
        var preview = new Codec().Parse(source, (double)doc.FirstMilliseconds(doc.Level));
        if (preview.Errors.Count != 0) throw new FormatException(preview.Errors[0].DisplayMessage);
        if (raw.Length > 0 && preview.Alpha?.Tokens.Any(t => AlphaClip.IsMarker(t) &&
            t.Raw == raw && Math.Abs(t.Time - time) < .01) != true)
            throw new FormatException(Ui.Tr("请在演出页编辑效果事件"));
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
        public void ChooseSkin() => PickAsset("image", SetSkin);
        void SetSkin(string name)
        {
            if (!MajdataCore.SlidePathParser.IsSkinPathUsable(name, out var usable))
                throw new FormatException(Ui.Tr("贴图路径包含不支持的字符"));
            app.extensionSkin = usable;
        }
        public void ChooseEvent(double when, int category, string? name)
        {
            var list = items.Where(x => name == null ? x.Group == (category < 0 ? group : category) : x.Name == name).ToArray();
            void Choose(Entry entry)
            {
                if (app.page == 3 && entry.Group is >= 1 and <= 4 or 6) app.AddEffect(entry.Name, entry.Variants[0], when);
                else app.Input(entry.Label, entry.Variants[0], value =>
                {
                    if (app.page == 2 && !IsMarkerText(value.Trim())) throw new FormatException(Ui.Tr("请在演出页编辑效果事件"));
                    var text = AlphaEditing.Write(app.body, app.chart, when, 0, value.Trim());
                    if (app.page == 2) app.ValidateMarker(text, value.Trim(), when);
                    app.Commit(text);
                });
            }
            if (list.Length == 1) Choose(list[0]);
            else app.ShowPopup(Ui.Tr("添加事件"), list.Select(e => new Option(e.Label, () => Choose(e), e.Name)), app.mouse);
        }
        public void Extensions()
        {
            app.Panel(0, 240, Ui.Tr("扩展物件"));
            app.Btn(Ui.Tr("返回物件工具"), 16, 176, 208, app.CloseExtensions);
            foreach (var mode in Enum.GetValues<AlphaTool>())
            {
                int i = (int)mode;
                app.Btn(ToolName(mode), 16, 222 + i * 46, 208, () =>
                {
                    app.ClearExtensionStroke();
                    app.extensionTool = mode;
                }, app.extensionTool == mode, 39, ExtensionColour(mode));
            }
            app.Panel(app.W - 360, 360, Ui.Tr("物件属性"));
            app.Label(ToolName(app.extensionTool), 18, 207, 21, cyan, true);
            app.Btn(Ui.Tr("目标   ") + new[] { Ui.Tr("自动"), Ui.Tr("按键"), Ui.Tr("半键"), Ui.Tr("触摸区") }[app.extensionTarget], 18, 253, 324,
                () => app.extensionTarget = (app.extensionTarget + 1) % 4);
            app.Btn(Ui.Tr("路径   ") + app.extensionShape, 18, 301, 324, () =>
                app.ShowPopup(Ui.Tr("路径"), app.routes.Skip(1).Select(r => new Option(r, () => app.extensionShape = r)), app.mouse));
            app.Btn(Ui.Tr("撤点"), 18, 380, 154, app.UndoExtensionPoint);
            app.Btn(Ui.Tr("采用"), 182, 380, 160, () => app.FinishExtension(), true);
            app.Btn(Ui.Tr("取消"), 18, 428, 324, app.ClearExtensionStroke);
            app.Btn(Ui.Tr("编辑 Simai"), 18, 485, 324, app.ShowEditor);
            if (app.extensionTool == AlphaTool.Skin)
            {
                app.Btn(app.extensionSkin == "" ? Ui.Tr("选择单物件贴图") : app.extensionSkin, 18, 543, 238, ChooseSkin, true);
                app.Btn(Ui.Tr("路径"), 262, 543, 80, () => app.Input(Ui.Tr("曲包内贴图路径"), app.extensionSkin, SetSkin));
            }
        }
    }
}
