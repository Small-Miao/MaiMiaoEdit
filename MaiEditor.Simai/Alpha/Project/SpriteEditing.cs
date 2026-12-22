using MajdataCore;

namespace MaiEditor;

public static partial class AlphaDecompiler
{
    internal static bool ValidSpritePath(string path) =>
        path.Length is > 0 and <= 1024 && path.IndexOfAny(['"','[',']','\r','\n','<','>','*','@','|']) < 0 &&
        SlidePathParser.IsSkinPathUsable(path,out _);

    // 只替换解析器确认的物件路径。注释、字幕、借轨和 Touch 半径都保持原文。
    static string? ShareSprites(AlphaBuild build,Dictionary<string,string> names)
    {
        var source = build.Difficulty.Source;
        List<Patch> edits = [];
        foreach (var note in build.Chart.Notes)
        {
            if (Texture(note.Raw) is not { } path || !names.TryGetValue(path,out var alias) ||
                build.Map.ToSource(note.Position) is not { } link || link.Source.Kind=="object") continue;
            var span = link.Source;
            int at = source.AsSpan(span.Start,span.Length).IndexOf("~[" + path + "]");
            if (at >= 0) edits.Add(new(span.Start+at+2,path.Length,"$"+alias));
        }
        return edits.Count == 0 ? null : ProjectEditing.Replace(source,edits);
    }
}

public static partial class ProjectEditing
{
    public static string ReplaceSprite(AlphaBuild build,string path,string replacement)
    {
        replacement = replacement.Trim();
        if (!AlphaDecompiler.ValidSpritePath(replacement))
            throw new FormatException("请输入谱面目录内的 PNG 或 JPEG 贴图相对路径");
        var d = build.Difficulty;
        var source = d.Source;
        Dictionary<int,Patch> edits = [];
        foreach (var span in build.SpritePaths.Values)
            if (source.AsSpan(span.Start,span.Length).SequenceEqual(path))
                edits[span.Start] = new(span.Start,span.Length,replacement);

        foreach (var note in build.Chart.Notes)
        {
            if (AlphaDecompiler.Texture(note.Raw) != path) continue;
            if (build.Map.ToSource(note.Position) is not { } link)
                throw new FormatException("贴图物件缺少源码位置");
            var span = link.Source;
            if (d.Layers[span.Layer].Locked) throw new FormatException("请先解锁引用这张贴图的图层");
            int start = source.AsSpan(span.Start,span.Length).IndexOf("~[" + path + "]");
            if (start < 0) continue;
            int index = span.Start+start+2;
            edits[index] = new(index,path.Length,replacement);
        }
        if (edits.Count == 0) throw new FormatException("未找到可替换的贴图定义，请检查宏源码");
        return Replace(source,edits.Values);
    }
}
