using Android.Content;
using Android.Provider;
using MaiEditor.Collaboration;
using Uri = Android.Net.Uri;

namespace MaiEditor;

public partial class Studio
{
    // 只查询用户选定目录下、被标准谱显式引用的素材。每级目录只向 SAF 查询一次。
    static void ImportAttachments(ContentResolver resolver,Uri tree,string folder)
    {
        var paths = AlphaPackage.Paths(AlphaPackage.References(File.ReadAllText(Path.Combine(folder,ChartPackage.ChartName))));
        if (paths.Count > AlphaPackage.MaxFiles) throw new IOException("引用的 Alpha 素材过多，请使用 .maiz 导入");
        var children = new Dictionary<string,Dictionary<string,string>>();
        string? Child(string parent,string name)
        {
            if (!children.TryGetValue(parent,out var files))
            {
                files = new(StringComparer.OrdinalIgnoreCase);
                var uri = DocumentsContract.BuildChildDocumentsUriUsingTree(tree,parent)!;
                using var rows = resolver.Query(uri,["document_id","_display_name"],null,null,null);
                while (rows?.MoveToNext() == true)
                {
                    string? node = rows.GetString(0), entry = rows.GetString(1);
                    if (!string.IsNullOrEmpty(node) && !string.IsNullOrEmpty(entry)) files.TryAdd(entry,node);
                }
                children.Add(parent,files);
            }
            return files.GetValueOrDefault(name);
        }
        long total = 0;
        foreach (string path in paths)
        {
            string dest = Path.Combine(folder,path);
            if (File.Exists(dest)) continue;
            string? id = DocumentsContract.GetTreeDocumentId(tree);
            foreach (string part in path.Split('/'))
            {
                if (id == null) break;
                id = Child(id,part);
            }
            if (id == null) continue;
            long maximum = Math.Min(AlphaPackage.MaxBytes-total,AlphaPackage.Limit(Path.GetExtension(path)));
            if (maximum <= 0) throw new IOException("Alpha 素材总量超出限制");
            total += CopyDocument(resolver,DocumentsContract.BuildDocumentUriUsingTree(tree,id)!,
                Path.GetDirectoryName(dest)!,Path.GetFileName(dest),maximum);
        }
    }

    Action ImportPackage(ContentResolver resolver,Uri source)
    {
        string name = Guid.NewGuid().ToString("N") + ChartPackage.Extension;
        string path = Path.Combine(Projects,name);
        try
        {
            CopyDocument(resolver,source,Projects,name,ChartPackage.MaxArchiveBytes);
            var preview = ChartPackage.Inspect(path);
            var item = ChartPackage.Import(path,Projects,preview.Digest,true,inspected:preview);
            var next=Document.Open(item.File);
            next.Level=item.Level;
            var parsed=next.Reference?.Chart ?? next.Read();
            var resolved=history.Resolve(item.File);
            return () => Discard(() =>
            {
                FinishOpen(resolved,next,parsed);
                Seek(item.Position);
                Msg(doc.IsProject ? "已导入 Alpha+ 工程包" : "已导入玩家谱面包");
            });
        }
        finally { File.Delete(path); }
    }

    void ExportPackageDialog()
    {
        if (!ReadyToSave()) return;
        var copy=doc.WorkCopy();
        RunJob("准备工程包",job =>
        {
            var files=copy.PrepareSave(job.Progress,job.Token);
            return ()=>MobileExport(files);
        });
    }

    void MobileExport(ProjectFiles files)
    {
        bool projectSource = false, includeMedia = true;
        var assets = new List<PackageAsset>();
        int missing = 0;
        foreach (string path in AlphaPackage.Paths(AlphaPackage.References(files.Standard)))
        {
            var source = AlphaAssets.Resolve(alphaFolder,path,Path.GetExtension(path));
            if (source != null) assets.Add(new(path,source) { SourceRoot = alphaFolder });
            else if (path is not ("Allerta-Regular.ttf" or "NotoSansSC-VF.ttf")) missing++;
        }
        var d = Popup("导出谱面包   ·   .maiz",690,390);
        d.Caption("默认生成玩家包。勾选工程源后，可在其他设备继续编辑图层与宏。",30,105,16);
        d.Check($"附带音乐、背景和 {assets.Count} 个 Alpha 素材",30,137,630,() => includeMedia,v => includeMedia=v);
        if (files.Companion != null)
            d.Check("附带 Alpha+ 工程源 .mme",30,195,630,() => projectSource,v => projectSource=v);
        d.Caption(missing == 0 ? "只分享有权分发的素材。原文件保持不变。" :
            $"有 {missing} 个引用的素材未找到，不会随包导出。",30,274,16,missing == 0 ? muted : gold);
        d.Actions("选择位置",() =>
        {
            string? Include(string? file) => includeMedia && File.Exists(file) ? file : null;
            var package = new ChartPackage(files.Standard,doc.Level,Time,Music:Include(audioFile),
                Background:Include(imagePath),Video:Include(moviePath),Alpha:includeMedia ? assets : null)
                { Companion = projectSource ? files.Companion : null, CompiledProject = files.Companion != null };
            d.Close();
            var intent = new Intent(Intent.ActionCreateDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("application/octet-stream");
            intent.PutExtra(Intent.ExtraTitle,projectSource ? "project.maiz" : "player.maiz");
            WithPicker(intent,(resolver,uri) =>
            {
                var file = Path.Combine(data,Guid.NewGuid().ToString("N") + ChartPackage.Extension);
                try
                {
                    package.Write(file);
                    using var input = File.OpenRead(file);
                    using var output = resolver.OpenOutputStream(uri,"wt") ?? throw new IOException("无法写入谱面包");
                    input.CopyTo(output);
                }
                finally { File.Delete(file); }
                return () => Msg(projectSource ? "已导出工程包" : "已导出玩家包");
            });
        });
    }
}
