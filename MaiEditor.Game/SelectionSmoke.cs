// 通过框架输入测试实际绘制的物件中心、框选边界和拖动定位。仅使用内存谱面与静音虚拟轨道。
#if !ANDROID
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    void SelectionSmoke()
    {
        SetMaster(0);
        cfg.Sfx = 0;
        var w = new WindowChecks(this, "selection");
        const string notes = "\n(120){4}1/3/5/7,2/4/6/8,1h[4:2]/3-6[4:2]/5/A5/7,,,,,,,E";
        StartDocument(new Document(Document.Set(Document.Empty, "inote_5", notes)), null, 1);
        string original = doc.Text;
        bool Only(params string[] names) => selected.Count == names.Length &&
            selected.Select(n => n.Raw).Order().SequenceEqual(names.Order());
        Vector2 At(double time, int lane) => new(Tx(time), NoteTracks.Centre(lane));
        void BoxDrag(Vector2 from, Vector2 to)
        {
            w.KeyState(Key.ShiftLeft, true);
            w.Drag(from, to);
            w.KeyState(Key.ShiftLeft, false);
        }

        w.Until("编排页同时有圆盘目标和分行的时间轴头部", () =>
            page == 1 && track.IsLoaded && timelineHits.Count == 13 && targets.Any(t => t.n.Raw == "1"));
        w.Do(() =>
        {
            var start = At(0, 3) - new Vector2(21, 7);
            w.Move(start);
            w.KeyState(Key.ShiftLeft, true);
            w.MouseState(MouseButton.Left, true);
            w.Move(At(500, 5) + new Vector2(20, 7));
            w.KeyState(Key.ShiftLeft, false);
            w.Check(SelectingNotes && Math.Abs(NoteBox(true).Height - 50) < 1, "选框跟随指针高度，提前松开 Shift 不切换手势");
        }, 400);
        w.Shot("timeline");
        w.Do(() =>
        {
            w.MouseState(MouseButton.Left, false);
            w.Check(Only("3", "4", "5"), "只选中两拍内第三到五轨的物件");
            BoxDrag(At(500, 6) + new Vector2(18, 6), At(500, 6) - new Vector2(18, 6));
            w.Check(Only("6"), "反向拖动替换选区，同拍其他轨不受影响");
            var row = timelineHits.Single(h => h.Note.Raw == "A5");
            BoxDrag(new(row.X - 14, row.Y - 3), new(row.X + 14, row.Y + 3));
            w.Check(Only("A5"), "同拍同轨分行可单独选择");
            BoxDrag(At(1000, 1) + new Vector2(2, -6), At(1200, 1) + new Vector2(0, 6));
            w.Check(Only(), "覆盖图标边缘但未包含物件中心时不选");
            BoxDrag(At(1800, 1) - new Vector2(0, 6), At(2700, 3) + new Vector2(0, 6));
            w.Check(Only(), "Hold 中段、尾点和 Slide 路径、尾点均不触发选择");
            BoxDrag(At(2000, 1), At(900, 2));
            w.Check(Only("1h[4:2]"), "从尾点起拖也能选中正好压在框线上的物件头");
            w.Check(doc.Text == original && Time < 1, "从尾点起拖不改变时长和播放位置");

            w.KeyState(Key.ShiftLeft, true);
            w.Click(At(0, 7));
            w.Check(Only("7") && !ObjectDrag, "Shift 单击保留原来的物件点选");
            w.Move(At(0, 3));
            w.MouseState(MouseButton.Left, true);
            w.Move(At(500, 6));
            w.Click(At(500, 6), MouseButton.Right);
            w.MouseState(MouseButton.Left, false);
            w.KeyState(Key.ShiftLeft, false);
            w.Check(Only("7") && !SelectingNotes, "右键取消时间轴框选保留原选择");
            void CheckDrag(double time, string mode, string message)
            {
                var p = At(time, 1);
                w.Move(p);
                w.MouseState(MouseButton.Left, true);
                w.Move(p + new Vector2(68, 0));
                w.Check(drag == mode && Only("1h[4:2]"), message);
                w.Click(p, MouseButton.Right);
                w.MouseState(MouseButton.Left, false);
            }
            CheckDrag(1000, "move", "普通拖动物件头仍能调时");
            CheckDrag(2000, "tail", "普通拖动 Hold 尾点仍能调长");
            w.Check(!ObjectDrag && doc.Text == original && Time < 1, "取消调时和调长不改谱或定位");
        });
        w.Do(() =>
        {
            Vector2 outside = new(DiscLeft + DiscWidth - 12, NoteTracks.Bottom + 12);
            w.Check((outside - centre).Length > R * 1.18f, "从原半径限制以外的空白起拖");
            w.Move(outside);
            w.MouseState(MouseButton.Left, true);
            w.Move(centre + new Vector2(12, -R * .72f));
            w.Check(SelectingNotes, "圆外按下能开始框选");
        });
        w.Shot("disc");
        w.Do(() =>
        {
            w.MouseState(MouseButton.Left, false);
            w.Check(Only("1"), "圆外拖入选中右上方物件");
            w.Drag(centre + new Vector2(12, -R * .72f), new(W - 50, 25));
            w.Check(Only("1"), "拖出圆盘并跨过编辑区边缘仍按圆盘目标选择");
            w.Move(new(DiscLeft + 10, NoteTracks.Bottom + 10));
            w.MouseState(MouseButton.Left, true);
            w.Move(centre);
            w.Press(Key.Escape);
            w.MouseState(MouseButton.Left, false);
            w.Check(!SelectingNotes && Only("1"), "取消圆盘框选保留原选择");
            w.Click(centre);
            w.Check(Only(), "单击空白清除选择");
            w.Press(Key.Number2);
            w.Click(new(DiscLeft + 12, NoteTracks.Bottom + 12));
            w.Check(tool == 1 && doc.Text == original, "放置工具仍受盘面范围限制");
            w.Press(Key.Number1);
            w.Drag(At(0, 8) - new Vector2(20, 0), At(0, 8) - new Vector2(120, 0));
        });
        w.Until("不按 Shift 在空白处拖动仍可定位", () => Time > 200 && selected.Count == 0);
        w.Do(() =>
        {
            Seek(0);
            w.Press(Key.Tab);
        });
        w.Until("收起侧栏后整个工作区用于框选", () => compact && discSelectArea.Width == W && Time < 1);
        w.Do(() =>
        {
            w.Drag(new(12, NoteTracks.Bottom + 12), new(W - 12, H - 62));
            w.Check(Only("1", "3", "5", "7"), "宽屏下从原侧栏位置起拖可选中四个物件");
            w.KeyState(Key.ControlLeft, true);
            w.Wheel(At(0, 2), 1);
            w.KeyState(Key.ControlLeft, false);
        });
        w.Until("时间轴放大", () => zoom < 5000 && Math.Abs(zoom - targetZoom) < .01);
        w.Do(() =>
        {
            BoxDrag(At(500, 6), At(500, 8) + new Vector2(30, 6));
            w.Check(Only("6", "8") && doc.Text == original, "缩放后从头部按下可选多个中心，原谱不变");
            w.Press(Key.Tab);
            EnterReview();
            review!.Single = false;
        });
        w.Until("双盘审阅进入可编辑新版", () => ReviewEditing && reviewDiscCount == 2);
        w.Do(() =>
        {
            w.Drag(new(discSelectArea.Right - 8, discSelectArea.Top + 8), new(10, discSelectArea.Bottom));
            w.Check(Only("1", "3", "5", "7") && selected.All(n => chart.Notes.Any(a => ReferenceEquals(n, a))),
                "审阅框选跨过原稿时仍只命中新版");
            const string streams = "\n(120){4}\n@*{4}3,4,*@\n1,2,E";
            StartDocument(new Document(Document.Set(Document.Empty, "inote_5", streams)), null, 1);
            ChooseStream(0);
        });
        w.Until("显示叠加流参照", () => ShowReferences && referenceTracks.Length == 2 && timelineHits.Count == 2);
        w.Do(() =>
        {
            BoxDrag(new(45, 58), new(timelineW - 8, NoteTracks.Bottom - 2));
            w.Check(Only(), "从图层栏起拖不会框选轨道物件");
            BoxDrag(new(trackGutter + 17, 58), new(timelineW - 8, NoteTracks.Bottom - 2));
            w.Check(Only("1", "2"), "八轨全框也排除参照流");
            w.Drag(new(DiscLeft + 10, NoteTracks.Bottom + 10), new(DiscLeft + DiscWidth - 10, H - 60));
            w.Check(Only("1"), "圆盘全框也排除参照流");
            w.Check(!Playing && Audio.AggregateVolume.Value == 0, "全程未播放声音");
        });
        w.Run();
    }
}
#endif
