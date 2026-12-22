using static MaiEditor.PlusSyntax;

namespace MaiEditor;

internal sealed partial class AlphaPlus
{
    // 图层插队、删除、调序后，锁定状态、颜色和跨轨预设必须跟着原图层。主谱和匿名流没有名称声明。
    void ReconcileLayers(AlphaDifficulty? previous)
    {
        if (previous == null || previous.Layers.Length == 0) return;
        var byId = previous.Layers.ToDictionary(l=>l.Id);
        var byName = previous.Layers.Where(l=>l.Id!="main").ToDictionary(l=>l.Name);
        var names = logical.Select(l=>l.Name).ToHashSet();
        var reserved = byId.Keys.Concat(logical.Select(l=>l.Id)).ToHashSet();
        var used = new HashSet<string>();
        bool changed = previous.Source != source;
        int serial = reserved.Count;
        for (int i=0;i<logical.Count;i++)
        {
            var layer = logical[i];
            bool named = i>0 && source.AsSpan(layer.Source).StartsWith("@layer");
            var saved = named ? byName.GetValueOrDefault(layer.Name) : byId.GetValueOrDefault(layer.Id);
            if (named && saved == null && previous.Layers.Length==logical.Count && !names.Contains(previous.Layers[i].Name))
                saved = previous.Layers[i]; // 原位改名
            if (saved == null || !used.Add(saved.Id))
            {
                if (!byId.ContainsKey(layer.Id) && used.Add(layer.Id)) continue;
                string fresh;
                do { fresh = "layer_"+(++serial); } while (!reserved.Add(fresh));
                used.Add(fresh);
                logical[i] = layer with { Id=fresh };
                continue;
            }
            string group = saved.Group, color = saved.Color;
            if (named && changed)
            {
                // F6 手改声明时优先使用源码，未改的字段继续保留工程中的显示设置。
                var prior = ProjectEditing.Header(previous.Source,saved);
                if (prior != null)
                {
                    var old = Options(prior.Value.Body);
                    var next = Options(ProjectEditing.Header(source,layer)!.Value.Body);
                    if (old.GetValueOrDefault("group") != next.GetValueOrDefault("group")) group = layer.Group;
                    if (old.GetValueOrDefault("labelcolor") != next.GetValueOrDefault("labelcolor")) color = layer.Color;
                }
            }
            logical[i] = layer with { Id = saved.Id, Name = named ? layer.Name : saved.Name,
                Group = group, Color = color, Visible = saved.Visible, Locked = saved.Locked, Collapsed = group == saved.Group && saved.Collapsed };
        }
    }
}

public static partial class ProjectEditing
{
    internal static (int Start,int Length,string Body)? Header(string text,ProjectLayer layer)
    {
        int p=layer.Source;
        if (layer.Role=="main" || (uint)p>=(uint)text.Length || !text.AsSpan(p).StartsWith("@layer")) return null;
        p+=6;
        Take(text,ref p,'"');
        Spaces(text,ref p);
        int start=p;
        var body=p<text.Length && text[p]=='[' ? Take(text,ref p,'[') : "";
        return (start,p-start,body);
    }

    // 面板与 F6 使用相同的分组及色标。仅改声明头，保留图层内容、其它选项和注释。
    internal static string WriteLabels(AlphaDifficulty prior,ProjectLayer[] layers)
    {
        List<Patch> edits=[];
        for (int i=0;i<layers.Length;i++)
        {
            var old=prior.Layers[i];
            var layer=layers[i];
            if (old.Group==layer.Group && old.Color==layer.Color || Header(prior.Source,old) is not { } header) continue;
            var options=Split(header.Body).ToList();
            void Set(string key,string value)
            {
                options.RemoveAll(v=>v.Split('=')[0].Trim().Equals(key,StringComparison.OrdinalIgnoreCase));
                if (value.Length>0) options.Add(key+"="+value);
            }
            if (layer.Group!=old.Group) Set("group",layer.Group.Length>0 ? "\"" + Name(layer.Group) + "\"" : "");
            if (layer.Color!=old.Color) Set("labelcolor",layer.Color);
            edits.Add(new(header.Start,header.Length,"["+string.Join(", ",options)+"]"));
        }
        return edits.Count==0 ? prior.Source : Replace(prior.Source,edits);
    }
}
