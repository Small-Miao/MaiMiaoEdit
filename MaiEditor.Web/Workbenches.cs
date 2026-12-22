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
        if (chart.Alpha?.Streams.Length > 1)
            options.Add(new("智能合并叠加流", () =>
            {
                var res = AlphaStreamMerger.AutoPack(body, chart, (double)doc.FirstMilliseconds(doc.Level));
                if (res.CompiledBody == body) { Msg("叠加流已处于最优状态"); return; }
                Commit(res.CompiledBody);
                ChooseStream(res.StreamsAfter > 0 ? allStreams : 0);
                Msg("合并完成 · " + res.Summary);
            }));
        if (composeStream > 0)
            options.Add(new("合并当前流到主谱", () => MergeStreamToMain(composeStream)));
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
        public void ChooseSkin() => PickAsset("image", SetSkin);
        void SetSkin(string name)
        {
            if (!MajdataCore.SlidePathParser.IsSkinPathUsable(name, out var usable))
                throw new FormatException("贴图路径包含不支持的字符");
            app.extensionSkin = usable;
        }
        public void ChooseEvent(double when, int category, string? name)
        {
            var list = items.Where(x => name == null ? x.Group == (category < 0 ? group : category) : x.Name == name).ToArray();
            void Choose(Entry entry)
            {
                if (app.page == 3 && entry.Group is >= 1 and <= 4) app.AddEffect(entry.Name, entry.Variants[0], when);
                else app.Input(entry.Label, entry.Variants[0], value =>
                {
                    var text = AlphaEditing.Write(app.body, app.chart, when, 0, value.Trim());
                    app.Commit(text);
                });
            }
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
            if (app.extensionTool == AlphaTool.Skin)
            {
                app.Btn(app.extensionSkin == "" ? "选择单物件贴图" : app.extensionSkin, 18, 543, 238, ChooseSkin, true);
                app.Btn("路径", 262, 543, 80, () => app.Input("曲包内贴图路径", app.extensionSkin, SetSkin));
            }
        }
    }
}
