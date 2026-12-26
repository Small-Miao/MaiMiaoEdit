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
    // 保存草稿时记录来源文档，切换项目或协作房间时不误删其他项目的恢复文件。
    (WeakReference<Document> Owner, string FileName, string Text)? activeRecovery;
    void WriteRecovery(string path)
    {
        File.WriteAllText(path, doc.Text);
        activeRecovery = (new(doc), path, doc.Text);
    }

    void ReturnHome()
    {
        if (welcome != null || modal || full) return;
        ClosePopup();
        if (projectField != null && !CommitProjectField(projectField.Text)) return;
        if (!CanNavigate()) return;
#if !ANDROID
        if (InRoom) { LeaveRoomDialog(false, true); return; }
#endif
        if (!UnsavedWork) { ShowHome(false, true); return; }
        if (Playing) Toggle();
        var original = doc;
        var d = Popup(Ui.Tr("返回起始页前保存吗？"), 740, 268);
        var song = d.Caption(title, 30, 108, 21, bright, true);
        song.MaxWidth = 680;
        ((SpriteText)song).Truncate = true;
        d.Caption(Ui.Tr("选择「不保存」会放弃本次修改，保留上次保存的版本。"), 30, 151, 17).MaxWidth = 680;
        d.Button(Ui.Tr("取消"), 264, 196, 130, 46, d.Close);
        d.Button(Ui.Tr("不保存"), 406, 196, 144, 46, () =>
        {
            if (doc != original) return;
            // 不让「继续编辑」、同路径快速打开或自动恢复带回已放弃的正文。
            ClearActiveRecovery();
            d.Close();
            StartDocument(new Document());
            ShowHome(false, false);
        });
        d.Submit = () =>
        {
            if (doc != original) return;
            d.Close();
            Safe(SaveBeforeHome);
        };
        d.Button(Ui.Tr("保存"), 562, 196, 148, 46, d.Submit, true);
    }

    void ClearActiveRecovery()
    {
        // 全部本机项目共用一个恢复槽，只清理当前编辑确实写入且仍未变化的副本。
        if (activeRecovery is not { } copy || !copy.Owner.TryGetTarget(out var owner) || owner != doc) return;
        if (File.Exists(copy.FileName) && File.ReadAllText(copy.FileName) == copy.Text)
            File.Delete(copy.FileName);
        activeRecovery = null;
    }

    void SaveBeforeHome()
    {
        var original = doc;
        void Finish()
        {
            if (original != doc || UnsavedWork) return;
            ShowHome(false, true);
        }
#if ANDROID
        if (doc.Dirty) SaveDialog(false);
        Finish();
#else
        if (review?.HasDraft == true) throw new InvalidOperationException(Ui.Tr("请先发送或清空审阅草稿"));
        void AfterChart()
        {
            if (original != doc || doc.Dirty) return;
            if (ReviewDirty) SaveReviewDialog(Finish);
            else Finish();
        }
        if (!doc.Dirty) { AfterChart(); return; }
        if (!ReadyToSave()) return;
        if (doc.Path is { } path)
        {
            Save(path);
            AfterChart();
        }
        else Browse(FileModeChoice.Save, chosen =>
        {
            Save(chosen);
            Scheduler.Add(() => Safe(AfterChart));
        });
#endif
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
