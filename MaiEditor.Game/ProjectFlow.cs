using osu.Framework.Audio;
using osu.Framework.Bindables;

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
        doc = next;
        chart = new();
        timingIndex = -1;
        pointScroll = 0;
        browsingPoints = false;
        full = compact = false;
        page = PreferredPage(targetPage);
        tool = 0;
        Reload();
        ClearBackdrops();
        ChangeTrack(audio);
        EnterEditor();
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
            Confirm(Ui.Tr("找不到这个项目"), item.FileName, Ui.Tr("移出列表"), () => RemoveRecent(item));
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
