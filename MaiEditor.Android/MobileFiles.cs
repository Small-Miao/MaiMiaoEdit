using Android.App;
using MaiEditor.Collaboration;
using Android.Content;
using Android.Provider;
using System.Text;
using System.Threading.Tasks;
using Uri = Android.Net.Uri;

namespace MaiEditor;

public sealed partial class MainActivity
{
    const int fileRequest = 1731;
    Action<Uri?>? result;
    internal void Choose(Intent intent, Action<Uri?> complete, Action<Exception> fail) => RunOnUiThread(() =>
    {
        if (result != null) return;
        result = complete;
        try { StartActivityForResult(intent, fileRequest); }
        catch (Exception ex)
        {
            result = null;
            fail(ex);
        }
    });

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != fileRequest)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            return;
        }
        var callback = result;
        result = null;
        callback?.Invoke(resultCode == Result.Ok ? data?.Data : null);
    }
}

public partial class Studio
{
    internal MainActivity MobileHost { get; init; } = null!;
    static string Projects => Path.Combine(data, "projects");
    static string NewFolder() => Path.Combine(Projects, Guid.NewGuid().ToString("N"));
    string ProjectFolder()
    {
        foreach (var file in new[] { doc.Path, audioFile, imagePath, moviePath })
            if (file?.StartsWith(Projects + Path.DirectorySeparatorChar, StringComparison.Ordinal) == true)
                return Path.GetDirectoryName(file)!;
        return NewFolder();
    }

    void WithPicker(Intent intent, Func<ContentResolver, Uri, Action> work)
    {
        void Fail(Exception ex) => Scheduler.Add(() =>
        {
            var d = Popup("文件操作失败", 640, 265);
            d.Caption(ex.Message, 30, 119, 17, bright).MaxWidth = 580;
            d.Button("关闭", 475, 190, 135, 44, d.Close, true);
        });
        MobileHost.Choose(intent, uri =>
        {
            if (uri == null) return;
            var resolver = MobileHost.ContentResolver!;
            Scheduler.Add(() => Msg("正在处理文件…"));
            Task.Run(() =>
            {
                try
                {
                    var complete = work(resolver, uri);
                    Scheduler.Add(() =>
                    {
                        try { complete(); }
                        catch (Exception ex) { Fail(ex); }
                    });
                }
                catch (Exception ex) { Fail(ex); }
            });
        }, Fail);
    }

    void Browse(FileModeChoice mode, Action<string> apply)
    {
        var root = alphaFolder;
        if (root == null || Path.GetDirectoryName(root) != Projects ||
            (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new FormatException("请先保存到应用内项目");
        var current = doc;
        var text = doc.Text;
        int level = doc.Level;
        var desk = alphaDesk;
        var shelf = extensionShelf;
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(mode switch
        {
            FileModeChoice.NoteSkin => "image/*",
            FileModeChoice.AlphaAudio => "audio/*",
            _ => "*/*"
        });
        WithPicker(intent, (resolver, uri) =>
        {
            using var row = resolver.Query(uri, ["_display_name"], null, null, null);
            string name = (row?.MoveToFirst() == true ? row.GetString(0) : uri.LastPathSegment) ?? "";
            using var input = resolver.OpenInputStream(uri) ?? throw new IOException("无法读取所选素材");
            string path = MobileAlpha.Import(root, name, mode, input);
            return () =>
            {
                if (current != doc || text != doc.Text || level != doc.Level ||
                    alphaFolder != root || desk != alphaDesk || shelf != extensionShelf)
                {
                    Msg("编辑位置已变更，素材已复制到原项目，未修改谱面");
                    return;
                }
                apply(path);
                Msg("已载入  Alpha/" + name);
            };
        });
    }

    void OpenDialog(int kind = 0)
    {
        if (kind != 0)
        {
            ImportFile(kind, ProjectFolder());
            return;
        }
        var d = Popup("导入项目", 670, 285);
        d.Caption("可选 .maiz 曲包、单个谱面或含 maidata.txt 的项目目录。", 30, 110, 19, bright);
        d.Caption("在应用内编辑副本。工程包与项目目录会一起载入 .mme。", 30, 151, 17, muted);
        d.Button("打开曲包或谱面", 30, 204, 270, 50, () => { d.Close(); ImportFile(0, NewFolder()); });
        d.Button("选择谱面文件夹", 318, 204, 322, 50, () =>
        {
            d.Close();
            WithPicker(new Intent(Intent.ActionOpenDocumentTree), (resolver, tree) =>
            {
                string dir = NewFolder();
                var children = DocumentsContract.BuildChildDocumentsUriUsingTree(tree, DocumentsContract.GetTreeDocumentId(tree)!)!;
                using var rows = resolver.Query(children, ["document_id", "_display_name"], null, null, null);
                var files = new Dictionary<string, Uri>();
                while (rows?.MoveToNext() == true)
                {
                    string name = rows.GetString(1)?.ToLowerInvariant() ?? "";
                    if (name is "maidata.txt" or "maidata.mme" or "track.mp3" or "track.wav" or "track.ogg" or "track.flac"
                        or "bg.jpg" or "bg.jpeg" or "bg.png" or "cover.jpg" or "maidata.png"
                        || IsVideo(name) && Path.GetFileNameWithoutExtension(name) is "pv" or "bg" or "mv" && Path.GetFileName(name) == name)
                        files[name] = DocumentsContract.BuildDocumentUriUsingTree(tree, rows.GetString(0)!)!;
                }
                if (!files.ContainsKey("maidata.txt"))
                    throw new IOException("请直接选择包含 maidata.txt 的文件夹。");
                foreach (var file in files)
                    CopyDocument(resolver, file.Value, dir, file.Key);
                ImportAttachments(resolver,tree,dir);
                return () => Discard(() => Open(Path.Combine(dir, "maidata.txt")));
            });
        }, true);
    }

    static long CopyDocument(ContentResolver resolver, Uri uri, string dir, string name, long maximum = 0)
    {
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, name);
        string temp = target + ".part";
        try
        {
            using var source = resolver.OpenInputStream(uri) ?? throw new IOException("无法读取所选文件");
            if (maximum <= 0) maximum = name switch
            {
                ChartPackage.ChartName => ChartPackage.MaxChartBytes,
                CompanionStore.FileName => CompanionStore.MaxBytes,
                _ => MediaInfo.MaxBytes(IsVideo(name) ? MediaSlot.Video :
                    name.StartsWith("track.") ? MediaSlot.Music : MediaSlot.Background)
            };
            long size = 0;
            using (var output = File.Create(temp))
            {
                byte[] buffer = new byte[65536];
                int count;
                while ((count = source.Read(buffer,0,buffer.Length)) != 0)
                {
                    size += count;
                    if (size > maximum) throw new IOException("文件超过大小限制  " + name);
                    output.Write(buffer,0,count);
                }
            }
            File.Move(temp, target, true);
            return size;
        }
        finally { File.Delete(temp); }
    }

    void ImportFile(int kind, string dir)
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(kind switch { PictureFile => "image/*", MovieFile => "video/*", _ => "*/*" });
        var current = doc;
        WithPicker(intent, (resolver, uri) =>
        {
            using var row = resolver.Query(uri, ["_display_name"], null, null, null);
            string ext = Path.GetExtension(row?.MoveToFirst() == true ? row.GetString(0) : uri.LastPathSegment)?.ToLowerInvariant() ?? "";
            if (kind == 0 && ext == ChartPackage.Extension) return ImportPackage(resolver,uri);
            string name = kind switch
            {
                0 when ext == ".txt" => "maidata.txt",
                1 when ext is ".mp3" or ".wav" or ".ogg" or ".flac" => "track" + ext,
                PictureFile when ext is ".png" or ".jpeg" or ".jpg" => "bg" + ext,
                MovieFile when videoTypes.Contains(ext) => "pv" + ext,
                _ => throw new IOException(kind == 0 ? "请选择 .txt 谱面或 .maiz 曲包" :
                    kind == 1 ? "请选择音乐文件" : kind == MovieFile ? "请选择背景视频 PV" : "请选择背景图片 BG")
            };
            CopyDocument(resolver, uri, dir, name);
            string path = Path.Combine(dir, name);
            return () =>
            {
                if (kind == 0) Discard(() => Open(path));
                else if (current == doc)
                {
                    if (kind == 1) ChangeTrack(path);
                    else { SetBackdrop(kind == MovieFile, path); SetPreview(kind == MovieFile, true); }
                    Msg("已载入  " + name);
                }
            };
        });
    }

    void SaveDialog(bool copy)
    {
        if (!ReadyToSave()) return;
        string dir = ProjectFolder();
        Directory.CreateDirectory(dir);
        Save(doc.Path ?? Path.Combine(dir, "maidata.txt"));
        if (!copy) return;

        string snapshot = doc.SavedStandard;
        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("text/plain");
        intent.PutExtra(Intent.ExtraTitle, "maidata.txt");
        WithPicker(intent, (resolver, uri) =>
        {
            using var stream = resolver.OpenOutputStream(uri, "wt") ?? throw new IOException("无法写入文件");
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(snapshot);
            return () => Msg("已导出谱面");
        });
    }
}
