using System.Threading.Tasks;
using osu.Framework.Input.Events;
using osuTK.Input;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.Containers;

namespace MaiEditor;

public partial class Studio
{
    enum FileModeChoice
    {
        Chart, Audio, Background = PictureFile, Video = MovieFile, Save, Baseline, Review, ExportReview, ExportPackage, NoteSkin, AlphaAudio, AlphaOverlay, AlphaFont, Osz, VideoProject, ExportMovie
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
        if (!ReadyToSave()) return;
        if (!copy && doc.Path != null)
            Save(doc.Path);
        else
            Browse(FileModeChoice.Save);
    }
    void Browse(FileModeChoice mode, Action<string>? useFile = null)
    {
        bool save = mode is FileModeChoice.Save or FileModeChoice.ExportReview or FileModeChoice.ExportPackage or FileModeChoice.ExportMovie;
        string[] extensions = mode switch
        {
            FileModeChoice.AlphaFont => [".ttf", ".otf", ".ttc"],
            FileModeChoice.AlphaAudio => [".ogg", ".mp3", ".wav"],
            FileModeChoice.AlphaOverlay => [".mp4", ".png", ".jpg", ".jpeg"],
            FileModeChoice.NoteSkin => [".png", ".jpg", ".jpeg"],
            FileModeChoice.Background => ProjectBackdrop.Pictures,
            FileModeChoice.Video or FileModeChoice.VideoProject => videoTypes,
            FileModeChoice.Osz => [".osz"],
            FileModeChoice.Audio => [.. ProjectSource.AudioExtensions],
            FileModeChoice.Save or FileModeChoice.Baseline => [".txt"],
            FileModeChoice.Review or FileModeChoice.ExportReview => [Collaboration.ReviewFile.Extension],
            FileModeChoice.ExportPackage => [Collaboration.ChartPackage.Extension],
            FileModeChoice.ExportMovie => [".mp4"],
            _ => [".txt", Collaboration.ChartPackage.Extension, Collaboration.ReviewFile.Extension, ".osz", .. ProjectSource.AudioExtensions, .. videoTypes]
        };
        string heading = mode switch
        {
            FileModeChoice.AlphaFont => Ui.Tr("选择字幕字体"),
            FileModeChoice.AlphaAudio => Ui.Tr("选择附加音轨"),
            FileModeChoice.AlphaOverlay => Ui.Tr("选择叠加图片或视频"),
            FileModeChoice.NoteSkin => Ui.Tr("选择单物件贴图"),
            FileModeChoice.Background => Ui.Tr("选择背景图片 BG"),
            FileModeChoice.Video => Ui.Tr("选择背景视频 PV"),
            FileModeChoice.VideoProject => Ui.Tr("从视频新建项目"),
            FileModeChoice.Osz => Ui.Tr("从 .osz 新建项目"),
            FileModeChoice.Audio => Ui.Tr("载入音乐"),
            FileModeChoice.Save => Ui.Tr("另存为"),
            FileModeChoice.Baseline => Ui.Tr("选择旧版 maidata.txt"),
            FileModeChoice.Review => Ui.Tr("打开审阅包"),
            FileModeChoice.ExportReview => Ui.Tr("保存审阅包"),
            FileModeChoice.ExportPackage => Ui.Tr("导出谱面包"),
            FileModeChoice.ExportMovie => Ui.Tr("导出预览视频"),
            _ => Ui.Tr("打开谱面、曲包或音视频")
        };
        var d = Popup(heading, 1000, 798);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // 示例音轨保存在应用数据目录，不把这个目录当作用户的项目目录。
        string? musicFolder = InRoom && roomHost == null ? null : Path.GetDirectoryName(audioFile);
        var current = doc.Path != null ? Path.GetDirectoryName(Path.GetFullPath(doc.Path))
            : save && !string.Equals(musicFolder, data, StringComparison.OrdinalIgnoreCase) ? musicFolder : null;
        string folder = new[] { current, recentFolder, home, Environment.CurrentDirectory }.First(Directory.Exists)!;
        bool Supported(string file) => extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);
        bool hidden = false;
        int version = 0;
        BrowserEntry[] entries = [];
        var summary = d.Caption("", 195, 605, 16);
        DialogField address = null!, name = null!, search = null!;
        var list = new FileList { Position = new(195, 193) };
        address = d.Field(folder, 30, 93, 452, () => Go(), Ui.Tr("输入文件或文件夹路径"));
        d.Button(Ui.Tr("转到"), 491, 93, 72, 44, Go);
        d.Button(Ui.Tr("上一级"), 572, 93, 98, 44, () => Read(Directory.GetParent(folder)?.FullName ?? folder));
        search = d.Field("", 682, 93, 288, () => { }, Ui.Tr("筛选文件名    Ctrl+F"));
        d.Check(Ui.Tr("显示隐藏项"), 704, 14, 212, () => hidden, value => { hidden = value; Filter(); });
        d.Caption(Ui.Tr("名称"), 207, 166, 15);
        d.Caption(Ui.Tr("大小"), 659, 166, 15);
        d.Caption(Ui.Tr("修改日期"), 757, 166, 15);
        d.Card.Add(list);
        string suggested = mode == FileModeChoice.ExportPackage ? PackageName() :
            mode == FileModeChoice.ExportMovie ? Path.GetFileNameWithoutExtension(PackageName()) + " - " + levels[doc.Level].Replace(":", "") + ".mp4" :
            mode == FileModeChoice.ExportReview ? Path.GetFileName(review?.File) ?? Ui.Tr("谱面审阅.maireview") :
            save ? Path.GetFileName(doc.Path) ?? "maidata.txt" : "";
        name = d.Field(suggested, 195, 642, 775, () => Choose(), Ui.Tr("选择文件或输入完整路径"));
        d.InitialFocus = save ? name : address;
        d.Caption(Ui.Tr("文件名"), 30, 664, 18, bright, true);
        d.Caption(string.Join("    ", extensions).ToUpperInvariant(), 195, 703, 14);
        d.Actions(save ? Ui.Tr("保存") : Ui.Tr("打开"), Choose);
        int nav = 150;
        void Place(string label, string? path, IconUsage icon)
        {
            if (path == null) return;
            d.Card.Add(new QuietAction(label, 24, nav, 159, 40, () => d.Run(() => Read(path)), icon, muted));
            nav += 42;
        }
        Place(Ui.Tr("谱面目录"), current, FontAwesome.Solid.Music);
        if (Directory.Exists(importRoot)) Place("Map", importRoot, FontAwesome.Solid.Folder);
        Place(Ui.Tr("主目录"), home, FontAwesome.Solid.Home);
        Place(Ui.Tr("桌面"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), FontAwesome.Solid.Desktop);
        Place(Ui.Tr("文档"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FontAwesome.Solid.File);
        Place(Ui.Tr("下载"), Path.Combine(home, "Downloads"), FontAwesome.Solid.Download);
        Place(Ui.Tr("此电脑"), "", FontAwesome.Solid.Hdd);
        d.Caption(Ui.Tr("最近曲包目录"), 34, nav + 27, 15, cyan, true);
        nav += 49;
        foreach (string? path in history.Entries.Select(item => Path.GetDirectoryName(item.FileName))
                     .Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase).Take((585 - nav) / 42))
            Place(Path.GetFileName(path) is { Length: > 0 } leaf ? leaf : path!, path, FontAwesome.Solid.Folder);
        if (save)
            d.Button(Ui.Tr("新建文件夹"), 815, 585, 155, 40, () => Input(Ui.Tr("新建文件夹"), "", value =>
            {
                if (string.IsNullOrWhiteSpace(value) || value.Trim() is "." or ".." || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new FormatException(Ui.Tr("文件夹名称无效"));
                Read(Directory.CreateDirectory(Path.Combine(folder, value)).FullName);
            }));
        bool Navigate(KeyDownEvent e)
        {
            if (e.Key == Key.PageDown) list.ScrollBy(350);
            else if (e.Key == Key.PageUp) list.ScrollBy(-350);
            else if (e.Key == Key.L && e.ControlPressed) d.Focus(address);
            else if (e.Key == Key.F && e.ControlPressed) d.Focus(search);
            else return false;
            return true;
        }
        address.HandleShortcut = name.HandleShortcut = search.HandleShortcut = Navigate;
        d.Shortcut = e => Navigate(e);
        d.Scroll = dir => list.ScrollBy(dir * 100);
        search.Current.BindValueChanged(_ => Filter());
        name.Current.BindValueChanged(_ => list.Highlight(name.Text));
        void Filter()
        {
            string query = search.Text.Trim();
            var matches = entries.Where(item => (hidden || !item.Hidden) &&
                item.Leaf.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            list.ShowEntries(matches, item => d.Run(() =>
            {
                if (item.Folder) Read(item.Path);
                else if (name.Text == item.Leaf && !save) Choose();
                else name.Text = item.Leaf;
            }));
            summary.Text = matches.Length == 0 ? Ui.Tr("没有匹配的文件或文件夹") : Ui.F($"共 {matches.Length} 项");
        }
        async void Read(string target)
        {
            int request = ++version;
            d.Status.Text = Ui.Tr("正在读取目录…");
            try
            {
                var result = await Task.Run(() =>
                {
                    if (target == "")
                        return Directory.GetLogicalDrives().Select(x => new BrowserEntry(x, x, true, false, "", "")).ToArray();
                    var result = new List<BrowserEntry>();
                    foreach (var item in new DirectoryInfo(target).EnumerateFileSystemInfos())
                    {
                        if (item is FileInfo && !Supported(item.Name)) continue;
                        try
                        {
                            bool hide = item.Name.StartsWith('.') || item.Attributes.HasFlag(FileAttributes.Hidden);
                            result.Add(new(item.FullName, item.Name, item is DirectoryInfo, hide,
                                item is FileInfo file ? FileSize(file.Length) : "", item.LastWriteTime.ToString("yyyy-MM-dd  HH:mm")));
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // 列举过程中被删除或变为不可读。
                    }
                    return result.OrderByDescending(x => x.Folder).ThenBy(x => x.Leaf, StringComparer.CurrentCultureIgnoreCase).ToArray();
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
                        address.Text = Ui.Tr("此电脑");
                    entries = result;
                    d.Status.Text = "";
                    search.Text = "";
                    Filter();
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
                throw new FormatException(Ui.Tr("不支持此文件格式"));
            if (!save && !File.Exists(path))
                throw new FileNotFoundException(Ui.Tr("找不到所选文件"));
            bool package = mode == FileModeChoice.Chart && (IsPackage(path) || ProjectInput(path));
            var source = mode == FileModeChoice.Chart && !package ? history.Resolve(path) : null;
            void Apply()
            {
                if (save && smoke && mode == FileModeChoice.Save)
                    throw new InvalidOperationException(Ui.Tr("界面测试不能写入谱面"));
                if (package)
                    Scheduler.Add(() => Safe(() => Open(path)));
                else if (useFile != null)
                    useFile(path);
                else if (save)
                    Save(path);
                else if (mode is FileModeChoice.Background or FileModeChoice.Video)
                {
                    bool movie = mode == FileModeChoice.Video;
                    var current = doc;
                    Scheduler.Add(() => Safe(() =>
                    {
                        if (doc != current || InRoom || modal || welcome != null) return;
                        SelectBackdrop(movie, path);
                    }));
                }
                else if (source != null)
                    Open(source);
                else
                    ChangeTrack(path);
                recentFolder = Path.GetDirectoryName(path);
            }
            if (save && File.Exists(path))
                Confirm(Ui.Tr("覆盖已有文件？"), Path.GetFileName(path) + Ui.Tr("  ·  覆盖前将自动备份。"), Ui.Tr("覆盖"), Apply, d.Close);
            else if (source != null && UnsavedWork && (welcome != null || source.ChartFile != null))
                Confirm(Ui.Tr("放弃未保存的更改？"), Ui.Tr("打开 ") + Path.GetFileName(source.ChartFile ?? path) + Ui.Tr(" 将替换当前谱面。"), Ui.Tr("放弃并打开"), Apply, d.Close);
            else
            {
                Apply();
                d.Close();
            }
        }
        Read(folder);
    }

    void SelectBackdrop(bool movie, string path)
    {
        if (doc.Path == null)
        {
            SetBackdrop(movie, path);
            SetPreview(movie, true);
            Msg(Ui.Tr("首次保存谱面时将复制素材到项目目录"));
            return;
        }
        string folder = Path.GetDirectoryName(Path.GetFullPath(doc.Path))!;
        SourceJob(movie ? Ui.Tr("选择背景视频 PV") : Ui.Tr("选择背景图片 BG"),
            Ui.Tr("正在复制素材到项目目录…"),
            (token, report) => ProjectBackdrop.Prepare(folder, movie, path, token, report),
            copy => InstallBackdrop(movie, copy));
    }

    static string FileSize(long size) => size switch
    {
        < 1024 => $"{size} B",
        < 1024 * 1024 => $"{size / 1024d:0.#} KB",
        < 1024 * 1024 * 1024 => $"{size / 1048576d:0.#} MB",
        _ => $"{size / 1073741824d:0.#} GB"
    };

    sealed record BrowserEntry(string Path, string Leaf, bool Folder, bool Hidden, string Size, string Modified);

    // 目录可有数万项，滚动时仅复用视口上下各多一行的控件。
    sealed partial class FileList : OsuScrollContainer
    {
        const int rowHeight = 39;
        readonly Container content = new() { Width = 752 };
        readonly List<(QuietAction Button, OsuSpriteText Size, OsuSpriteText Modified)> rows = [];
        BrowserEntry[] items = [];
        Action<BrowserEntry> choose = null!;
        int first = -1;
        string selected = "";
        public int CountEntries => items.Length;

        public FileList()
        {
            Size = new(775, 378);
            Masking = ScrollbarOverlapsContent = true;
            Add(content);
            for (int i = 0; i < 12; i++)
            {
                var button = new QuietAction("", 0, 0, 752, rowHeight - 1, () => { }, FontAwesome.Solid.File);
                button.Symbol!.X = 21;
                button.Title.MaxWidth = 403;
                var size = UiText("", 464, 19, 15, muted, max: 81);
                var date = UiText("", 562, 19, 15, muted);
                button.Add(size);
                button.Add(date);
                rows.Add((button, size, date));
                content.Add(button);
            }
        }

        public void ShowEntries(BrowserEntry[] entries, Action<BrowserEntry> action)
        {
            items = entries;
            choose = action;
            content.Height = items.Length * (float)rowHeight;
            ScrollToStart(false);
            RefreshRows(0);
        }

        public void Highlight(string name)
        {
            selected = name;
            if (first >= 0) RefreshRows(first);
        }

        protected override void Update()
        {
            base.Update();
            int start = Math.Max(0, (int)(Current / rowHeight) - 1);
            if (start != first) RefreshRows(start);
        }

        void RefreshRows(int start)
        {
            first = start;
            for (int i = 0; i < rows.Count; i++)
            {
                var (button, size, date) = rows[i];
                int index = start + i;
                if (index >= items.Length) { button.Alpha = 0; continue; }
                var item = items[index];
                button.Alpha = 1;
                button.Y = index * rowHeight;
                button.SetRow(item.Leaf, bright, !item.Folder && item.Leaf == selected, () => choose(item));
                button.Symbol!.Icon = item.Folder ? FontAwesome.Solid.Folder : FontAwesome.Solid.File;
                button.Symbol.Colour = Col(item.Folder ? gold : cyan);
                size.Text = item.Size;
                date.Text = item.Modified;
            }
        }
    }
}
