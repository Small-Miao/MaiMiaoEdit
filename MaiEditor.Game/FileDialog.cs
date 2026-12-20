using System.Threading.Tasks;
using osuTK.Input;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    enum FileModeChoice
    {
        Chart, Audio, Background, Save, Baseline, Review, ExportReview, ExportPackage, NoteSkin, AlphaAudio, AlphaOverlay, AlphaFont
    }
    string? recentFolder;
    void OpenDialog(int kind = 0)
    {
        if (InRoom)
        {
            if (kind == 0) { RequireOffline(); return; }
            if (roomHost == null) { MediaDialog(); return; }
            Browse((FileModeChoice)kind, path => ChangeHostFile(kind, path));
            return;
        }
        Browse((FileModeChoice)kind);
    }
    void SaveDialog(bool copy)
    {
        if (chart.Errors.Count != 0)
            throw new FormatException("请修复语法错误后再保存");
        if (!copy && doc.Path != null)
            Save(doc.Path);
        else
            Browse(FileModeChoice.Save);
    }
    void Browse(FileModeChoice mode, Action<string>? useFile = null)
    {
        bool save = mode is FileModeChoice.Save or FileModeChoice.ExportReview or FileModeChoice.ExportPackage;
        string[] extensions = mode switch
        {
            FileModeChoice.AlphaFont => [".ttf", ".otf", ".ttc"],
            FileModeChoice.AlphaAudio => [".ogg", ".mp3", ".wav"],
            FileModeChoice.AlphaOverlay => [".mp4", ".png", ".jpg", ".jpeg"],
            FileModeChoice.NoteSkin => [".png", ".jpg", ".jpeg"],
            FileModeChoice.Background => [".png", ".jpg", ".jpeg", .. videoTypes],
            FileModeChoice.Audio => [.. ProjectSource.AudioExtensions],
            FileModeChoice.Save or FileModeChoice.Baseline => [".txt"],
            FileModeChoice.Review or FileModeChoice.ExportReview => [Collaboration.ReviewFile.Extension],
            FileModeChoice.ExportPackage => [Collaboration.ChartPackage.Extension],
            _ => [".txt", Collaboration.ChartPackage.Extension, Collaboration.ReviewFile.Extension, .. ProjectSource.AudioExtensions]
        };
        string heading = mode switch
        {
            FileModeChoice.AlphaFont => "选择字幕字体",
            FileModeChoice.AlphaAudio => "选择附加音轨",
            FileModeChoice.AlphaOverlay => "选择叠加图片或视频",
            FileModeChoice.NoteSkin => "选择单物件贴图",
            FileModeChoice.Background => "选择背景图片或视频",
            FileModeChoice.Audio => "载入音乐",
            FileModeChoice.Save => "另存为",
            FileModeChoice.Baseline => "选择旧版 maidata.txt",
            FileModeChoice.Review => "打开审阅包",
            FileModeChoice.ExportReview => "保存审阅包",
            FileModeChoice.ExportPackage => "导出谱面包",
            _ => "打开谱面、音乐或谱面包"
        };
        var d = Popup(heading, 1000, 798);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // 示例音轨保存在应用数据目录，不把这个目录当作用户的项目目录。
        string? musicFolder = InRoom && roomHost == null ? null : Path.GetDirectoryName(audioFile);
        var current = doc.Path != null ? Path.GetDirectoryName(Path.GetFullPath(doc.Path))
            : save && !string.Equals(musicFolder, data, StringComparison.OrdinalIgnoreCase) ? musicFolder : null;
        string folder = new[] { current, recentFolder, home, Environment.CurrentDirectory }.First(Directory.Exists)!;
        bool Supported(string file) => extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);
        var list = new Container { Position = new(195, 161), Size = new(775, 412), Masking = true, CornerRadius = 7 };
        d.Card.Add(list);
        var summary = d.Caption("", 195, 601);
        const int count = 10;
        int start = 0, version = 0;
        (string path, bool directory)[] entries = [];
        DialogField address = null!, name = null!;
        address = d.Field(folder, 30, 93, 698, () => Go(), "输入文件或文件夹路径");
        string suggested = mode == FileModeChoice.ExportPackage ? PackageName() :
            mode == FileModeChoice.ExportReview ? Path.GetFileName(review?.File) ?? "谱面审阅.maireview" :
            save ? Path.GetFileName(doc.Path) ?? "maidata.txt" : "";
        name = d.Field(suggested, 195, 642, 775, () => Choose(), "选择文件或输入完整路径");
        d.InitialFocus = save ? name : address;
        d.Caption("文件名", 30, 664, 18, bright, true);
        d.Caption(string.Join("    ", extensions).ToUpperInvariant(), 195, 703, 14);
        d.Button("转到", 740, 93, 86, 44, Go);
        d.Button("上一级", 838, 93, 132, 44, () => Read(Directory.GetParent(folder)?.FullName ?? folder));
        d.Actions(save ? "保存" : "打开", Choose);
        int nav = 161;
        void Place(string label, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            d.Button(label, 30, nav, 144, 40, () => Read(path));
            nav += 49;
        }
        Place("谱面目录", current ?? "");
        Place("主目录", home);
        Place("桌面", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Place("文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Place("下载", Path.Combine(home, "Downloads"));
        d.Button("此电脑", 30, nav, 144, 40, () => Read(""));
        if (save)
            d.Button("新建文件夹", 30, nav + 49, 144, 40, () => Input("新建文件夹", "", value =>
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim() is "." or ".." || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new FormatException("文件夹名称无效");
            Read(Directory.CreateDirectory(Path.Combine(folder, value)).FullName);
        }));
        d.Button("上一页", 741, 583, 107, 36, () => ScrollBy(-count));
        d.Button("下一页", 861, 583, 109, 36, () => ScrollBy(count));
        d.Scroll = dir => ScrollBy(dir * 3);
        d.Shortcut = e =>
        {
            if (e.Key == Key.PageDown)
                ScrollBy(count);
            if (e.Key == Key.PageUp)
                ScrollBy(-count);
            if (e.Key == Key.L && e.ControlPressed)
                d.Focus(address);
        };
        void ScrollBy(int amount)
        {
            int next = Math.Clamp(start + amount, 0, Math.Max(0, entries.Length - count));
            if (next == start)
                return;
            start = next;
            DrawRows();
        }
        void DrawRows()
        {
            list.Clear();
            summary.Text = entries.Length == 0 ? "此处没有匹配的文件" : $"{start + 1} – {Math.Min(start + count, entries.Length)}    /    {entries.Length}";
            int row = 0;
            foreach (var (path, isDir) in entries.Skip(start).Take(count))
            {
                var fill = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(!isDir && name.Text == Path.GetFileName(path) ? "41675A" : row % 2 == 0 ? "19211E" : "1D2622") };
                var item = new FileRow(fill)
                {
                    Size = new(775, 40),
                    Y = row++ * 41,
                    Children = [
                        fill,
                        new SpriteIcon{Position=new(16,11),Size=new(18),Icon=isDir?FontAwesome.Solid.Folder:FontAwesome.Solid.File,Colour=Col(isDir?gold:cyan)},
                        new OsuSpriteText{Position=new(48,20),Origin=Anchor.CentreLeft,Text=Path.GetFileName(path) is {Length:>0} leaf?leaf:path,Font=OsuFont.GetFont(size:18),MaxWidth=624,Colour=Col(bright)},
                        new OsuSpriteText{Position=new(754,20),Origin=Anchor.CentreRight,Text=isDir?"›":Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),Font=OsuFont.GetFont(size:16),Colour=Col(muted)}
                    ],
                    Action = () => d.Run(() =>
                    {
                        if (isDir)
                        {
                            Read(path);
                            return;
                        }
                        if (name.Text == Path.GetFileName(path) && !save)
                        {
                            Choose();
                            return;
                        }
                        name.Text = Path.GetFileName(path);
                        DrawRows();
                    })
                };
                ((SpriteText)item[2]).Truncate = true;
                list.Add(item);
            }
        }
        async void Read(string target)
        {
            int request = ++version;
            d.Status.Text = "正在读取目录…";
            try
            {
                var result = await Task.Run(() =>
                {
                    if (target == "")
                        return Directory.GetLogicalDrives().Select(x => (x, true)).ToArray();
                    return Directory.EnumerateDirectories(target).Order(StringComparer.CurrentCultureIgnoreCase).Select(x => (x, true))
                        .Concat(Directory.EnumerateFiles(target).Where(Supported).Order(StringComparer.CurrentCultureIgnoreCase).Select(x => (x, false))).ToArray();
                }).ConfigureAwait(false);
                Scheduler.Add(() =>
                {
                    if (request != version || !dialogs.Contains(d))
                        return;
                    if (target != "")
                    {
                        if (folder != target && !save)
                            name.Text = "";
                        address.Text = folder = target;
                    }
                    else
                        address.Text = "此电脑";
                    entries = result;
                    start = 0;
                    d.Status.Text = "";
                    DrawRows();
                });
            }
            catch (Exception ex)
            {
                Scheduler.Add(() => { if (request == version && dialogs.Contains(d)) d.Status.Text = ex.Message; });
            }
        }
        void Go()
        {
            string path = Path.GetFullPath(address.Text.Trim().Trim('"'), folder);
            if (File.Exists(path))
            {
                name.Text = path;
                Choose();
            }
            else
                Read(path);
        }
        void Choose()
        {
            var text = name.Text.Trim().Trim('"');
            if (text == "")
            {
                Go();
                return;
            }
            string path = Path.GetFullPath(text, folder);
            if (Directory.Exists(path))
            {
                Read(path);
                return;
            }
            if (save && !Path.HasExtension(path))
                path += extensions[0];
            if (!Supported(path))
                throw new FormatException("不支持此文件格式");
            if (!save && !File.Exists(path))
                throw new FileNotFoundException("找不到所选文件");
            bool package = mode == FileModeChoice.Chart && IsPackage(path);
            var source = mode == FileModeChoice.Chart && !package ? history.Resolve(path) : null;
            void Apply()
            {
                if (save && smoke && mode == FileModeChoice.Save)
                    throw new InvalidOperationException("界面测试不能写入谱面");
                if (package)
                    Scheduler.Add(() => Safe(() => Open(path)));
                else if (useFile != null)
                    useFile(path);
                else if (save)
                    Save(path);
                else if (mode == FileModeChoice.Background)
                {
                    Background(path);
                    ShowBackground(true);
                }
                else if (source != null)
                    Open(source);
                else
                    ChangeTrack(path);
                recentFolder = Path.GetDirectoryName(path);
            }
            if (save && File.Exists(path))
                Confirm("覆盖已有文件？", Path.GetFileName(path) + "  ·  覆盖前将自动备份。", "覆盖", Apply, d.Close);
            else if (source != null && UnsavedWork && (welcome != null || source.ChartFile != null))
                Confirm("放弃未保存的更改？", "打开 " + Path.GetFileName(source.ChartFile ?? path) + " 将替换当前谱面。", "放弃并打开", Apply, d.Close);
            else
            {
                Apply();
                d.Close();
            }
        }
        Read(folder);
    }

    sealed partial class FileRow(Fill fill) : ClickableContainer
    {
        protected override bool OnHover(osu.Framework.Input.Events.HoverEvent e)
        {
            fill.FadeColour(Col("36594D"), 90);
            return true;
        }
        protected override void OnHoverLost(osu.Framework.Input.Events.HoverLostEvent e) => fill.FadeColour(Col("1D2622"), 110);
    }
}
