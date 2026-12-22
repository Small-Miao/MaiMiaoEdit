namespace MaiEditor;

public partial class Studio
{
    bool layerPanel;
    bool LayersOpen => layerPanel && !InRoom && page == 1 && !compact && !full && session == null &&
        alphaDesk == null && extensionShelf == null;
    int layerScroll, soloLayer = -1, activeLayer = -1, layerLastClick = -1;
    double layerClickAt;
    string layerQuery = "";
    readonly HashSet<string> layerSelection = [];
    readonly List<(int Index,float Y)> layerHits = [];
    ProjectLayer[] projectLayers = [];
    int[] layerIndex = [];
    AlphaDifficulty? cachedDifficulty;
    Chart? layerChart;
    readonly Dictionary<string,(double Start,double End,int Count)> layerRanges = [];
    readonly HashSet<string> hiddenGroups = [];
    readonly Dictionary<int,string> standardLabels = [];
    readonly HashSet<int> standardLocks = [], standardHidden = [];

    void ResetLayers()
    {
        ResetProjectDesign();
        layerPanel = doc.IsProject && !InRoom;
        nodeEdit = zoneBrush = zoneRectangle = false;
        repeatOffset = -1;
        ReleaseProject(true);
        layerScroll = 0;
        layerQuery = "";
        activeLayer = soloLayer = layerLastClick = -1;
        showReferences = true;
        layerSelection.Clear();
        hiddenGroups.Clear();
        standardLabels.Clear();
        standardLocks.Clear();
        standardHidden.Clear();
        cachedDifficulty = null;
        layerChart = null;
    }

    void IndexLayers()
    {
        if (ReferenceEquals(layerChart,chart) && cachedDifficulty == doc.ProjectLevel) return;
        var activeId = projectLayers.ElementAtOrDefault(activeLayer)?.Id;
        var soloId = projectLayers.ElementAtOrDefault(soloLayer)?.Id;
        layerChart = chart;
        visibleLayerRows = null;
        cachedDifficulty = doc.ProjectLevel;
        int count = (chart.Alpha?.Streams.Length ?? 0) + 1;
        if (cachedDifficulty == null)
        {
            projectLayers = new ProjectLayer[count];
            for (int i = 0; i < count; i++)
                projectLayers[i] = new() { Id = i.ToString(), Name = standardLabels.GetValueOrDefault(i,StreamCaption(i)),
                    Role = i == 0 ? "main" : "overlay", Streams = [i], Locked = standardLocks.Contains(i),
                    Visible = !standardHidden.Contains(i), Color = i == 0 ? cyan : colours[1+(i-1)%6] };
        }
        else projectLayers = cachedDifficulty.Layers;
        hiddenGroups.Clear();
        foreach (var l in projectLayers)
            if (l.Collapsed && l.Group.Length > 0) hiddenGroups.Add(l.Group);
        layerIndex = new int[count];
        for (int i = 0; i < projectLayers.Length; i++)
            foreach (int stream in projectLayers[i].Streams)
                if (stream >= 0 && stream < count) layerIndex[stream] = i;
        layerRanges.Clear();
        spriteUses.Clear();
        foreach (var n in chart.Notes)
        {
            if (AlphaDecompiler.Texture(n.Raw) is { } path)
            {
                if (!spriteUses.TryGetValue(path,out var uses)) spriteUses[path] = uses = [];
                uses.Add(n);
            }
            var id = projectLayers[layerIndex[n.Stream]].Id;
            var (start,end,total) = layerRanges.GetValueOrDefault(id,(n.Time,n.End,0));
            layerRanges[id] = (Math.Min(start,n.Time),Math.Max(end,n.End),total+1);
        }
        layerSelection.RemoveWhere(id => !projectLayers.Any(l => l.Id == id));
        activeLayer = activeId == null ? -1 : Array.FindIndex(projectLayers,l=>l.Id==activeId);
        soloLayer = soloId == null ? -1 : Array.FindIndex(projectLayers,l=>l.Id==soloId);
    }

    int LayerNumber(int stream) => stream >= 0 && stream < layerIndex.Length ? layerIndex[stream] : 0;
    bool LayerLocked(int stream) => !InRoom && projectLayers.Length != 0 && projectLayers[LayerNumber(stream)].Locked;
    bool LayerEnabled(int stream)
    {
        if (InRoom || projectLayers.Length == 0) return true;
        int i = LayerNumber(stream);
        return (soloLayer == -1 || soloLayer == i) && projectLayers[i].Visible;
    }

    Chart? ProjectStreams()
    {
        IndexLayers();
        if (InRoom || soloLayer < 0 && projectLayers.All(l => l.Visible && !l.Locked) &&
            (composeStream < 0 || activeLayer < 0 || projectLayers[activeLayer].Streams.Length <= 1)) return null;
        int edit = Math.Max(0,composeStream);
        var result = AlphaEditing.ForNotes(chart,edit);
        if (ReferenceEquals(result,chart))
        {
            result = new() { Alpha = chart.Alpha };
            result.Cells.AddRange(chart.Cells);
            result.Tempos.AddRange(chart.Tempos);
        }
        result.Notes.Clear();
        bool group = activeLayer >= 0 && projectLayers[activeLayer].Streams[0] == composeStream;
        foreach (var n in chart.Notes)
            if (LayerEnabled(n.Stream) && (composeStream < 0 || (group ? LayerNumber(n.Stream) == activeLayer : n.Stream == edit)))
                result.Notes.Add(n);
        return result;
    }

    void ProjectTools()
    {
        if (InRoom || full || !CanNavigate()) { Msg("请先结束当前操作，离线编辑时可用"); return; }
#if !ANDROID
        if (Reviewing && !ReviewEditing) { Msg("审阅原稿只读"); return; }
#endif
        IndexLayers();
        foreach (var note in selected)
            layerSelection.Add(projectLayers[LayerNumber(note.Stream)].Id);
        int overlays = projectLayers.Count(l => l.Role != "main" && layerSelection.Contains(l.Id));
        var list = new List<Option>
        {
            new("打开图层面板",() => { OpenLayers(); SwitchDrawers(1,SwitchKind.Page); },$"{projectLayers.Length} 层"),
            new(doc.IsProject ? "编译选项" : "升级为 Alpha+ 工程",LayerOptions),
            new("优化全部叠加流",() => LayerMerge(false,true)),
            new("合并所选流",overlays > 0 ? () => LayerMerge(false) : null,$"已选 {overlays} 层"),
            new("合入主谱",overlays > 0 ? () => LayerMerge(true) : null),
            new("提取到独立图层",selected.Count > 0 ? ExtractLayer : null,$"{selected.Count} 个物件")
        };
        if (projectLayers.Length > 1) list.Add(new("按编号选择叠加流",() =>
            Input("图层编号 · 从 1 开始，多个编号用逗号分隔","1",raw =>
            {
                var ids = new HashSet<string>();
                foreach (string id in raw.Split([',','，',' '],StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!int.TryParse(id,out int index) || index < 1 || index >= projectLayers.Length)
                        throw new FormatException($"编号应在 1 至 {projectLayers.Length-1} 之间");
                    ids.Add(projectLayers[index].Id);
                }
                layerSelection.Clear();
                layerSelection.UnionWith(ids);
                LayerMenu(Array.FindIndex(projectLayers,l => ids.Contains(l.Id)) is int first && first>=0 ? first : 0);
            })));
        ShowPopup("图层与合流",list,new(172,40));
    }

    void OpenLayers()
    {
        layerPanel = true;
        IndexLayers();
    }

    void Upgrade()
    {
        if (InRoom) throw new InvalidOperationException("离开房间后才能升级为工程");
        if (doc.IsProject) return;
        double at = Time;
        doc.UpgradeProject();
        layerPanel = true;
        composeStream = allStreams;
        ReloadChart(doc.Reference?.Chart);
        Seek(at);
        Msg("已反编译为 Alpha+，保存后会生成 .mme");
    }

    void LayerChoose(int index)
    {
        if (index >= 0 && projectLayers[index].Locked) { Msg("此图层已锁定，可用 S 单独试听"); return; }
        if (index >= 0 && layerLastClick == index && Clock.CurrentTime - layerClickAt <= 360)
        {
            layerLastClick = -1;
            RenameLayer(index);
            return;
        }
        layerLastClick = index;
        layerClickAt = Clock.CurrentTime;
        activeLayer = index;
        if (soloLayer != index) soloLayer = -1;
        if (index < 0) layerSelection.Clear();
        if (index >= 0 && !projectLayers[index].Visible) LayerUpdate(index,l => l with { Visible = true });
        ChooseStream(index < 0 ? allStreams : projectLayers[index].Streams[0]);
    }

    void LayerUpdate(int index,Func<ProjectLayer,ProjectLayer> update)
    {
        var layer = projectLayers[index];
        var next = update(layer);
        if (doc.IsProject) doc.ChangeLayer(layer.Id,_ => next);
        else
        {
            standardLabels[index] = next.Name;
            if (next.Visible) standardHidden.Remove(index); else standardHidden.Add(index);
            if (next.Locked) standardLocks.Add(index); else standardLocks.Remove(index);
        }
        if (!next.Visible && soloLayer == index) soloLayer = -1;
        layerChart = null;
        PrepareStream();
        selected.RemoveWhere(n => LayerLocked(n.Stream) || !LayerEnabled(n.Stream));
        saveAt = Clock.CurrentTime + 800;
    }

    void RenameLayer(int i) => Input("图层名称",projectLayers[i].Name,
        value => LayerUpdate(i,l => l with { Name = ProjectEditing.Name(value) }));

    void NewLayer()
    {
        if (!doc.IsProject) { AddStream(); return; }
        var source = doc.Reference!.Difficulty.Source;
        int count = projectLayers.Length;
        Input("新增图层","图层 " + count,value =>
        {
            doc.ApplyProjectSource(ProjectEditing.CreateLayer(source,value));
            ReloadChart(doc.Reference?.Chart);
            IndexLayers();
            layerScroll = Math.Max(0,projectLayers.Length-6);
            LayerChoose(projectLayers.Length-1);
        });
    }

    void LayerMerge(bool main, bool all = false)
    {
        var ids = all ? null : projectLayers.Where(l => layerSelection.Contains(l.Id))
            .SelectMany(l => l.Streams).Where(i => i > 0).ToHashSet();
        if (!all && (ids == null || ids.Count == 0)) throw new FormatException("请勾选附加图层");
        if (projectLayers.Any(l => l.Locked && (all || l.Role == "main" || layerSelection.Contains(l.Id))))
            throw new FormatException("请先解锁待合并的图层");
        var settings = doc.Project?.CompileOptions ?? new();
        var result = ProjectEditing.Optimize(body,(double)doc.FirstMilliseconds(doc.Level),ids,main,
            settings with { PackStreams = true });
        if (result.PhysicalStreams >= result.OriginalStreams)
        {
            Msg(result.Notice.Length > 0 ? result.Notice : "没有能安全合并的流，已保留当前谱面");
            return;
        }
        string summary = $"已通过校验    {result.OriginalStreams} → {result.PhysicalStreams} 条叠加流";
        Confirm("应用合流结果",summary + (doc.IsProject ? "。将从新谱重建图层和宏，可撤销。" : "。保留标准谱格式，可撤销。"),"合并",() =>
        {
            if (doc.IsProject) doc.ReplaceFromStandard(result.Text);
            else doc.Set(doc.Key,result.Text);
            ResetLayers();
            composeStream = allStreams;
            layerPanel = true;
            Reload();
            Msg(summary);
        },accent:cyan);
    }

    void ExtractLayer()
    {
        if (selected.Any(n => LayerLocked(n.Stream))) throw new FormatException("请先解锁图层");
        var next = ProjectEditing.Extract(body,(double)doc.FirstMilliseconds(doc.Level),selected);
        if (doc.IsProject) doc.ReplaceFromStandard(next,true);
        else doc.Set(doc.Key,next);
        layerPanel = true;
        Reload();
        IndexLayers();
        LayerChoose(LayerNumber(1));
        Msg("已提取物件及关联的动态外观");
    }

    void LayerOptions()
    {
        if (!doc.IsProject) { Upgrade(); return; }
        var opts = doc.Project!.CompileOptions;
        bool pack = opts.PackStreams, noise = opts.TypeLiftNoise, single = opts.TypeLiftSingleType, global = opts.KeepGlobalLayerSeparate;
        bool recover = doc.Reference?.Difficulty.PreviousSource is { Length: > 0 };
        var d = Popup("Alpha+ 编译选项",660,recover ? 526 : 466);
        if (recover) d.Button("恢复上次重建前的源码",30,363,235,40,() =>
        {
            doc.RestoreProjectSource();
            d.Close();
            ReloadChart(doc.Reference!.Chart);
            Msg("已恢复上一版 Alpha+，可撤销");
        });
        d.Caption("只采纳通过回读校验的合并结果。原始图层始终保存在 .mme。",30,113,16,muted);
        d.Check("保存时合并兼容叠加流",30,147,570,() => pack,v => pack=v);
        d.Check("将安全的噪域写入主谱",30,199,570,() => noise,v => noise=v);
        d.Check("按类型合并其它单类型层",30,251,570,() => single,v => single=v);
        d.Check("独立保留全局演出轨",30,303,570,() => global,v => global=v);
        d.Actions("应用",() =>
        {
            doc.ConfigureProject(new(pack,noise,single,global));
            d.Close();
            saveAt = Clock.CurrentTime + 800;
            Msg("编译选项已更新");
        });
    }

    void LayerMenu(int index)
    {
        var l = projectLayers[index];
        if (!layerSelection.Contains(l.Id))
        {
            layerSelection.Clear();
            layerSelection.Add(l.Id);
        }
        var ids = layerSelection.ToArray();
        List<Option> rows = [new("重命名",() => RenameLayer(index)),new("合并所选图层",() => LayerMerge(false)),
            new("合入主谱",() => LayerMerge(true)),new("优化全部叠加流",() => LayerMerge(false,true))];
        if (doc.IsProject)
        {
            rows.Insert(1,new("图层色标",() => Input("色标 · RRGGBB",l.Color,value =>
                LayerUpdate(index,item => item with {Color=value.TrimStart('#').ToUpperInvariant()})),l.Color));
            rows.Add(new("编组",() => Input("组名 · 留空取消",l.Group,name =>
            {
                doc.GroupLayers(ids,name.Trim());
                layerChart = null;
                PrepareStream();
            })));
            rows.Add(new("批量平移",() => NumberDialog("图层平移 · 拍",1,delta =>
            {
                doc.ApplyProjectSource(ProjectEditing.OffsetLayers(doc.Reference!.Difficulty,ids,delta));
                ReloadChart(doc.Reference?.Chart);
            })));
            rows.Add(new("编译后的物理流",() =>
            {
                var result = doc.Compiled!;
                ShowPopup(result.Summary,projectLayers.Where(x => ids.Contains(x.Id)).Select(x =>
                    new Option(x.Name,null,string.Join(" · ",x.Streams.Select(i => result.Allocation[i]).Distinct().Take(8)))),mouse);
            }));
            var patterns = doc.ProjectLevel!.Patterns.Where(p => p.Name == "@repeat" && p.Source >= l.Source &&
                p.Source + p.Length <= l.Source+l.Length).ToArray();
            if (patterns.Length > 0) rows.Insert(2,new("编辑重复图案",() =>
            {
                if (patterns.Length == 1) EditPattern(patterns[0]);
                else ShowPopup("选择图案",patterns.Select(p => new Option(Chart.Number(p.Beat)+" 拍",() => EditPattern(p),p.Raw)),mouse);
            }));
            rows.Add(new("编译选项",LayerOptions));
        }
        else rows.Add(new("升级为 Alpha+ 工程",Upgrade));
        ShowPopup("图层  ·  已选 " + ids.Length,rows,mouse);
    }

    string layerFilter = "";
    List<(int Index,string Group)>? visibleLayerRows;

    void DrawLayers()
    {
        IndexLayers();
        Panel(0,240,"图层");
        Btn("物件工具",126,128,98,() => layerPanel = false,false,34,cyan,15);
        Btn("全显",12,179,62,() =>
        {
            if (doc.IsProject) doc.ShowAllLayers();
            standardHidden.Clear();
            showReferences = true;
            layerChart = null;
            IndexLayers();
            LayerChoose(-1);
        },composeStream == allStreams && soloLayer < 0,32,cyan,14);
        Btn("+ 新建",80,179,66,NewLayer,false,32,cyan,14);
        Btn("优化流",152,179,76,() => LayerMerge(false,true),false,32,gold,14);
        Btn(layerQuery.Length == 0 ? "筛选图层或分组" : layerQuery,12,218,173,
            () => Input("筛选图层",layerQuery,s => { layerQuery = s.Trim(); layerScroll = 0; }),false,30,cyan,13);
        Btn("×",191,218,37,() => {layerQuery = ""; layerScroll = 0;},false,30,cyan,15);
        int rows = 8;
        const int height = 54, top = 258;
        if (visibleLayerRows == null || layerFilter != layerQuery)
        {
            visibleLayerRows = [];
            layerFilter = layerQuery;
            string last = "";
            foreach (var pair in projectLayers.Select((l,i) => (l,i))
                         .Where(x => x.l.Name.Contains(layerQuery,StringComparison.OrdinalIgnoreCase) ||
                                     x.l.Group.Contains(layerQuery,StringComparison.OrdinalIgnoreCase))
                         .OrderBy(x => x.i == 0 ? 0 : 1).ThenBy(x => x.l.Group,StringComparer.Ordinal))
            {
                if (pair.l.Group != last && pair.l.Group.Length > 0) visibleLayerRows.Add((-1,pair.l.Group));
                last = pair.l.Group;
                if (last.Length == 0 || !hiddenGroups.Contains(last)) visibleLayerRows.Add((pair.i,last));
            }
        }
        var list = visibleLayerRows;
        layerScroll = Math.Clamp(layerScroll,0,Math.Max(0,list.Count - rows));
        layerHits.Clear();
        for (int k = 0; k < rows && k+layerScroll < list.Count;k++)
        {
            var (index,group) = list[k+layerScroll];
            float y = top + height*k;
            if (index < 0)
            {
                Btn((hiddenGroups.Contains(group) ? "›   " : "⌄   ") + group,12,y+7,202,() =>
                {
                    visibleLayerRows = null;
                    doc.CollapseGroup(group,!hiddenGroups.Contains(group));
                    saveAt = Clock.CurrentTime + 800;
                },false,35,cyan,15);
                continue;
            }
            var l = projectLayers[index];
            var span = layerRanges.GetValueOrDefault(l.Id);
            bool active = activeLayer == index;
            Box(10,y,208,49,active ? EditorTheme.Selected : EditorTheme.Input,1,6);
            Box(10,y+6,3,37,l.Color);
            layerHits.Add((index,y+shiftY));
            bool chosen = layerSelection.Contains(l.Id);
            Box(19,y+9,13,13,chosen ? cyan : EditorTheme.Hover,1,3);
            Hit(14,y,22,29,() => { if(!layerSelection.Add(l.Id)) layerSelection.Remove(l.Id); });
            Label(l.Name,39,y+15,14,active ? l.Color : bright,true,max:114);
            Label(span.Count.ToString(),205,y+15,13,muted,true,true,32);
            Hit(36,y,180,26,() => LayerChoose(index));
            double total = Math.Max(1,Duration);
            Box(19,y+35,68,3,line);
            Box(19+68*(float)Math.Clamp(span.Start/total,0,.94),y+35,
                Math.Clamp(68*(float)((span.End-span.Start)/total),3,68),3,l.Color);
            Hit(15,y+26,72,22,() => Seek(span.Start));
            Btn(l.Visible ? "显" : "隐",94,y+25,28,() => LayerUpdate(index,item => item with { Visible = !item.Visible }),l.Visible,21,cyan,12);
            Btn("S",125,y+25,28,() =>
            {
                if (!l.Visible) LayerUpdate(index,item => item with { Visible = true });
                soloLayer = soloLayer == index ? -1 : index;
                activeLayer = soloLayer;
                ChooseStream(soloLayer < 0 ? allStreams : l.Streams[0]);
            },soloLayer == index,21,gold,12);
            Btn(l.Locked ? "锁" : "开",156,y+25,28,() => LayerUpdate(index,item => item with { Locked = !item.Locked }),l.Locked,21,gold,12);
            Btn("···",187,y+25,28,() => LayerMenu(index),false,21,cyan,12);
        }
        if (list.Count == 0) Label("没有匹配的图层",119,299,15,muted,true,true);
        ListScrollbar(220,top,rows*height-5,list.Count,rows,layerScroll,value => layerScroll = value);
        Label($"{projectLayers.Length} 层  ·  已选 {layerSelection.Count}",14,711,14,muted,true);
        if (spriteUses.Count > 0)
            Btn("贴图  "+spriteUses.Count,126,695,102,() => SpriteLibrary(),false,30,cyan,14);
        Btn(showReferences ? "淡显其他层" : "仅看本层",12,731,110,() => showReferences = !showReferences,showReferences,34,cyan,14);
        Btn("已选操作",128,731,100,() => LayerMenu(Math.Max(0,Array.FindIndex(projectLayers,l => layerSelection.Contains(l.Id)))),false,34,cyan,14);
        Btn(doc.IsProject ? "Alpha+   /   编译选项" : "升级为 Alpha+ 工程",12,779,216,LayerOptions,!doc.IsProject,38,cyan);
    }
}
