namespace MaiEditor;

public partial class Studio
{
    void SlideWorkspace(SlideEditor edit)
    {
        var path = edit.Path;
        Panel(0, 240, Ui.Tr("Slide 编辑"));
        Label("SLIDE   /   " + Stamp(edit.Current.Time), 16, 198, 15, muted, true);
        Label(Ui.F($"键位 {edit.Current.Lane}    ·    {edit.Current.Slides.Count} 条分支"), 16, 232, 21, bright, true);
        Box(16, 266, 208, 1, line);
        bool busy = pending.Active || splitting || connection != null;
        if (!busy)
        {
            Btn(Caption(Ui.Tr("追加一段"), Cmd.Append), 16, 288, 208, () => BeginInsert(path.Parts.Count), true, 38);
            Btn(Ui.Tr("在当前段之前插入"), 16, 336, 208, () => BeginInsert(edit.Part));
            Btn(Ui.Tr("在当前段之后插入"), 16, 380, 208, () => BeginInsert(edit.Part + 1));
            Btn(Caption(Ui.Tr("拆分当前段"), Cmd.Split), 16, 424, 208, StartSplit);
            Btn(Caption(Ui.Tr("删除当前段"), Cmd.Delete), 16, 468, 208, () => RunSlideCommand(Cmd.Delete));
            Btn(Ui.Tr("反转路径"), 16, 512, 208, () => TryChangePath(_ => edit.Reverse()));
            Btn(Ui.Tr("撤销"), 16, 566, 99, () => RunSlideCommand(Cmd.Undo), edit.CanUndo);
            Btn(Ui.Tr("重做"), 125, 566, 99, () => RunSlideCommand(Cmd.Redo), edit.CanRedo);
            Label(Ui.Tr("拖动端点调整相邻段"), 16, 632, 15, muted);
            Label(Ui.Tr("双击轨迹拆分，右键更多操作"), 16, 661, 14, muted);
            Label(Ui.Tr("圆盘内点曲线标记更换滑型"), 16, 690, 14, muted);
            Btn(Ui.Tr("确认修改    Enter"), 16, 733, 208, () => EndSlideEdit(true), true, 40);
            Btn(Ui.Tr("放弃修改    Esc"), 16, 784, 208, () => EndSlideEdit(false));
        }
        else
        {
            Label(connection != null ? Ui.Tr("调整连接") : splitting ? Ui.Tr("选择新的连接点") : insertAt < 0 ? Ui.Tr("新建分支") : Ui.F($"插入第 {insertAt + 1} 段"), 16, 307, 19, cyan, true);
            Label(Ui.Tr("暂存于当前草稿"), 16, 347, 15, muted);
            Label(Ui.Tr("完成后可继续编辑其他段"), 16, 378, 15, muted);
            Btn(Ui.Tr("取消当前操作    Esc"), 16, 784, 208, CancelDrawing);
        }

        Panel(W - 360, 360, Ui.Tr("分支与段落"));
        if (connection is { } bridge)
        {
            Label(Ui.Tr("原曲线无法直接连接"), 18, 205, 20, blockedZone, true);
            Label(Ui.F($"需要连接 {bridge.From} → {bridge.To}，红色为建议路径"), 18, 250, 16);
            Btn(Ui.Tr("使用 ") + SlideDraft.Token(bridge) + Ui.Tr(" 连接"), 18, 294, 324, () => TryChangePath(retryConnection!, bridge), true);
            Btn(Ui.Tr("选择其他滑型"), 18, 341, 324, () => ConnectionMenu(bridge));
            Btn(Ui.Tr("取消本次操作"), 18, 388, 324, CancelDrawing);
        }
        else if (pending.Active)
        {
            Label(Ui.F($"从 {pending.Start} 号键开始"), 18, 200, 22, cyan, true);
            Label(Ui.F($"已绘制 {pending.Segments.Count} 段"), 18, 237, 16, muted);
            SlideTools();
            Btn(Ui.Tr("回退一步"), 18, 439, 154, UndoDraftPoint);
            Btn(Ui.Tr("完成    Enter"), 182, 439, 160, FinishSlide, true);
            Label(Ui.Tr("本次新增"), 18, 508, 15, muted);
            Label(pending.Start + string.Concat(pending.Segments.Select(SlideDraft.Token)), 18, 543, 20, cyan, true, false, 322);
        }
        else if (splitting)
        {
            Label(Ui.Tr("拆分第 ") + (edit.Part + 1) + Ui.Tr(" 段"), 18, 206, 22, cyan, true);
            Label(Ui.Tr("点击外圈绿色键位，生成两段连接。"), 18, 265);
            Label(Ui.Tr("保持原总时长，逐段模式按弧长分配。"), 18, 303, 15, muted);
            Btn(Ui.Tr("返回    Esc"), 18, 355, 324, CancelDrawing);
        }
        else
        {
            int count = edit.Current.Slides.Count;
            branchScroll = Math.Clamp(branchScroll, 0, Math.Max(0, count - 4));
            Btn("‹", 18, 182, 30, () => SelectPart((edit.Branch + count - 1) % count, 0));
            for (int j = 0; j < Math.Min(4, count); j++)
            {
                int k = branchScroll + j;
                Btn(Ui.Tr("分支 ") + (k + 1), 54 + j * 64, 182, 60, () => SelectPart(k, 0), k == edit.Branch, 34, cyan, 13);
            }
            Btn("›", 312, 182, 30, () => SelectPart((edit.Branch + 1) % count, 0));
            Btn(Ui.Tr("+  分支"), 18, 226, 102, () => BeginInsert(-1));
            Btn(Ui.Tr("复制分支"), 129, 226, 102, () => TryChangePath(_ => edit.DuplicateBranch()));
            if (count > 1)
                Btn(Ui.Tr("删除分支"), 240, 226, 102, () => TryChangePath(_ => edit.DeleteBranch()));
            else
                Label(Ui.Tr("保留主轨"), 291, 243, 14, muted, false, true);
            Label(Ui.F($"段落     {edit.Part + 1} / {path.Parts.Count}"), 18, 288, 16, muted, true);
            Label(Ui.Tr("滚轮浏览    ·    右键操作"), 189, 288, 13, muted);
            partScroll = Math.Clamp(partScroll, 0, Math.Max(0, path.Parts.Count - partRows));
            for (int j = 0; j < Math.Min(partRows, path.Parts.Count - partScroll); j++)
            {
                int k = partScroll + j;
                var s = path.Parts[k];
                float y = 310 + j * 38;
                string span = (edit.Unified ? "≈ " : "") + Ui.F($"{edit.PartDuration(k) / edit.Beat:0.###} 拍");
                Btn($"{k + 1:00}      {s.From}{SlideDraft.Token(s)}          {span}", 18, y, 276, () => SelectPart(edit.Branch, k), k == edit.Part, 33);
                Btn("⋯", 300, y, 42, () => { SelectPart(edit.Branch, k); PartMenu(mouse); }, false, 33);
            }
            Btn(Ui.Tr("共用总时长"), 18, 550, 158, () => edit.SetUnified(true), edit.Unified);
            Btn(Ui.Tr("逐段计时"), 184, 550, 158, () => edit.SetUnified(false), !edit.Unified);
            Btn(Ui.F($"等待    {path.Delay / edit.Beat:0.###} 拍"), 18, 596, 158, () => EditBeats(edit, Ui.Tr("等待时间"), path.Delay, edit.SetDelay));
            Btn(Ui.F($"总长    {path.Duration / edit.Beat:0.###} 拍"), 184, 596, 158, () => EditBeats(edit, Ui.Tr("分支总时长"), path.Duration, v => edit.SetDuration(v, true)));
            Btn(Ui.Tr("轨迹 Break"), 18, 640, 102, () => edit.SetBreak(!path.Break), path.Break, 34, gold);
            Btn(Ui.Tr("轨迹 Mine"), 129, 640, 102, () => edit.SetMine(!path.Mine), path.Mine, 34, mineTint);
            Btn(edit.Current.Hidden ? Ui.Tr("显示星头") : Ui.Tr("隐藏星头"), 240, 640, 102, () => ToggleHead(edit));
        }
        Box(18, 704, 324, 1, line);
        Label(Ui.Tr("SIMAI    /    草稿"), 18, 731, 15, muted, true);
        string raw = edit.Current.Raw;
        for (int row = 0; row < 3 && row * 31 < raw.Length; row++)
            Label(raw.Substring(row * 31, Math.Min(31, raw.Length - row * 31)) + (row == 2 && raw.Length > 93 ? "…" : ""),
                18, 758 + row * 22, 16, cyan, true, false, 323);
        if (!busy)
            Hit(18, 715, 324, 104, () => Input(Ui.Tr("编辑 Simai 草稿"), raw, edit.ReplaceRaw));
    }

    void EditBeats(SlideEditor edit, string label, double value, Action<double> apply) =>
        NumberDialog(Ui.F($"{label}（拍）  ·  吸附 1/{edit.Divisor} 拍"), value / edit.Beat, apply);
    static void ToggleHead(SlideEditor edit) =>
        edit.SetFlag(edit.Current.Flags.Contains('?') ? '?' : '!', !edit.Current.Hidden);
}
