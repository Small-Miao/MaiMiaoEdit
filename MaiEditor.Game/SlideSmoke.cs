using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void SlideSmoke()
    {
        string root = Path.GetFullPath(args.Contains("--window") ? "MaiEditor.VisualTests/window" : "MaiEditor.VisualTests");
        Directory.CreateDirectory(root);
        void Shot(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var shot = await Host.TakeScreenshotAsync();
                await shot.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, 600);
        }
        cfg.Sfx = 0;
        cfg.StarTrail = 160;
        cfg.StarLinger = 350;
        var map = Document.Set(Document.Empty, "inote_5", "\n(120){4},,2q8[0.25##16:8]/1/4h[4:2]/6-2[4:2]*q4[4:2],,,,(240)2p8[4:3],,,,E");
        StartDocument(new Document(map), null, 1);
        void CheckSnap()
        {
            if (visibleRings.Count < 2)
                throw new InvalidOperationException("没有足够的节拍线");
            var a = visibleRings[0];
            var b = visibleRings[1];
            tool = 1;
            var point = KeyAt(3, "", a.Radius / R);
            cfg.RhythmLines = false;
            if (PlacementSnap(point) != null)
                throw new InvalidOperationException("关闭节拍线后仍在吸附");
            cfg.RhythmLines = true;
            cfg.AutoSeek = false;
            Place(point);
            if (focus == null || Math.Abs(focus.Time - a.Time) > .001)
                throw new InvalidOperationException("Tap 未吸附");
            tool = 2;
            down = KeyAt(6, "", a.Radius / R);
            mouse = KeyAt(6, "", b.Radius / R);
            BeginHold();
            drag = "";
            FinishHold(mouse.X - down.X);
            if (focus == null || Math.Abs(focus.End - Math.Max(a.Time, b.Time)) > .001)
                throw new InvalidOperationException("Hold 结束时间错误");
            File.WriteAllText(Path.Combine(root, "slide-test.txt"), $"OK BranchDetach BranchRejoin SlideDelay SlideResize HoldResize BranchCancel MoveGroup DiscDrag CrossBpm Undo Tap={a.Time} Hold={focus.Raw} End={focus.End}");
            Exit();
        }
        void DragAudit()
        {
            cfg.AutoSeek = true;
            double beforeTime = Time;
            string original = doc.Text;
            void GrabTail(int lane, int branch, double delta, bool start = false)
            {
                var t = timelineTails.First(hit => hit.Note.Lane == lane && hit.Branch == branch && hit.Start == start);
                down = mouse = new(t.X, t.Y);
                if (!BeginTimelineDrag(false, false) || dragBranch != branch)
                    throw new InvalidOperationException("尾点命中错误");
                mouse.X += (float)(delta / dragScale);
                UpdateObjectDrag();
                if (doc.Text != original || Math.Abs(Time - beforeTime) > 1 || dragGhosts.Count != 1)
                    throw new InvalidOperationException("拖动时提前改写或定位");
            }
            void UndoDrag()
            {
                doc.Undo();
                Reload();
                Seek(beforeTime);
                if (doc.Text != original || dragGhosts.Count != 0)
                    throw new InvalidOperationException("单步撤销失败");
            }
            void CheckDiscAndTempo()
            {
                var star = guideStars.First(s => s.Note.Lane == 2);
                down = mouse = star.Position;
                if (!BeginStarDrag())
                    throw new InvalidOperationException("圆盘引导星无法命中");
                mouse.X += (float)(250 / dragScale);
                UpdateObjectDrag();
                if (dragGhosts.Single().Slides[0].Duration != 1250)
                    throw new InvalidOperationException("圆盘横拖时长错误");
                ClearObjectDrag();
                down = KeyAt(2);
                BeginObjectDrag(star.Note, "lane");
                mouse = KeyAt(3);
                UpdateObjectDrag();
                if (dragGhosts.Single().Raw != "3q1[0.25##16:8]")
                    throw new InvalidOperationException("圆盘轨迹旋转预览错误");
                ClearObjectDrag();

                var later = timelineHits.First(t => t.Note.Raw == "2p8[4:3]");
                down = mouse = new(later.X, later.Y);
                if (!BeginTimelineDrag(false, false))
                    throw new InvalidOperationException("变速后物件无法命中");
                mouse.X -= (float)(1500 / dragScale);
                UpdateObjectDrag();
                var future = dragGhosts.Single();
                if (future.Time != 1500 || future.Slides[0].Duration != 1500)
                    throw new InvalidOperationException("跨 BPM 预览错误");
                FinishObjectDrag();
                var placed = chart.Notes.Single(n => n.Raw == future.Raw);
                if (placed.Time != future.Time || placed.End != future.End)
                    throw new InvalidOperationException("跨 BPM 放置与预览不一致");
                UndoDrag();
                var note = chart.Notes.First(n => n.Lane == 2);
                Select(note);
                DurationDialog(note, true);
                Shot("slide-timing", Edit);
            }
            void MoveGroup()
            {
                var head = timelineHits.First(t => t.Note.Lane == 2);
                down = mouse = new(head.X, head.Y);
                selected.Clear();
                foreach (var n in chart.Notes.Where(n => n.Time == head.Note.Time && n.Lane is 1 or 2))
                    selected.Add(n);
                if (!BeginTimelineDrag(false, false) || drag != "move")
                    throw new InvalidOperationException("物件头命中错误");
                mouse.X += (float)(490 / dragScale);
                UpdateObjectDrag();
                if (dragGhosts.Count != 2 || dragGhosts.Any(n => n.Time != 1500))
                    throw new InvalidOperationException("成组移动虚影错误");
                Shot("move-ghost", () =>
                {
                    FinishObjectDrag();
                    if (chart.Notes.Count(n => n.Time == 1500 && n.Lane is 1 or 2) != 2)
                        throw new InvalidOperationException("移动落点错误");
                    UndoDrag();
                    Scheduler.AddDelayed(CheckDiscAndTempo, 200);
                });
            }
            void MoveBranch(string raw, double delta)
            {
                var hit = timelineHits.Single(t => t.Note.Raw == raw);
                down = mouse = new(hit.X, hit.Y);
                selected.Clear();
                if (delta > 0) selected.Add(timelineHits.Single(t => t.Note.Raw == "6-2[4:2]").Note);
                if (!BeginTimelineDrag(false, false) || grabbed != hit.Note || drag != "move")
                    throw new InvalidOperationException("Shared slide head did not pick the requested branch");
                mouse.X += (float)(delta / dragScale);
                UpdateObjectDrag();
                if (dragGhosts.Single().Raw != raw)
                    throw new InvalidOperationException("Branch preview includes a sibling");
                FinishObjectDrag();
            }
            if (timelineHits.Count(t => t.Note.Lane == 6) != 2)
                throw new InvalidOperationException("Expected two independent timeline heads for the shared slide");
            MoveBranch("6q4[4:2]", 125);
            if (!chart.Notes.Any(n => n.Raw == "6-2[4:2]" && n.Time == 1000) || !chart.Notes.Any(n => n.Raw == "6q4[4:2]" && n.Time == 1125))
                throw new InvalidOperationException("Moving a branch failed to detach it");
            Scheduler.AddDelayed(() =>
            {
                MoveBranch("6q4[4:2]", -125);
                if (!chart.Notes.Any(n => n.Raw == "6-2[4:2]*q4[4:2]") || focus?.Raw != "6q4[4:2]")
                    throw new InvalidOperationException("Moving back failed to merge and preserve branch selection");
                ShowAlpha(note: focus);
                if (alphaDesk is not { Raw: "6q4[4:2]", CanApply: true })
                    throw new InvalidOperationException("Alpha preview rejected the rejoined branch");
                dialogs.Peek().Close();
                doc.Undo();
                UndoDrag();
                Scheduler.AddDelayed(DelaySlide, 200);
            }, 200);
            void DelaySlide()
            {
                GrabTail(2, 0, 250, true);
                if (dragGhosts.Single().Raw != "2q8[16:8]")
                    throw new InvalidOperationException("起滑等待预览错误");
                Shot("slide-delay", () =>
                {
                    FinishObjectDrag();
                    if (focus?.Slides[0].Delay != 500 || focus.Slides[0].Duration != 1000)
                        throw new InvalidOperationException("拖动起滑点影响了滑动时长");
                    UndoDrag();
                    Scheduler.AddDelayed(ResizeSlide, 150);
                });
            }
            void ResizeSlide()
            {
                GrabTail(2, 0, 470);
                if (dragGhosts[0].Slides[0].Duration != 1500)
                    throw new InvalidOperationException("拖动星星的虚影时长错误");
                Shot("slide-resize", () =>
                {
                    FinishObjectDrag();
                    if (focus?.Raw != "2q8[0.25##16:12]" || Math.Abs(Time - beforeTime) > 1)
                        throw new InvalidOperationException($"拖动星星提交错误 {focus?.Raw} {Time} {beforeTime}");
                    UndoDrag();
                    Scheduler.AddDelayed(() =>
                    {
                        GrabTail(4, -1, -240);
                        if (dragGhosts[0].Hold != 750)
                            throw new InvalidOperationException("长按虚影时长错误");
                        Shot("hold-ghost", () =>
                        {
                            FinishObjectDrag();
                            if (focus?.Hold != 750)
                                throw new InvalidOperationException("长按尾点提交错误");
                            UndoDrag();
                            Scheduler.AddDelayed(() =>
                            {
                                GrabTail(6, 1, 250);
                                if (dragGhosts[0].Raw != "6-2[4:2]*q4[16:10]")
                                    throw new InvalidOperationException("多分支尾点错误");
                                ClearObjectDrag();
                                if (doc.Text != original || dragGhosts.Count != 0)
                                    throw new InvalidOperationException("取消拖动失败");
                                MoveGroup();
                            }, 150);
                        });
                    }, 150);
                });
            }
        }
        void Edit()
        {
            var d = dialogs.Peek();
            ((DialogField)d.InitialFocus!).Text = "6";
            d.Submit!();
            if (modal || focus == null || Math.Abs(focus.Slides[0].Duration - 750) > .001)
                throw new InvalidOperationException("滑动时长吸附失败");
            StarPreviewDialog();
            Shot("star-options", () =>
            {
                dialogs.Peek().Close();
                selected.Clear();
                Seek(170);
                tool = 1;
                Scheduler.AddDelayed(() => { if (visibleRings.Count > 0) mouse = KeyAt(3, "", visibleRings[0].Radius / R); }, 300);
                Shot("ring-placement", CheckSnap);
            });
        }
        Scheduler.AddDelayed(() =>
        {
            Seek(870);
            Shot("slide-arrows", () =>
            {
                Seek(1720);
                Shot("slide-trail", DragAudit);
            });
        }, 450);
    }
}
