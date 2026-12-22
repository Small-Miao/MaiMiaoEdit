namespace MaiEditor;

public partial class Studio
{
    Document? shownConflict;
    void CheckCompanion()
    {
        if (shownConflict != doc) shownConflict = null;
        if (modal || welcome != null || InRoom || shownConflict == doc) return;
        if (doc.HasConflict || doc.ProjectWarning != null) ShowCompanionChoice();
    }

    void ShowCompanionChoice()
    {
        if (modal) return;
        shownConflict = doc;
        if (doc.ProjectWarning is { } warning)
        {
            var notice = Popup("伴随工程已保护",710,310);
            notice.Caption(warning,30,116,17,gold,true).MaxWidth = 646;
            notice.Caption("可以继续查看标准谱，或打开独立副本另存。原工程不会被覆盖。",30,164,16);
            notice.Actions("打开独立副本",() =>
            {
                notice.Close();
                var copy = Document.Recover(doc.Text,Document.Empty);
                copy.Level = doc.Level;
                doc = copy;
                ClearReview();
                Reload();
            });
            return;
        }
        if (!doc.HasConflict) return;
        var dialog = Popup("标准谱与 Alpha+ 工程不一致",760,376);
        dialog.Caption("检测到外部修改    ·    " + string.Join("、",doc.Conflicts.Select(id => levels[id])),
            30,111,17,gold,true).MaxWidth = 694;
        dialog.Caption("采用标准谱会重新反编译变更的难度，保留旧工程源码。",30,158,17);
        dialog.Caption("沿用工程会在下次保存时重新生成标准谱。现在不会写入文件。",30,195,17);
        dialog.Caption("未作选择前暂停编辑与保存。",30,247,16,muted);
        dialog.Button("采用标准谱",30,302,206,46,() => Resolve(ConflictResolution.Standard));
        dialog.Button("沿用工程",251,302,206,46,() => Resolve(ConflictResolution.Project));
#if !ANDROID
        dialog.Button("双盘对比",472,302,258,46,() =>
        {
            string compiled = doc.ProjectComparison();
            if (Playing) Toggle();
            if (!doc.Conflicts.Contains(doc.Level))
            {
                doc.Level = doc.Conflicts[0];
                Reload();
            }
            dialog.Close();
            review = new(compiled,doc.Text) { Single=false,SourceLabel="Alpha+ 编译版" };
            EnterReview();
        },true);
#endif
        void Resolve(ConflictResolution choice)
        {
            double at = Time;
            doc.ResolveConflict(choice);
            ClearReview();
            dialog.Close();
            page = PreferredPage(1);
            ReloadChart(doc.Reference?.Chart);
            Seek(at);
            Msg(choice == ConflictResolution.Standard ? "已采用标准谱，旧工程仍保留至保存时备份" : "已载入 Alpha+，保存后同步标准谱");
        }
    }
}
