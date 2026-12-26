#if !ANDROID
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using MaiEditor.Collaboration;
using SixLabors.ImageSharp.PixelFormats;
namespace MaiEditor;

public partial class Studio
{
    sealed record HostFiles(string Music, string? Background, string? Video, int MusicMode, bool SendPicture, bool SendVideo, double Length);
    HostFiles? hostFiles;
    bool mediaChanging, roomBackdrop = true, roomVideo = true;
    CancellationTokenSource? mediaPublish;

    static MediaBundle PrepareMedia(HostFiles files, CancellationToken token)
    {
        var items = new List<LocalMedia>();
        if (files.MusicMode > 0 && files.Music.Length > 0)
            items.Add(new(MediaSlot.Music, files.Music, files.MusicMode == 2, files.Length));
        if (files.SendPicture && files.Background != null) items.Add(new(MediaSlot.Background, files.Background));
        if (files.SendVideo && files.Video != null) items.Add(new(MediaSlot.Video, files.Video));
        return MediaBundle.Prepare(items, RoomPixels, token);
    }

    // 房主解码后分享固定尺寸的 RGBA，成员无需执行远程 JPEG/PNG 的解码。
    static void RoomPixels(string file, Stream output)
    {
#if LINUX
        using var image = LinuxRaster.Background(file);
        MediaPixels.Write(output, image.Width, image.Height, image.Bytes);
#else
        using var image = D.Image.FromFile(file);
        if (image.Width > 16384 || image.Height > 16384 || (long)image.Width * image.Height > 64000000)
            throw new FormatException(Ui.Tr("背景图过大"));
        double scale = Math.Min(1, 4096d / Math.Max(image.Width, image.Height));
        int width = Math.Max(1, (int)(image.Width * scale)), height = Math.Max(1, (int)(image.Height * scale));
        using var bitmap = new D.Bitmap(image, width, height);
        byte[] rgba = new byte[width * height * 4];
        var pixels = bitmap.LockBits(new D.Rectangle(0, 0, width, height), D.Imaging.ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(pixels.Scan0 + y * pixels.Stride, rgba, y * width * 4, width * 4);
        }
        finally { bitmap.UnlockBits(pixels); }
        for (int j = 0; j < rgba.Length; j += 4) (rgba[j], rgba[j + 2]) = (rgba[j + 2], rgba[j]);
        MediaPixels.Write(output, width, height, rgba);
#endif
    }

    Texture LoadRoomPixels(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        var (w, h) = MediaPixels.Dimensions(header, stream.Length);
        var pixels = new byte[w * h * 4];
        stream.ReadExactly(pixels);
        var image = SixLabors.ImageSharp.Image.LoadPixelData<Rgba32>(pixels, w, h);
        movieCoverScale = CoverScale(image);
        var texture = renderer.CreateTexture(w, h);
        texture.SetData(new TextureUpload(image));
        return texture;
    }

    void ChangeHostFile(int kind, string file)
    {
        if (hostFiles is not { } old || roomHost == null) throw new InvalidOperationException(Ui.Tr("请先创建房间"));
        var replacement = kind == 1 ? old with { Music = file, MusicMode = Math.Max(1, old.MusicMode), Length = 0 }
            : IsVideo(file) ? old with { Video = file } : old with { Background = file };
        Scheduler.Add(() =>
        {
            if (roomHost != null) HostMediaDialog(replacement);
        });
    }

    void PublishFiles(HostFiles files, EditorDialog d)
    {
        if (roomHost is not { } server || hostFiles is not { } old || mediaChanging) return;
        var cancel = mediaPublish = new CancellationTokenSource();
        mediaChanging = true;
        d.Status.Text = Ui.Tr("正在准备新素材…");
        d.Closed += cancel.Cancel;
        _ = Task.Run(() => PrepareMedia(files, cancel.Token)).ContinueWith(task => Scheduler.Add(() =>
        {
            if (server != roomHost || cancel.IsCancellationRequested)
            {
                if (task.IsCompletedSuccessfully) task.Result.Dispose();
                if (mediaPublish == cancel) mediaChanging = false;
                return;
            }
            mediaChanging = false;
            if (!task.IsCompletedSuccessfully)
            {
                d.Status.Text = task.Exception?.GetBaseException().Message ?? Ui.Tr("准备失败");
                return;
            }
            bool newSong = files.Music != old.Music;
            bool newImage = files.Background != old.Background, newVideo = files.Video != old.Video;
            double time = Time;
            try
            {
                if (newSong) { ChangeTrack(files.Music.Length == 0 ? null : files.Music); Seek(time); }
                if (newImage) SetBackdrop(false, files.Background);
                if (newVideo) SetBackdrop(true, files.Video);
                server.ReplaceMedia(task.Result);
            }
            catch (Exception error)
            {
                task.Result.Dispose();
                d.Status.Text = error.Message;
                if (newSong) Safe(() => { ChangeTrack(old.Music.Length == 0 ? null : old.Music); Seek(time); });
                if (newImage && imagePath != old.Background) Safe(() => SetBackdrop(false, old.Background));
                if (newVideo && moviePath != old.Video) Safe(() => SetBackdrop(true, old.Video));
                return;
            }
            if (newImage && files.Background != null) SetPreview(false, true);
            if (newVideo && files.Video != null) SetPreview(true, true);
            hostFiles = files;
            d.Close();
            Msg(Ui.Tr("共享范围已更新"));
        }), TaskScheduler.Default);
    }

    sealed class ReceivedMedia(MediaInfo asset)
    {
        public MediaInfo Info = asset;
        public string? Local;
        public string Status = Ui.Tr("尚未同步");
        public long Progress;
        public bool Enabled = true, CheckingMusic;
        public double Deadline;
        public CancellationTokenSource? Work;
    }

    readonly Dictionary<MediaSlot, ReceivedMedia> received = [];
    readonly SemaphoreSlim downloadQueue = new(1, 1);
    MediaInfo[]? manifest;
    bool updateBackdrop;
    void CloseRoomMedia()
    {
        foreach (var item in received.Values) item.Work?.Cancel();
        received.Clear();
        mediaPublish?.Cancel();
        mediaPublish = null;
        mediaChanging = updateBackdrop = false;
        roomBackdrop = roomVideo = true;
        hostFiles = null;
        manifest = null;
    }

    void UpdateRoomMedia(RoomClient client, Lobby lobby)
    {
        if (roomHost != null) { shownMusic = lobby.Music; return; }
        if (manifest != lobby.Media)
        {
            bool initial = manifest == null;
            manifest = lobby.Media;
            foreach (var (slot, prior) in received.ToArray())
            {
                var info = manifest.FirstOrDefault(a => a.Slot == slot);
                if (info?.Id == prior.Info.Id && info.Shared == prior.Info.Shared) continue;
                prior.Work?.Cancel();
                prior.Work = null;
                if (info?.Hash == prior.Info.Hash)
                {
                    prior.Info = info;
                    if (prior.Local == null) prior.Status = Ui.Tr("请重新同步");
                    continue;
                }
                received.Remove(slot);
                if (slot != MediaSlot.Music) updateBackdrop = true;
            }
            foreach (var asset in manifest)
            {
                if (received.ContainsKey(asset.Slot)) continue;
                var item = received[asset.Slot] = new(asset);
                var prior = asset.Slot switch
                {
                    MediaSlot.Music => beforeRoom?.Music, MediaSlot.Background => beforeRoom?.Picture, _ => beforeRoom?.Video
                };
                if (File.Exists(prior)) Receive(item, prior, true);
            }
            if (shownMusic != lobby.Music)
            {
                shownMusic = lobby.Music;
                double position = Time;
                ChangeTrack(null);
                Seek(position);
                Msg(received.ContainsKey(MediaSlot.Music) ? Ui.Tr("房主已换曲，打开协作菜单同步音乐") : Ui.Tr("已切换为无音频房间"));
            }
            else if (!initial) Msg(Ui.Tr("素材清单已更新，请在协作菜单查看"));
        }
        if (received.TryGetValue(MediaSlot.Music, out var song) && song.Local is { } path && song.Work == null)
        {
            if (audioFile != path)
            {
                try
                {
                    double time = Time;
                    ChangeTrack(path);
                    Seek(time);
                    song.Status = Ui.Tr("正在加载音轨…");
                    song.Deadline = Clock.CurrentTime + 8000;
                }
                catch { song.Status = Ui.Tr("音频无法打开，请重新选择"); song.Local = null; }
            }
            else if (track.IsLoaded && track.Length > 0)
            {
                if (!song.CheckingMusic && client.Self?.Ready != true) ConfirmSong(client, song, path);
                if (client.Self?.Ready == true) song.Status = Ui.Tr("音轨已就绪");
            }
            else if (Clock.CurrentTime > song.Deadline)
            {
                song.Status = Ui.Tr("音乐无法解码，暂时只读");
                song.Local = null;
                ChangeTrack(null);
            }
        }
        if (updateBackdrop)
        {
            updateBackdrop = false;
            foreach (var slot in new[] { MediaSlot.Background, MediaSlot.Video })
            {
                bool movie = slot == MediaSlot.Video;
                string? file = received.TryGetValue(slot, out var value) && value.Enabled ? value.Local : null;
                if (file == (movie ? moviePath : imagePath)) continue;
                try { SetBackdrop(movie, file); }
                catch
                {
                    SetBackdrop(movie, null);
                    if (value != null) { value.Status = Ui.Tr("无法解码，已停用"); value.Enabled = false; }
                }
            }
        }
    }
}
#endif
