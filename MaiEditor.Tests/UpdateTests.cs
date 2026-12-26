using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MaiEditor.Updates;

internal static class UpdateTests
{
    static readonly DesktopPlatform win = new("Windows", "x64"), linux = new("Linux", "arm64");
    static readonly Version release = new(1, 12, 3), current = new(1, 9, 0, 0);
    static readonly byte[] content = "MaiEditor"u8.ToArray();
    static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));

    sealed class HttpFixture(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult(response(request));
        }
    }

    sealed class CancelProgress(CancellationTokenSource cancellation) : IProgress<double>
    {
        public void Report(double value) => cancellation.Cancel();
    }

    static HttpResponseMessage Metadata(string? name = null, string tag = "v1.12.3", bool draft = false,
        bool prerelease = false, string? digest = null, long? size = null, int copies = 1)
    {
        var asset = new
        {
            name = name ?? win.Package(release), state = "uploaded",
            digest = digest ?? "sha256:" + Hash(content).ToLowerInvariant(), size = size ?? content.Length,
            browser_download_url = "https://example.invalid/ignored"
        };
        return new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                tag_name = tag, draft, prerelease, assets = Enumerable.Repeat(asset, copies)
            }))
        };
    }

    static async Task Reject<T>(Func<Task> run, Action<bool, string> check, string name) where T : Exception
    {
        try { await run(); }
        catch (T) { check(true, name); return; }
        check(false, name);
    }

    static void Reject<T>(Action run, Action<bool, string> check, string name) where T : Exception
    {
        try { run(); }
        catch (T) { check(true, name); return; }
        check(false, name);
    }

    public static async Task Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("MaiEditor-Updates-").FullName;
        try
        {
            await Downloads(root, check);
            Packages(root, check);
            Replacements(root, check);
            InterruptedRollback(root, check);
            check(!DesktopUpdate.HandleStartup(["maidata.txt"]), "常规文件参数仍交给编辑器");
            check(DesktopUpdate.HandleStartup(["--maieditor-update", "--id=../", "--parent=0"]), "拒绝无效的进程交接参数");
        }
        finally { Directory.Delete(root, true); }
    }

    static async Task Downloads(string root, Action<bool, string> check)
    {
        Func<HttpResponseMessage> response = () => Metadata();
        string? url = null;
        using var http = new HttpClient(new HttpFixture(request =>
        {
            url = request.RequestUri!.AbsoluteUri;
            if (request.Headers.UserAgent.Count == 0) throw new InvalidOperationException("缺少客户端标识");
            return response();
        }));
        var client = new ReleaseClient(http, win);
        Task<UpdateAsset?> Query() => client.CheckAsync(current, default);
        var asset = (await Query())!;
        check(url == ReleaseClient.Latest && asset.Version == release && asset.Sha256 == Hash(content), "只查询官方仓库正式版，按数字比较版本");
        check(asset.Url.AbsoluteUri == "https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v1.12.3/MaiEditor-Windows-x64-v1.12.3.zip",
            "固定下载地址，忽略元数据中的外部地址");
        check(await client.CheckAsync(release, default) == null && await client.CheckAsync(new Version(2, 0, 0), default) == null,
            "同版本不更新且不降级");
        response = () => Metadata(draft: true);
        check(await Query() == null, "跳过草稿");
        response = () => Metadata(prerelease: true);
        check(await Query() == null, "跳过预发布");
        foreach (var invalid in new Func<HttpResponseMessage>[] {
            () => Metadata(linux.Package(release)), () => Metadata(copies: 2), () => Metadata(tag: "v2.0"),
            () => Metadata(tag: "v2.0.1-beta"), () => Metadata(digest: ""), () => Metadata(digest: "sha256:" + new string('x', 64)),
            () => Metadata(size: 0), () => Metadata(size: ReleaseClient.MaxPackageSize + 1) })
        {
            response = invalid;
            await Reject<InvalidDataException>(Query, check, "拒绝不匹配的包、非法版本、无效校验值或大小");
        }
        response = () => new(HttpStatusCode.TooManyRequests);
        await Reject<HttpRequestException>(Query, check, "报告 GitHub 限流");
        response = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1024 * 1024 + 1]) };
        await Reject<HttpRequestException>(Query, check, "限制发布信息大小");
        string path = Path.Combine(root, "download.zip");
        foreach (byte[] bad in new[] { content[..^1], new byte[content.Length], new byte[content.Length + 1] })
        {
            response = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bad) };
            await Reject<InvalidDataException>(() => client.DownloadAsync(asset, path, null, default), check, "拒绝截断、损坏或超出的内容");
            check(!File.Exists(path) && !Directory.EnumerateFiles(root, "*.part").Any(), "失败后没有残留下载");
        }
        using var cancel = new CancellationTokenSource();
        var large = new byte[2 * 1024 * 1024];
        var bigAsset = asset with { Size = large.Length, Sha256 = Hash(large) };
        response = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(large) };
        await Reject<OperationCanceledException>(() => client.DownloadAsync(bigAsset, path, new CancelProgress(cancel), cancel.Token),
            check, "下载中途可以取消");
        check(!File.Exists(path) && !Directory.EnumerateFiles(root, "*.part").Any(), "中途取消不留下半包");
        response = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        await Reject<OperationCanceledException>(() => client.DownloadAsync(asset, path, null, new(true)), check, "允许取消下载");
        await client.DownloadAsync(asset, path, null, default);
        check(url == asset.Url.AbsoluteUri && UpdateArchive.ValidCache(asset, path), "下载完成，再次校验本地缓存");
        File.WriteAllBytes(path, new byte[content.Length]);
        check(!UpdateArchive.ValidCache(asset, path), "发现缓存被改写");
    }

    static void Packages(string root, Action<bool, string> check)
    {
        string zip = Path.Combine(root, "release.zip");
        UpdateAsset Pack(DesktopPlatform platform, string? extra = null, int attributes = 0, bool incomplete = false)
        {
            using (var archive = new ZipArchive(File.Create(zip), ZipArchiveMode.Create))
            {
                string prefix = platform.ZipPrefix;
                if (prefix != "") archive.CreateEntry(prefix);
                void Write(string name, int mode = 0)
                {
                    var entry = archive.CreateEntry(name);
                    if (mode != 0) entry.ExternalAttributes = mode;
                    using var stream = entry.Open();
                    stream.Write(content);
                }
                foreach (string name in new[] { platform.Executable, "MaiEditor.dll", "MaiEditor.runtimeconfig.json",
                    "MaiEditor.deps.json", "data/音频.txt", prefix == "" ? "coreclr.dll" : "libcoreclr.so" })
                    Write(prefix + name);
                if (!incomplete) Write(prefix + "MaiEditor.Game.dll");
                if (extra != null) Write(extra, attributes);
            }
            byte[] bytes = File.ReadAllBytes(zip);
            return new(release, platform, bytes.Length, Hash(bytes));
        }
        foreach (var platform in new[] { win, linux })
        {
            var asset = Pack(platform);
            string dest = Path.Combine(root, platform.SystemName);
            UpdateArchive.Extract(zip, dest, asset, default);
            check(UpdateArchive.Files(dest).Length == 7 && File.ReadAllBytes(Path.Combine(dest, "data", "音频.txt")).SequenceEqual(content),
                $"支持 {platform.SystemName} {platform.Arch} 对应的 ZIP 目录格式");
            if (!OperatingSystem.IsWindows() && platform == linux)
                check(File.GetUnixFileMode(Path.Combine(dest, "MaiEditor")).HasFlag(UnixFileMode.UserExecute), "保留 Linux 启动权限");
        }
        string rejected = Path.Combine(root, "rejected");
        void Invalid(UpdateAsset asset) => Reject<InvalidDataException>(() => UpdateArchive.Extract(zip, rejected, asset, default), check, "拒绝非法包");
        foreach (string name in new[] { "../outside", "/outside", "a/../../outside", @"a\..\outside", "C:/outside", "a/./b",
            "Map", "mAP/曲名/maidata.txt", "a//b", "AUX.txt", "foo.", "foo ", "main:stream", ".maieditor-update-other/app", "MAIEDITOR.dll", "data/音频.txt" })
            Invalid(Pack(win, name));
        Invalid(Pack(win, "link", unchecked((int)0xa1ff0000)));
        Invalid(Pack(win, "junction", (int)FileAttributes.ReparsePoint));
        Invalid(Pack(linux, "MaiEditor-linux-x64/wrong"));
        Invalid(Pack(win, incomplete: true));
        Invalid(Pack(win) with { Sha256 = new string('0', 64) });
        check(!Directory.Exists(rejected) && !File.Exists(Path.Combine(root, "outside")), "校验未通过时不落盘");
    }

    static void InterruptedRollback(string root, Action<bool, string> check)
    {
        string install = Directory.CreateDirectory(Path.Combine(root, "recover")).FullName;
        var id = Guid.NewGuid();
        string work = UpdateInstaller.Workspace(install, id);
        string next = Directory.CreateDirectory(Path.Combine(work, "next")).FullName;
        string file = Path.Combine(install, "app.dll");
        File.WriteAllText(file, "original");
        File.WriteAllText(Path.Combine(next, "app.dll"), "new");
        string[] files = UpdateArchive.Files(next);
        string hash = UpdateArchive.Fingerprint(next, files, default);
        Reject<AggregateException>(() => UpdateInstaller.Install(install, id, files, hash, () =>
        {
            File.Move(file, Path.Combine(work, "failed.dll"));
            Directory.CreateDirectory(file);
            throw new IOException("原文件位置已被目录占用");
        }), check, "回滚也失败时报告备份位置");
        UpdateInstaller.Clean(install, id);
        check(File.Exists(Path.Combine(work, "keep-backup")) && File.ReadAllText(Path.Combine(work, "backup", "app.dll")) == "original",
            "恢复未完成时保留旧文件，自动清理不会删除备份");
    }

    static void Replacements(string root, Action<bool, string> check)
    {
        foreach (string scenario in new[] { "success", "restart", "conflict", "tamper", "locked" })
        {
            if (scenario == "locked" && !OperatingSystem.IsWindows()) continue;
            string install = Directory.CreateDirectory(Path.Combine(root, scenario)).FullName;
            var id = Guid.NewGuid();
            string work = UpdateInstaller.Workspace(install, id);
            string next = Directory.CreateDirectory(Path.Combine(work, "next")).FullName;
            string first = Path.Combine(install, "app.dll"), last = Path.Combine(install, "z.dll");
            string song = Path.Combine(install, "maidata.txt"), added = Path.Combine(install, "new", "file.txt");
            File.WriteAllText(first, "old");
            File.WriteAllText(song, "my-chart");
            if (scenario == "conflict") Directory.CreateDirectory(last);
            else File.WriteAllText(last, "old");
            Directory.CreateDirectory(Path.Combine(next, "new"));
            foreach (var file in new[] { "app.dll", "new/file.txt", "z.dll" }) File.WriteAllText(Path.Combine(next, file), "new");
            string[] files = UpdateArchive.Files(next);
            string hash = UpdateArchive.Fingerprint(next, files, default);
            if (scenario == "tamper") File.WriteAllText(Path.Combine(next, "app.dll"), "tampered");
            int starts = 0;
            void Apply() => UpdateInstaller.Install(install, id, files, hash, () =>
            {
                starts++;
                if (scenario == "restart") throw new InvalidOperationException("模拟启动失败");
            });
            if (scenario == "success")
            {
                UpdateInstaller.CheckTargets(install, files);
                Apply();
                check(starts == 1 && File.ReadAllText(first) == "new" && File.ReadAllText(added) == "new" && File.ReadAllText(last) == "new",
                    "替换已有程序并新增子目录");
                check(File.ReadAllText(Path.Combine(work, "backup", "app.dll")) == "old", "新程序启动后仍有原文件备份");
            }
            else
            {
                if (scenario == "restart") Reject<InvalidOperationException>(Apply, check, "模拟新程序启动失败");
                else if (scenario == "tamper") Reject<InvalidDataException>(Apply, check, "拒绝在交接后被改写的暂存文件");
                else
                {
                    using var locked = scenario == "locked" ? File.Open(last, FileMode.Open, FileAccess.Read, FileShare.None) : null;
                    Reject<IOException>(Apply, check, "锁定文件或目标路径冲突");
                }
                check(starts == (scenario == "restart" ? 1 : 0) && File.ReadAllText(first) == "old" &&
                    !Directory.Exists(Path.GetDirectoryName(added)) && (scenario == "conflict" ? Directory.Exists(last) : File.ReadAllText(last) == "old"),
                    $"逆序回滚，恢复原安装目录 {scenario}");
            }
            check(File.ReadAllText(song) == "my-chart", "保留本地谱面");
            UpdateInstaller.Clean(install, id);
            check(!Directory.Exists(work), "清理本次更新暂存区");
        }
    }
}
