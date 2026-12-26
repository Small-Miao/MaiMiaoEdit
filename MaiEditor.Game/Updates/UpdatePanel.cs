#if !ANDROID
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MaiEditor.Updates;

namespace MaiEditor;

public partial class Studio
{
    enum UpdatePhase { Idle, Checking, Downloading, Latest, Ready, Preparing, Failed }
    UpdatePhase updatePhase;
    CancellationTokenSource? updateCancellation;
    UpdateAsset? updateAsset;
    double downloaded;
    string updateDetail = "";
    static Version DesktopVersion => typeof(Studio).Assembly.GetName().Version!;

    void StartAutoUpdate()
    {
        if (DesktopUpdate.StartupMessage is { } result)
        {
            Msg(result);
            updateDetail = result;
        }
        else if (cfg.AutoUpdate && DesktopUpdate.CanReplace) CheckRelease();
    }

    sealed class DownloadProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    void CheckRelease()
    {
        if (updateCancellation != null || smoke) return;
        updateAsset = null;
        updatePhase = UpdatePhase.Checking;
        updateDetail = "";
        downloaded = 0;
        var job = updateCancellation = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            UpdateAsset? asset = null;
            Exception? error = null;
            try
            {
                using var http = ReleaseClient.CreateClient();
                var client = new ReleaseClient(http, DesktopPlatform.Current());
                asset = await client.CheckAsync(DesktopVersion, job.Token);
                if (asset != null)
                {
                    Scheduler.Add(() =>
                    {
                        if (job != updateCancellation) return;
                        updateAsset = asset;
                        updatePhase = UpdatePhase.Downloading;
                    });
                    string cache = DesktopUpdate.Cache(asset);
                    string directory = Path.GetDirectoryName(cache)!;
                    Directory.CreateDirectory(directory);
                    UpdateArchive.NoLink(directory);
                    if (!UpdateArchive.ValidCache(asset, cache))
                    {
                        UpdateArchive.NoLink(cache);
                        if (File.Exists(cache)) File.Delete(cache);
                        var progress = new DownloadProgress(value => Scheduler.Add(() =>
                        {
                            if (job == updateCancellation) downloaded = value;
                        }));
                        await client.DownloadAsync(asset, cache, progress, job.Token);
                    }
                }
            }
            catch (Exception ex) { error = ex; }
            Scheduler.Add(() =>
            {
                if (EndUpdateJob(job, error)) return;
                updateAsset = asset;
                updatePhase = asset == null ? UpdatePhase.Latest : UpdatePhase.Ready;
                if (asset == null || modal) return;
                // 不打断编辑、试听或协作。起始页可直接查看，编辑器内只给出提示。
                if (welcome != null && settings == null && !Playing && !UnsavedWork && !InRoom) Safe(OpenUpdates);
                else Msg(Ui.F($"v{asset.Version} 已下载，可在「文件 → 检查更新」中重启更新"));
            });
        });
    }

    bool EndUpdateJob(CancellationTokenSource job, Exception? error)
    {
        bool cancelled = job.IsCancellationRequested;
        job.Dispose();
        updateCancellation = null;
        if (!cancelled && error == null) return false;
        updatePhase = cancelled ? UpdatePhase.Idle : UpdatePhase.Failed;
        updateDetail = cancelled ? Ui.Tr("已取消，当前版本未改变。") : error switch
        {
            OperationCanceledException => Ui.Tr("请求超时，请检查网络后重试。"),
            UnauthorizedAccessException => Ui.Tr("当前目录没有写入权限，请将桌面版移到可写目录后再试。"),
            HttpRequestException ex when ex.Message.StartsWith("GitHub") => ex.Message,
            HttpRequestException => Ui.Tr("无法从 GitHub 获取更新，请检查网络后重试。"),
            InvalidDataException or IOException or PlatformNotSupportedException => error.Message,
            _ => Ui.Tr("更新未完成，请检查发布包或稍后重试。")
        };
        if (error != null) System.Diagnostics.Trace.WriteLine(error);
        return true;
    }

    string? RestartBlocker()
    {
        if (InRoom) return Ui.Tr("请先离开协作房间，再重启更新。");
        if (ReviewDirty) return Ui.Tr("请先保存审阅包，再重启更新。");
        if (doc.Dirty) return Ui.Tr("请先保存当前谱面，再重启更新。");
        if (EditingGesture || alphaDesk?.CanApply == true || designDrag != null || ObjectDrag)
            return Ui.Tr("请先完成当前编辑，再重启更新。");
        return null;
    }

    void RestartWithUpdate(EditorDialog dialog, UpdateAsset asset)
    {
        scriptFlush?.Invoke();
        if (RestartBlocker() is { } warning) { dialog.Status.Text = warning; return; }
        if (smoke || updateCancellation != null) return;
        Store();
        updatePhase = UpdatePhase.Preparing;
        var job = updateCancellation = new CancellationTokenSource();
        string archive = DesktopUpdate.Cache(asset);
        _ = Task.Run(async () =>
        {
            DesktopUpdate.Handoff? handoff = null;
            Exception? error = null;
            try { handoff = await DesktopUpdate.PrepareAsync(asset, archive, job.Token); }
            catch (Exception ex) { error = ex; }
            Scheduler.Add(() =>
            {
                using (handoff)
                {
                    if (EndUpdateJob(job, error)) return;
                    updatePhase = UpdatePhase.Ready;
                    if (!dialog.Current || RestartBlocker() != null) return;
                    dialog.Run(() =>
                    {
                        handoff!.Accept();
                        try { File.Delete(archive); }
                        catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex); }
                        Exit();
                    });
                }
            });
        });
    }

    void OpenUpdates()
    {
        if (modal) return;
        scriptFlush?.Invoke();
        var dialog = Popup(Ui.Tr("GitHub 更新"), 756, 434);
        dialog.Caption($"MaiEditor   v{DesktopVersion.ToString(3)}", 31, 109, 18, bright, true);
        dialog.Caption(Ui.Tr("Small-Miao / MaiMiaoEdit    ·    正式版"), 397, 109, 16);
        var title = dialog.Caption("", 31, 162, 25, cyan, true);
        var description = dialog.Caption("", 31, 204, 16, bright);
        description.MaxWidth = 692;
        dialog.Card.Add(Block(31, 233, 694, 6, EditorTheme.Button));
        var fill = Block(31, 233, 0, 6, cyan);
        dialog.Card.Add(fill);
        dialog.Check(Ui.Tr("启动时检查并自动下载更新包"), 31, 262, 625, () => cfg.AutoUpdate, enabled =>
        {
            cfg.AutoUpdate = enabled;
            saveAt = Clock.CurrentTime + 100;
        });
        bool replace = DesktopUpdate.CanReplace;
        dialog.Caption(replace ? Ui.Tr("重启前会再次校验。请先保存谱面和审阅包，并关闭其他编辑器窗口。") :
            Ui.Tr("当前是开发或非独立版本，仅支持手动检查和下载，不会替换程序文件。"), 32, 325, 15);
        void Action()
        {
            if (updateCancellation != null) { updateCancellation.Cancel(); return; }
            if (updatePhase == UpdatePhase.Ready && updateAsset is { } asset)
            {
                if (replace) RestartWithUpdate(dialog, asset);
                else if (!smoke)
                    Process.Start(new ProcessStartInfo(Path.GetDirectoryName(DesktopUpdate.Cache(asset))!) { UseShellExecute = true })?.Dispose();
            }
            else CheckRelease();
        }
        var later = dialog.Button(Ui.Tr("稍后"), 421, 363, 132, 46, dialog.Close);
        var primary = dialog.Button(Ui.Tr("检查更新"), 565, 363, 160, 46, Action, true);
        dialog.Closed += () => { if (updatePhase == UpdatePhase.Preparing) updateCancellation?.Cancel(); };
        dialog.RefreshPanel = () =>
        {
            var (heading, detail, button) = updatePhase switch
            {
                UpdatePhase.Checking => (Ui.Tr("正在检查更新…"), Ui.Tr("正在获取最新正式版信息。"), Ui.Tr("取消检查")),
                UpdatePhase.Downloading => (Ui.F($"正在下载 v{updateAsset!.Version}    {downloaded:P0}"),
                    $"{updateAsset.FileName}    ·    {PackageSize(updateAsset.Size)}", Ui.Tr("取消下载")),
                UpdatePhase.Ready => (Ui.F($"v{updateAsset!.Version} 已就绪"), Ui.F($"已验证 SHA-256    ·    {updateAsset.FileName}"),
                    replace ? Ui.Tr("重启并更新") : Ui.Tr("打开下载目录")),
                UpdatePhase.Preparing => (Ui.Tr("正在准备重启…"), Ui.Tr("正在验证和解压文件，完成后自动重启。"), Ui.Tr("取消更新")),
                UpdatePhase.Latest => (Ui.Tr("已是最新正式版"), Ui.Tr("当前版本无需更新。"), Ui.Tr("重新检查")),
                UpdatePhase.Failed => (Ui.Tr("更新未完成"), updateDetail, Ui.Tr("重试")),
                _ => (Ui.Tr("检查正式版"), updateDetail, Ui.Tr("立即检查"))
            };
            title.Text = heading;
            description.Text = detail;
            fill.Width = updatePhase switch
            {
                UpdatePhase.Downloading => (float)(694 * downloaded),
                UpdatePhase.Ready or UpdatePhase.Preparing or UpdatePhase.Latest => 694,
                _ => 0
            };
            primary.Set(button, 16, 160, true);
            later.Set(updatePhase is UpdatePhase.Downloading or UpdatePhase.Checking ? Ui.Tr("后台继续") :
                updatePhase == UpdatePhase.Ready ? Ui.Tr("稍后") : Ui.Tr("关闭"), 16, 132, false);
            dialog.Status.Text = updatePhase == UpdatePhase.Ready && replace ? RestartBlocker() ?? "" : "";
        };
        if (updatePhase == UpdatePhase.Idle && updateDetail.Length == 0) CheckRelease();
        dialog.RefreshPanel();
    }
}
#endif
