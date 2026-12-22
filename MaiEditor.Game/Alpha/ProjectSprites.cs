namespace MaiEditor;

public partial class Studio
{
    // 一次显示对应一个物件。按完整路径建立索引，不能把不同子目录下的同名文件混在一起。
    readonly Dictionary<string,List<Note>> spriteUses = new(StringComparer.Ordinal);

    void SpriteLibrary(string query = "", int first = 0)
    {
        const int size = 9;
        var matches = spriteUses.Where(p=>p.Key.Contains(query,StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p=>p.Value.Count).ThenBy(p=>p.Key,StringComparer.Ordinal).ToArray();
        List<Option> rows = [new("查找贴图…",() => Input("贴图路径或文件名",query,s=>SpriteLibrary(s.Trim())),query)];
        if (first>0) rows.Add(new("上一页",()=>SpriteLibrary(query,first-size)));
        foreach (var pair in matches.Skip(first).Take(size))
        {
            string path = pair.Key;
            string label = path.Length <= 22 ? path : "…"+path[^21..];
            rows.Add(new(label,()=>SpriteMenu(path,()=>SpriteLibrary(query,first)),pair.Value.Count+" 处"));
        }
        if (first+size<matches.Length) rows.Add(new("下一页",()=>SpriteLibrary(query,first+size)));
        if (query.Length>0) rows.Add(new("全部贴图",()=>SpriteLibrary()));
        ShowPopup($"贴图  ·  {matches.Length} 张  /  {matches.Sum(p=>p.Value.Count)} 处",rows,mouse);
    }

    void SpriteMenu(string path,Action? back=null)
    {
        var uses = spriteUses[path];
        var enabled = uses.Where(n=>LayerEnabled(n.Stream) && !LayerLocked(n.Stream)).ToArray();
        void Choose(int direction)
        {
            int i = focus == null ? -1 : Array.IndexOf(enabled,focus);
            if (direction!=0)
            {
                if (i>=0) i=(i+direction+enabled.Length)%enabled.Length;
                else if (direction>0)
                {
                    i=Array.FindIndex(enabled,n=>n.Time>=Time-.001);
                    if (i<0) i=0;
                }
                else
                {
                    i=Array.FindLastIndex(enabled,n=>n.Time<=Time+.001);
                    if (i<0) i=enabled.Length-1;
                }
            }
            ChooseStream(allStreams);
            tool = 0;
            zoneBrush = zoneRectangle = nodeEdit = false;
            quickOpen = true;
            if (direction==0) selected.UnionWith(enabled);
            else { selected.Add(enabled[i]); Seek(enabled[i].Time); }
            Msg(direction==0 ? $"已选 {enabled.Length} 处，跳过 {uses.Count-enabled.Length} 个隐藏或锁定物件" :
                $"{i+1} / {enabled.Length}    ·    {path}");
        }
        int streams = uses.Select(n=>n.Stream).Distinct().Count();
        List<Option> rows =
        [
            new("选择全部同图物件",enabled.Length>0 ? ()=>Choose(0) : null,$"{enabled.Length}/{uses.Count}"),
            new("定位下一处",enabled.Length>0 ? ()=>Choose(1) : null),
            new("定位上一处",enabled.Length>0 ? ()=>Choose(-1) : null)
        ];
        if (doc.IsProject)
        {
            rows.Add(new("查看同图合流结果",() =>
            {
                var build=doc.Compiled!;
                int count=uses.Select(n=>build.Allocation[n.Stream]).Distinct().Count();
                Msg($"同图 {uses.Count} 处    ·    占用 {streams} → {count} 条流    ·    已校验");
            },streams+" 流"));
            rows.Add(new("统一更换贴图…",enabled.Length==uses.Count ? () =>
                Input("同图 "+uses.Count+" 处 · 新贴图相对路径",path,value =>
                {
                    var current = doc.Reference!;
                    string source = ProjectEditing.ReplaceSprite(current,path,value);
                    var updated = AlphaCompiler.Expand(source,ProjectFirst,current.Difficulty,doc.Project!.Presets);
                    if (updated.Chart.Notes.Count!=current.Chart.Notes.Count ||
                        !updated.Chart.Notes.Select(n=>AlphaDecompiler.Texture(n.Raw)).SequenceEqual(
                            current.Chart.Notes.Select(n=>AlphaDecompiler.Texture(n.Raw)==path ? value.Trim() : AlphaDecompiler.Texture(n.Raw))))
                        throw new FormatException("部分引用来自宏，请在源码中更换贴图");
                    doc.ApplyProjectSource(updated);
                    ReloadChart(updated.Chart);
                    Msg($"已更换 {uses.Count} 处引用，保留各自时间与外观");
                }) : null,enabled.Length==uses.Count ? "保留别名" : "请先显示并解锁"));
        }
        rows.Add(new("‹   贴图列表",back ?? (()=>SpriteLibrary())));
        ShowPopup(path,rows,mouse);
    }
}
