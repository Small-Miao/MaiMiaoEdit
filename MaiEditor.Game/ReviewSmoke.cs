#if !ANDROID
using MaiEditor.Collaboration;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    void ReviewSmoke()
    {
        var w = new WindowChecks(this, "review");
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Review-");
        string musicFile = DemoTrack.Create(temp.FullName);
        string source = Path.Combine(temp.FullName, "maidata.txt");
        string output = Path.Combine(temp.FullName, "share.maireview");
        string original = Document.Set(Document.Empty, "inote_5", "\n(120){4},,1/5-1[4:2]/3h[4:1]/8h[4:1],B3,1b,4,6,,,,E");
        original = Document.Set(original, "inote_4", "(150){8}5,6,E");
        var next = new Document(original);
        next.Save(source);
        next.Set(next.Key, "\n(120){4},,2/5p1[4:2]/3h[4:2],E4,1b,7,4,,,,E");
        cfg.Master = cfg.Sfx = 0;
        string eachHold = SkinPath("hold_each");
        const string body = "这一拍把直线改成了 p 形，注意下一拍的接手。";
        Vector2 newCentre = default;
        float newRadius = 0;
        ReviewRow slide = null!;
        ReviewMark mark = null!;
        DialogField[] Fields() => dialogs.Peek().Card.Children.OfType<DialogField>().ToArray();
        bool Drawn(Texture texture, float min, float max) =>
            pool.Take(used).Any(s => ReferenceEquals(s.Texture, texture) && s.Alpha >= min && s.Alpha <= max);
        void Pick(string file)
        {
            Fields().Last().Text = file;
            dialogs.Peek().Submit!();
        }
        w.Do(() => StartDocument(next, musicFile, 1));
        w.Until("测试音乐载入", () => track.IsLoaded && Duration > 4000);
        w.Do(() => { Seek(775); EnterReview(); });
        w.Until("首屏直接编辑新版", () => Reviewing && reviewDiscCount == 1 && ReviewEditing && !modal);
        w.Shot("workspace");
        w.Do(() =>
        {
            w.Check(review!.Baseline == next.SavedText && review.Baseline != next.Text, "基线取最近一次磁盘存档");
            slide = review.Rows.First(r => r.Change?.After?.Raw == "5p1[4:2]");
            w.Check(slide.Change?.Before?.Raw == "5-1[4:2]", "新旧 Slide 一一对应");
            var deleted = review.Previous.Notes.Single(n => n.Raw == "8h[4:1]");
            w.Check(review.BeforeNotes[deleted] == new NoteHighlight(removedColour, true) && review.Removed.Contains(deleted) &&
                review.AfterNotes.Values.All(v => v == new NoteHighlight(changeColour)), "删除为红色，新增和修改为绿色轮廓");
            w.Check(holdSlices[eachHold].All(t => Drawn(t, .28f, .31f) && Drawn(t, .93f, 1)) &&
                outlinedHolds[eachHold].All(t => Drawn(t, .93f, 1)), "删除 Hold 三段填充变淡，描边和新版实物保持亮度");
            w.Check(!targets.Any(t => ReferenceEquals(t.n, deleted)) && !markerTargets.Any(t => ReferenceEquals(t.Note, deleted)),
                "新版删除提示不抢占选择和拖动");
            w.Click(new(ReviewLeft + 87, ReviewListTop + Array.IndexOf(review.Rows, slide) * reviewRowHeight + 22));
        });
        w.Until("点击改动卡片跳到对应音符", () => review!.Selected == slide && focus?.Raw == "5p1[4:2]" && Math.Abs(Time - 1000) < 5);
        w.Do(() =>
        {
            reviewer = "小喵";
            w.Click(new(ReviewLeft - 77, H - 89));
        });
        w.Until("批注在右侧就地打开", () => ReviewTyping && !modal);
        w.Do(() =>
        {
            reviewDock!.Topic!.Input!.Text = body;
            w.Press(Key.Space);
            w.Check(!Playing && chart.Notes.Count == 7, "写批注时不触发编辑快捷键");
            reviewDock.Topic.Input.Text = body;
        });
        w.Shot("note");
        w.Do(() => w.Press(Key.Enter));
        w.Until("回车发布批注", () => review!.Marks.Count == 1 && !review.Writing);
        w.Do(() =>
        {
            mark = review!.Marks.Single();
            w.Check(ReviewDirty && mark.Lane == 5 && mark.Subject == "5p1[4:2]" && !mark.Old && mark.Time == 1000, "批注锚定在新版 Note");
            reviewer = "薄荷";
            w.Click(new(W - 226, H - 136));
        });
        w.Until("回复输入框获得焦点", () => ReviewTyping);
        w.Do(() =>
        {
            reviewDock!.Topic!.Input!.Text = "这处已修改，现在能接上了。";
            w.Press(Key.Enter);
        });
        w.Until("回复保留作者与时间", () => review!.Conversation?.Replies?.SingleOrDefault() is { Author: "薄荷", Created: > 0 });
        w.Shot("detail");
        w.Do(() => w.Click(new(W - 123, NoteTracks.Bottom + 30)));
        w.Until("解决讨论", () => review!.Conversation?.Resolved == true);
        w.Do(() => w.Click(new(ReviewLeft + 68, NoteTracks.Bottom + 31)));
        w.Until("从讨论返回改动列表", () => reviewDock!.Topic == null);
        w.Do(() =>
        {
            SelectReviewRow(slide, false);
            Seek(775);
            w.Move(new(151, 321));
            newCentre = centre;
            newRadius = R;
            w.KeyState(Key.Tab, true);
            w.Check(heldOriginal, $"按键进入对照 {compareKey} {IsActive.Value}");
        });
        w.Until("按住 Tab 临时查看原稿", () => previewingOld && !review!.Old && Math.Abs(Time - 775) < 8);
        w.Shot("single-old");
        w.Do(() =>
        {
            w.Check(newCentre == centre && R == newRadius, "Tab 对照保持圆盘中心与缩放不变");
            w.Check(originalHits.Any(t => t.Note.Raw == "8h[4:1]") && Drawn(holdSlices[eachHold][0], .28f, .31f),
                "原稿中半透明删除项仍能定位和批注");
            string earlier = doc.Text;
            w.Press(Key.Delete);
            w.Check(earlier == doc.Text && !ReviewEditing, "临时对照时禁止删除新版");
            w.KeyState(Key.Tab, false);
        });
        w.Until("松开 Tab 恢复编辑位置", () => ReviewEditing && !previewingOld && Math.Abs(Time - 775) < 8);
        w.Do(() => w.Click(new(Tx(1000), NoteTracks.Centre(3))));
        w.Until("八轨选择另一物件，跟随更新还原目标", () => focus?.Raw == "3h[4:2]" && ActiveChange?.After?.Raw == "3h[4:2]");
        w.Do(() => w.Click(new(Tx(2000), NoteTracks.Centre(1))));
        w.Until("选中未变动的 Tap 后清除旧的还原目标", () => focus?.Raw == "1b" && ActiveChange == null);
        w.Do(() => w.Drag(new(Tx(2000), NoteTracks.Centre(1)), new(Tx(2250), NoteTracks.Centre(1))));
        w.Until("直接在审阅时间轴拖动 Tap", () => chart.Notes.Any(n => n.Raw == "1b" && Math.Abs(n.Time - 2250) < 1) &&
            review!.Previous.Notes.Any(n => n.Raw == "1b" && Math.Abs(n.Time - 2000) < 1));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤销只回退这次拖动", () => chart.Notes.Any(n => n.Raw == "1b" && Math.Abs(n.Time - 2000) < 1));
        w.Do(() =>
        {
            SelectReviewRow(slide);
            loopA = 0;
            loopB = 500;
            w.Click(new(ReviewLeft - 220, H - 86));
        });
        w.Until("试听临时跨过外部循环终点", () => snippetEnd > 2000 && Playing && Time > 660);
        w.Until("试听结束回到所选物件并保留循环区间", () => snippetEnd < 0 && !Playing && Math.Abs(Time - 1000) < 8 && loopA == 0 && loopB == 500);
        w.Do(() =>
        {
            loopA = loopB = -1;
            Seek(775);
            w.Click(new(ReviewLeft - 73, NoteTracks.Bottom + 31));
        });
        w.Until("展开并排双盘", () => reviewDiscCount == 2 && ReviewEditing);
        w.Do(() => w.Check(markerTargets.Count(x => x.Note == focus) == 1 && targets.Count(x => x.n == focus) > 1,
            "Slide 可点击整条轨迹，选框只出现一次"));
        w.Do(() => w.Check(pool.Take(used).Where(s => s.Texture == holdSlices[eachHold][0] && s.Alpha < .4f)
            .Select(s => s.X < (originalCentre.X + centre.X) / 2).SequenceEqual([true]), "双盘只在原稿侧绘制删除提示"));
        w.Shot("dual");
        w.Do(() => w.Press(Key.F5));
        w.Until("F5 双盘共用音轨和播放头", () => Playing && full && reviewDiscCount == 2 && reviewDisplayTime == VisualTime);
        w.Shot("full");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() =>
        {
            if (Playing) Toggle();
            w.Check(!full && Reviewing, "退出全屏留在审阅页");
            NextReviewLevel();
        });
        w.Do(() =>
        {
            w.Check(doc.Level == 4 && review!.Rows.Length == 0, "另一难度不混入批注与变更");
            NextReviewLevel();
            Seek(1750);
        });
        w.Do(() =>
        {
            w.Check(doc.Level == 5 && review!.Rows.Any(r => r.Mark != null), "返回原难度恢复列表");
            w.Move(new(Tx(2130), NoteTracks.Centre(8)));
        });
        w.Do(() => w.Click(new(Tx(2130), NoteTracks.Centre(8)), MouseButton.Right));
        w.Until("八轨右键定位空白处", () => ReviewTyping && !modal);
        w.Do(() =>
        {
            reviewDock!.Topic!.Input!.Text = "这里再加一个 Touch";
            w.Press(Key.Enter);
        });
        w.Do(() =>
        {
            w.Check(review!.Marks.Last().Lane == 8 && Math.Abs(review.Marks.Last().Time - 2130) < 5, "保留指定轨和时间");
            w.Press(Key.Number5);
            Seek(4000);
        });
        w.Do(() => w.Click(KeyAt(7, "B")));
        w.Until("讨论旁直接点击右盘放置 Touch", () => Reviewing && review!.Conversation != null && chart.Notes.Any(n => n.Raw == "B7"));
        w.Shot("editing");
        w.Do(() =>
        {
            w.Check(review!.Previous.Notes.All(n => n.Raw != "B7") && review.Changes.Any(c => c.After?.Raw == "B7"), "改动只进入新版");
            w.Check(doc.Dirty && ReviewDirty, "谱面与审阅包分别标记未保存");
            FinishDiscussion();
            w.Press(Key.Number1);
            SelectReviewRow(review.Rows.First(r => r.Change?.Before?.Raw == "8h[4:1]"));
        });
        w.Do(() => w.Click(new(ReviewLeft - 362, H - 85)));
        w.Until("一次还原删除的 Hold", () => chart.Notes.Any(n => n.Raw == "8h[4:1]") && chart.Notes.Any(n => n.Raw == "B7") &&
            review!.Removed.All(n => n.Raw != "8h[4:1]") && CanUndoRestore && ReviewFooterMessage);
        w.Shot("undo-restore");
        w.Do(() => w.Click(new(ReviewLeft - 386, H - 85)));
        w.Until("撤销还原，保留其他编辑", () => chart.Notes.All(n => n.Raw != "8h[4:1]") && chart.Notes.Any(n => n.Raw == "B7") &&
            review!.Removed.Any(n => n.Raw == "8h[4:1]") && !CanUndoRestore);
        w.Do(() => { Seek(780); w.Click(new(W - 128, NoteTracks.Bottom + 31)); });
        w.Until("从列表保存审阅", () => modal && dialogs.Peek().Submit != null);
        w.Do(() => w.InDialog(120, 224));
        w.Shot("save");
        w.Do(() => dialogs.Peek().Submit!());
        w.Do(() => Pick(output));
        w.Until("写入审阅包", () => !ReviewDirty && review?.File == output && File.Exists(output) && modal);
        w.Do(() =>
        {
            w.Check(doc.Dirty && Document.Open(source).Text == next.SavedText, "另存对照未覆盖源文件");
            w.Check(ReviewFile.Read(output).Music?.Included == true, "只在明确勾选时附带音乐");
            dialogs.Peek().Close();
            StartDocument(new Document(), null, 1);
        });
        w.Do(BrowseReview);
        w.Do(() => Pick(output));
        w.Until("接收端先确认音轨", () => modal && dialogs.Peek().Submit != null && Fields().Length == 0);
        w.Shot("consent");
        w.Do(() => dialogs.Peek().Submit!());
        w.Until("重新载入两版及音乐", () => Reviewing && !modal && audioFile.EndsWith(".wav") && track.IsLoaded && Duration > 4000);
        w.Until("恢复交接时的播放位置", () => Math.Abs(Time - 780) < 9);
        w.Do(() =>
        {
            w.Check(!ReviewDirty && review!.Baseline == next.SavedText && doc.Text == next.Text, "精确恢复两份谱面");
            w.Check(review!.Marks.Count == 2 && review.Marks.First() with { Replies = null } == (mark with { Resolved = true }) && review.Marks.First().Replies?.Single().Author == "薄荷", "署名、内容、处理状态和锚点保留");
            w.Check(doc.Path == null, "接收者没有原文件的写入路径");
            w.Move(new(51, 300));
        });
        w.Shot("opened");
        w.Do(() =>
        {
            var old = Document.Set(Document.Empty, "inote_5", "(120){4},,1/1/3x/5-1[4:2]/A8/Ch[4:2],,,,,E");
            StartDocument(new Document(Document.Set(old, "inote_5", "(120){4},,1,,,,,E")), null, 1);
            review = new(old, doc.Text);
            EnterReview();
            Seek(865);
        });
        w.Until("同拍删除和保留的物件分别匹配", () => review!.Removed.Count == 5 && Math.Abs(reviewDisplayTime - 865) < 9);
        w.Do(() =>
        {
            w.Check(targets.Count == 1 && ReferenceEquals(targets[0].n, chart.Notes[0]) && PickDisc(targets[0].p) != null,
                "同轨重叠时优先命中新版 Tap，删除的轨迹不参与命中");
            w.Check(Drawn(Skin("tap"), .93f, 1) && Drawn(Skin("tap_each"), .28f, .31f) && Drawn(Skin("tap_ex"), .28f, .31f),
                "同位 Tap 仍明亮，删除的 Tap 与 EX 叠层变淡");
            w.Check(pool.Take(used).Count(s => s.Texture == Skin("touch_each") && s.Alpha is >= .28f and <= .31f) == 4 &&
                Drawn(Skin("touch_point_each"), .28f, .31f), "删除同押 Touch 的四片和中心点一起变淡");
            w.Check(Enumerable.Range(0, 4).All(i => Drawn(Skin("touchhold_" + i), .28f, .31f)) &&
                pool.Take(used).Count(s => s.Texture == Skin("touch_point_each") && s.Alpha is >= .28f and <= .31f) == 2,
                "删除同押 Touch Hold 的四色扇片和两个同押中心点一起变淡");
            // 滑轨出场有独立淡入，红边保留当帧亮度，箭头只取其三成。
            float arrow = pool.Take(used).Where(s => s.Texture == Skin("slide")).Select(s => s.Alpha).DefaultIfEmpty().Max();
            float edge = pool.Take(used).Where(s => s.Texture == ChangeMask("slide")).Select(s => s.Alpha).DefaultIfEmpty().Max();
            w.Check(Drawn(Skin("star_each"), .28f, .31f) && edge > .5f && Math.Abs(arrow - edge * .3f) < .0001f,
                $"删除的星头和箭头变淡，轨迹保留出场动画（填充 {arrow:0.000}，描边 {edge:0.000}）");
        });
        w.Shot("deleted");
        w.Do(() => Seek(1750));
        w.Until("删除 Slide 的引导星仅作半透明提示", () => Drawn(Skin("star"), .28f, .31f) && targets.Count == 0 && guideStars.Count == 0);
        w.Do(() =>
        {
            var path = args.FirstOrDefault(s => !s.StartsWith("--", StringComparison.Ordinal));
            var dense = path == null ? new Document(Document.Set(Document.Empty, "inote_5",
                "(175){16}" + string.Concat(Enumerable.Repeat("1,2,3,4,5,6,7,8,", 250)) + "E")) : Document.Open(path);
            dense.Level = 5;
            StartDocument(dense, null, 1);
            review = new(Document.Set(Document.Empty, "inote_5", "(175){4}E"), doc.Text);
            EnterReview();
        });
        w.Until("千条改动首次打开可滚动", () => review!.Rows.Length > 1000 && reviewDock!.Scroll.ScrollableExtent > 50000);
        w.Do(() => w.Wheel(new(W - 195, ReviewListTop + 112), -6));
        w.Until("滚动长审阅列表", () => reviewDock!.Scroll.Current > 120);
        w.Do(() => SelectReviewRow(review!.Rows[0]));
        w.Until("选中第一项后返回列表开头", () => review!.Index == 0 && reviewDock!.Scroll.Current < 1);
        w.Do(() => w.Press(Key.PageUp));
        w.Until("鼠标停留在滚动列表时 PageUp 仍然跳转", () => review!.Index == review.Rows.Length - 1);
        w.Until("从开头向前绕至最后一处改动", () => review!.Index == review.Rows.Length - 1 &&
            Math.Abs(reviewDock!.Scroll.Current - reviewDock.Scroll.ScrollableExtent) < 2);
        w.Shot("dense");
        w.Do(() => w.Click(new(ReviewLeft + 280, NoteTracks.Bottom + 92)));
        w.Until("从大量差异筛至空讨论列表", () => review!.Rows.Length == 0 && reviewDock!.Scroll.ScrollableExtent == 0);
        w.Do(() => w.Click(new(ReviewLeft + 169, NoteTracks.Bottom + 92)));
        w.Until("重新显示改动回到首行", () => review!.Rows.Length > 1000 && reviewDock!.Scroll.Current < 1 && reviewDock.Scroll.ScrollableExtent > 50000);
        w.Do(() => StartDocument(new Document(), null, 1));
        w.Run(() =>
        {
            foreach (var file in temp.EnumerateFiles()) file.Delete();
            temp.Delete();
        });
    }
}
#endif
