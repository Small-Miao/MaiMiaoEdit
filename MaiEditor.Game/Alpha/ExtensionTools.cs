using MajdataCore;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Sprites;

namespace MaiEditor;

public partial class Studio
{
    AlphaWorkbench? extensionShelf;
    AlphaTool extensionTool;
    string extensionShape = "-", extensionSkin = "";
    int extensionTarget;
    readonly List<AlphaAnchor> extensionPoints = [];
    double extensionTime;
    bool DrawingExtension => extensionShelf != null && extensionPoints.Count > 0;

    void OpenExtensions()
    {
        if (modal || pending.Active || session != null || full || page != 1 || extensionShelf != null) return;
        if (chart.Errors.Count > 0) { ShowEditorAt(chart.Errors[0].Position); return; }
        if (ObjectDrag) ClearObjectDrag();
        if (Playing) Toggle();
        compact = false;
        ClosePopup();
        ResetPicks();
        selected.Clear();
        ResetDrawing();
        extensionShelf = new AlphaWorkbench(this, true);
        extensionShelf.SelectTool(extensionTool);
    }

    void CloseExtensions(bool swap = false)
    {
        if (extensionShelf == null) return;
        extensionShelf.CloseShelf(swap);
        extensionShelf = null;
        ClearExtensionStroke();
        tool = 0;
    }

    void SyncExtensions()
    {
        if (extensionShelf == null) return;
        if (page != 1 || compact || full || welcome != null || session != null || alphaDesk != null)
            CloseExtensions(alphaDesk != null);
        else
        {
            extensionShelf.Layout();
            extensionShelf.ToolPanel();
        }
    }

    void PickLocalAsset(FileModeChoice mode, Action<string> apply)
    {
        if (string.IsNullOrEmpty(alphaFolder)) throw new FormatException("请先保存谱面到曲包文件夹");
        Browse(mode, path =>
        {
            string local = Path.GetRelativePath(alphaFolder, path).Replace('\\', '/');
            if (AlphaAssets.Resolve(alphaFolder, local, Path.GetExtension(path)) == null)
                throw new FormatException("请选择当前曲包内的文件");
            apply(local);
        });
    }

    sealed partial class AlphaWorkbench
    {
        string? toolState;
        OsuSpriteText? strokeLabel;

        public void SelectTool(AlphaTool choice)
        {
            app.ClearExtensionStroke();
            app.extensionTool = choice;
            app.extensionTarget = 0;
            app.extensionShape = choice switch
            {
                AlphaTool.Orbit => "P", AlphaTool.Reverse => "rp", AlphaTool.Loops => ">>",
                AlphaTool.Code => "自动", _ => "-"
            };
            app.selected.Clear();
            app.tool = choice switch
            {
                AlphaTool.DHold => 2, AlphaTool.Noise => 5, AlphaTool.Radius => 4,
                _ => AlphaStroke.IsPath(choice) ? 3 : 1
            };
            group = 0;
            var entry = items[(int)choice];
            title = entry.Name;
            isNote = true;
            toolState = null;
            Library();
            ToolPanel();
        }

        public void ChooseSkin() => app.PickLocalAsset(FileModeChoice.NoteSkin, name =>
        {
            if (!SlidePathParser.IsSkinPathUsable(name, out var usable)) throw new FormatException("贴图路径包含不支持的字符");
            app.extensionSkin = usable;
        });

        void SetTool(Entry item)
        {
            int index = Array.IndexOf(items, item);
            if (index >= 0 && item.Group == 0) SelectTool((AlphaTool)index);
        }

        public void ToolPanel()
        {
            var choice = app.extensionTool;
            bool path = AlphaStroke.IsPath(choice);
            int count = app.extensionPoints.Count;
            var selected = app.focus;
            var mode = app.extensionTarget;
            string shape = app.extensionShape;
            string duration = path ? app.slideLength : app.length;
            string flags = app.ModifiersForPlacement.Head, rail = app.ModifiersForPlacement.Path;
            string caption = app.extensionPreview?.Raw ?? (count > 0 ? AlphaStroke.Next(choice, count) : selected?.Raw ?? "");
            if (strokeLabel != null) strokeLabel.Text = Short(caption, 44);
            string key = $"{title}:{count}:{mode}:{shape}:{duration}:{flags}:{rail}:{app.extensionSkin}:{selected?.Position}:{selected?.Raw}";
            if (key == toolState) return;
            toolState = key;
            right.Clear();
            dialog.Status.Text = "";
            right.Add(Block(0, 0, 360, app.workHeight, SidebarColour));
            right.Add(Block(0, 0, 360, 61, EditorTheme.Heading));
            Text(right, items[(int)choice].Label, 18, 30, 22, bright, true, 228);
            ActionButton(right, "", 306, 10, 42, 41, () => app.CloseExtensions(), muted, icon: FontAwesome.Solid.Times);
            Text(right, path ? count == 0 ? "选择起点" : AlphaStroke.Next(choice, count) : title, 18, 91, 18, cyan, true, 182);
            int y = 126;
            void Options(string[] choices, int columns, string active, Action<int> choose)
            {
                int width = 330 / columns;
                for (int i = 0; i < choices.Length; i++)
                {
                    int index = i;
                    bool on = active == choices[i];
                    ActionButton(right, choices[i], 16 + i % columns * width, y + i / columns * 43, width - 5, 38,
                        () => { choose(index); ToolPanel(); }, on ? cyan : muted, on, 17);
                }
                y += 43 * ((choices.Length + columns - 1) / columns) + 12;
            }
            if (path && choice != AlphaTool.Loops || choice == AlphaTool.Skin)
            {
                string[] kinds = ["自动", "按键", "D 键", "触摸"];
                Options(kinds, 4, kinds[mode], i => app.extensionTarget = i);
            }
            if (path)
            {
                string[] shapes = choice switch
                {
                    AlphaTool.Orbit => ["P", "Q"], AlphaTool.Reverse => ["rp", "rq"],
                    AlphaTool.Loops => [">>", "<<", ">>>", "<<<"],
                    AlphaTool.Code => ["自动", "A", "B", "C", "P", "Q"],
                    _ => ["-", ">", "<", "^", "v", "p", "q", "pp", "qq", "s", "z", "w"]
                };
                Options(shapes, Math.Min(shapes.Length, 6), shape, i => app.extensionShape = shapes[i]);
            }
            if (path || choice is AlphaTool.DHold or AlphaTool.Noise)
            {
                var target = count == 0 && selected != null && (path ? selected.Slides.Count > 0 : selected.IsHold || selected.Noise) ? selected : null;
                string label = path ? "节拍与时长" : "持续时间";
                if (target != null) label += $"    {target.End - target.Time:0.##} ms";
                else label += "    [" + duration + "]";
                ActionButton(right, label, 16, y, 326, 42, () => app.DurationDialog(target, path), cyan, true, 17);
                y += 58;
            }
            if (choice == AlphaTool.Skin)
            {
                ActionButton(right, app.extensionSkin == "" ? "选择曲包贴图" : Path.GetFileName(app.extensionSkin),
                    16, y, 326, 45, ChooseSkin, cyan, true, 17);
                y += 63;
            }
            if (choice == AlphaTool.Noise)
            {
                ActionButton(right, app.noiseBrushMode ? "噪域笔刷  ·  开" : "噪域笔刷  ·  关", 16, y, 326, 36, () =>
                {
                    app.noiseBrushMode = !app.noiseBrushMode;
                    toolState = null;
                    ToolPanel();
                }, app.noiseBrushMode ? gold : cyan, app.noiseBrushMode, 15);
                y += 44;
                ActionButton(right, "全外圈 D", 16, y, 105, 34, () => app.PlaceNoiseRingPreset("D"), cyan, false, 14);
                ActionButton(right, "全中圈 E", 126, y, 105, 34, () => app.PlaceNoiseRingPreset("E"), cyan, false, 14);
                ActionButton(right, "扫圈 ×8", 236, y, 106, 34, () => app.PlaceNoiseSweepPreset(), gold, false, 14);
                y += 44;
            }
            if (choice != AlphaTool.Noise)
            {
                foreach (var pair in new[] { (Cmd.Break, "Break"), (Cmd.Ex, "EX") }.Select((v, i) => (v, i)))
                {
                    var (id, text) = pair.v;
                    bool active = (selected?.Flags ?? flags).Contains(flagCommands[id]);
                    ActionButton(right, app.Caption(text, id), 16 + pair.i * 165, y, 160, 38, () => app.RunCommand(id),
                        active ? gold : muted, active, 16);
                }
                y += 48;
            }
            if (path && choice != AlphaTool.Borrow)
            {
                ActionButton(right, "轨迹 Break", 16, y, 160, 38, () => app.RunCommand(Cmd.PathBreak), rail.Contains('b') ? gold : muted, rail.Contains('b'));
                ActionButton(right, "轨迹 Mine", 181, y, 160, 38, () => app.RunCommand(Cmd.PathMine), rail.Contains('m') ? cyan : muted, rail.Contains('m'));
            }
            right.Add(Block(18, 493, 324, 1, line));
            Text(right, count > 0 ? "节点    " + count : selected != null ? "已放置" : "Simai", 18, 525, 16, muted, true);
            right.Add(strokeLabel = UiText(Short(caption, 44), 18, 560, 18, cyan, true, 322));
            if (path && count > 0)
            {
                ActionButton(right, "撤点", 16, 593, 157, 40, app.UndoExtensionPoint, muted, true, 17);
                ActionButton(right, "取消   Esc", 182, 593, 160, 40, app.ClearExtensionStroke, muted, true, 17);
                Solid(right, "完成   Enter", 16, 666, 326, 44, () => app.FinishExtension(),
                    AlphaStroke.Complete(choice, count) ? cyan : null);
            }
            else
            {
                if (selected != null)
                {
                    ActionButton(right, "编辑节点", 16, 593, 157, 40, () => app.ShowAlpha(note: selected), cyan, true);
                    ActionButton(right, "删除", 182, 593, 160, 40, () => app.RunCommand(Cmd.Delete), warning, true);
                }
                Solid(right, "标准物件   Esc", 16, 666, 326, 44, () => app.CloseExtensions());
            }
        }
    }
}
