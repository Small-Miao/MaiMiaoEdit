using System.Globalization;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    readonly ProjectHistory history = new();
    readonly BindableDouble master = new(1) { MinValue = 0, MaxValue = 1 };
    static string recentFile => Path.Combine(data, "recent.json");
    Welcome? welcome;
    internal Texture Logo { get; private set; } = null!;

    void InitialiseWelcome()
    {
        using (var stream = File.OpenRead(Path.Combine(AssetRoot, "MaiEditor.png")))
            Logo = Load(stream);
#if !ANDROID
        using (var stream = File.OpenRead(Path.Combine(AssetRoot, "MaiEditor.ico")))
            Window.SetIconFromStream(stream);
#endif
        Audio.AddAdjustment(AdjustableProperty.Volume, master);
        UpdateMaster();
        if (!smoke)
            Safe(() => history.Read(recentFile));
    }
    void UpdateMaster()
    {
        master.Value = cfg.Muted ? 0 : cfg.Master;
        saveAt = Clock.CurrentTime + 500;
    }
    void SetMaster(float volume)
    {
        cfg.Master = Math.Clamp(volume, 0, 1);
        cfg.Muted = false;
        UpdateMaster();
    }
    void ToggleMute()
    {
        cfg.Muted = !cfg.Muted;
        UpdateMaster();
    }
    void Remember()
    {
        if (doc.Path == null)
            return;
        history.Visit(doc.Path, title, doc.Get("artist"), audioFile, doc.LevelMask, recentCover);
        WriteHistory();
    }
    void WriteHistory()
    {
        if (!smoke)
            Safe(() => history.Write(recentFile));
    }
    void ReturnHome()
    {
#if !ANDROID
        if (InRoom) { LeaveRoomDialog(false, true); return; }
#endif
        ShowHome(false, true);
    }
    void ShowHome(bool intro, bool resume)
    {
        if (welcome != null)
            return;
        scriptFlush?.Invoke();
        ClosePopup();
        if (Playing)
            Toggle();
        StopSounds();
        messageUntil = 0;
        drag = "";
        fastMetronome = false;
        welcome = new Welcome(this, intro, resume);
        stage.Add(welcome);
        welcome.Show();
    }
    void EnterEditor()
    {
        if (welcome == null)
            return;
        var old = welcome;
        welcome = null;
        old.Hide();
        old.Expire();
    }
    void StartDocument(Document next, string? audio = null, int targetPage = 0)
    {
        RequireOffline();
        EndProjectField();
        ClearReview();
        CloseExtensions();
        companion = null;
        lastCompileResult = null;
        lockedStreams.Clear();
        mutedStreams.Clear();
        doc = next;
        chart = new();
        timingIndex = -1;
        pointScroll = 0;
        browsingPoints = false;
        full = compact = false;
        page = PreferredPage(targetPage);
        tool = 0;
        Reload();
        Background(null);
        ChangeTrack(audio);
        EnterEditor();
    }
    void CreateProject()
    {
        RequireOffline();
        var d = Popup("新建项目", 650, 425);
        d.Caption("曲名", 30, 121, 18, bright);
        d.Caption("艺术家", 30, 185, 18, bright);
        d.Caption("初始 BPM", 30, 249, 18, bright);
        DialogField song = null!, artist = null!, tempo = null!;
        d.InitialFocus = song = d.Field("", 166, 99, 454, () => d.Focus(artist), "未命名谱面");
        artist = d.Field("", 166, 163, 454, () => d.Focus(tempo), "选填");
        tempo = d.Field("120", 166, 227, 454, Create);
        d.Caption("创建后可在 Setup 页面载入音乐和背景。", 30, 306);
        d.Actions("创建项目", Create);
        void Create()
        {
            if (!double.TryParse(tempo.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) ||
               !double.IsFinite(bpm) || bpm < 1 || bpm > 1000)
                throw new FormatException("BPM 范围为 1 至 1000");
            var next = new Document();
            string src = Document.Set(next.Text, "title", string.IsNullOrWhiteSpace(song.Text) ? "未命名谱面" : song.Text.Trim());
            src = Document.Set(src, "artist", artist.Text.Trim());
            next.Change(Document.Set(src, next.Key, "\n(" + Number(bpm) + "){4},,,,E"));
            if (next.Read().Errors.Count != 0)
                throw new FormatException("请检查初始 BPM");
            if (UnsavedWork)
                Confirm("放弃未保存的更改？", title + "  ·  当前谱面有未保存的内容。", "放弃并新建", () => StartDocument(next), d.Close);
            else
            {
                StartDocument(next);
                d.Close();
            }
        }
    }
    void OpenExample() => OpenExample(false);
    void OpenExample(bool alpha) => Discard(() =>
    {
        StartDocument(new Document(alpha ? Document.AlphaDemo : Document.Demo), DemoTrack.Create(data), alpha ? 3 : 1);
        Seek(1120);
    });
    void OpenRecent(RecentProject item)
    {
        if (string.Equals(doc.Path, item.FileName, StringComparison.OrdinalIgnoreCase))
        {
            EnterEditor();
            return;
        }
        if (!File.Exists(item.FileName))
        {
            Confirm("找不到这个项目", item.FileName, "移出列表", () => RemoveRecent(item));
            return;
        }
        Discard(() => Open(item.FileName));
    }
    void RemoveRecent(RecentProject item)
    {
        history.Remove(item);
        WriteHistory();
        welcome?.RefreshList();
    }
}
