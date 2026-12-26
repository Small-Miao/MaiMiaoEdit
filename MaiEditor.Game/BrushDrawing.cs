using Point2 = System.Numerics.Vector2;
namespace MaiEditor;

public partial class Studio
{
    bool brushMode => extensionShelf == null && slideMode == SlideMode.Brush;
    readonly List<Point2> stroke = [];
    SlideBrush.Match[] choices = [];
    int choice, strokeStart;
    double strokeTime;

    void ResetDrawing()
    {
        if (!pending.Active)
            converting = null;
        if (drag == "brush")
            drag = "";
        stroke.Clear();
        touchRoute = null;
        priorRoutes.Clear();
        route = 0;
        choices = [];
        choice = 0;
    }
    void SetSlideMode(SlideMode mode)
    {
        if (mode == slideMode)
            return;
        if (pending.Via != 0)
            pending.Undo();
        ResetDrawing();
        slideMode = mode;
        if (mode == SlideMode.Sensors)
            StartZoneRoute();
        activeNode = null;
    }
    void BeginStroke()
    {
        strokeStart = Lane(DiscPointer);
        if ((DiscPointer - centre).Length < .74f * R)
        {
            Msg(Ui.Tr("请从外圈按住左键起笔"));
            return;
        }
        if (pending.Active && pending.Last != strokeStart)
        {
            Msg(Ui.Tr("请从上一段的终点续画，或按 Enter 完成"));
            return;
        }
        if (pending.Segments.Any(s => s.Shape == "w"))
        {
            Msg(Ui.Tr("扇形只能单独绘制，请先完成当前 Slide"));
            return;
        }
        if (Playing)
            Toggle();
        strokeTime = pending.Active ? pending.Time : Snap(Time);
        if (session == null)
            selected.Clear();
        stroke.Clear();
        drag = "brush";
        SampleStroke();
    }
    void SampleStroke()
    {
        var p = (DiscPointer - centre) / R;
        var v = new Point2(p.X, p.Y);
        if (stroke.Count < 2048 && (stroke.Count == 0 || Point2.DistanceSquared(stroke[^1], v) >= .000225f))
            stroke.Add(v);
    }
    void EndStroke()
    {
        drag = "";
        SampleStroke();
        var radius = (DiscPointer - centre).Length / R;
        if (radius is < .7f or > 1.3f)
        {
            Msg(Ui.Tr("请在外圈松开鼠标，已保留之前的段落"));
            return;
        }
        var result = SlideBrush.Recognize(stroke, strokeStart, Lane(DiscPointer), !pending.Active || session != null && insertAt < 0 && !pending.Complete);
        if (result.Length == 0 || result[0].Error > .56)
        {
            Msg(Ui.Tr("未识别出滑型，请重画或分段绘制"));
            return;
        }
        if (!pending.Active)
            pending.Add(strokeStart, "auto", strokeTime);
        choices = result;
        choice = 0;
        AppendSegment(choices[0].Part);
    }
    void UndoStroke()
    {
        RemoveSegment();
        if (!pending.Complete && session == null && converting == null)
            pending.Clear();
        ResetDrawing();
    }
    void CycleStroke(int by)
    {
        if (!pending.Complete || choices.Length < 2)
            return;
        choice = (choice + by + choices.Length) % choices.Length;
        RemoveSegment();
        AppendSegment(choices[choice].Part);
    }
    void DrawStroke()
    {
        if (drag != "brush")
            return;
        for (int i = 1; i < stroke.Count; i++)
            Line(OnDisc(stroke[i - 1]), OnDisc(stroke[i]), 3.5f, cyan, .96f);
        var start = KeyAt(strokeStart);
        Ring(start.X, start.Y, 16, cyan, 32);
        if ((DiscPointer - centre).Length >= R * .7f)
        {
            var to = KeyAt(Lane(DiscPointer));
            Ring(to.X, to.Y, 19, gold, 32);
        }
        Dot(DiscPointer.X, DiscPointer.Y, 5, bright);
    }
    void SlideTools()
    {
        Btn(Ui.Tr("触摸区"), 18, 272, 102, () => SetSlideMode(SlideMode.Sensors), slideMode == SlideMode.Sensors, 35);
        Btn(Ui.Tr("逐点"), 129, 272, 102, () => SetSlideMode(SlideMode.Points), slideMode == SlideMode.Points, 35);
        Btn(Ui.Tr("画笔识别"), 240, 272, 102, () => SetSlideMode(SlideMode.Brush), brushMode, 35);
        if (slideMode == SlideMode.Sensors)
            ZoneTools();
        else if (brushMode)
        {
            if (pending.Complete && choices.Length > 0)
            {
                Btn("‹", 18, 318, 46, () => CycleStroke(-1), false, 33);
                var last = pending.Segments[^1];
                Label($"{last.From}{SlideDraft.Token(last)}     {choice + 1} / {choices.Length}", 180, 335, 18, cyan, true, true);
                Btn("›", 296, 318, 46, () => CycleStroke(1), false, 33);
                Label(Ui.Tr("从终点续画   ·   箭头或盘内滚轮切换滑型"), 18, 372, 15, bright);
            }
            else
            {
                Label(pending.Active ? Ui.F($"从 {pending.Last} 号键续画下一段") : Ui.Tr("在外圈按住左键，沿滑轨绘制"), 18, 334, 16, bright);
                Label(Ui.Tr("扇形示例    1 → 盘心 → 4 → 6 → 5"), 18, 365, 15, muted);
            }
            Label(Ui.Tr("Enter 完成    ·    Backspace 撤段    ·    Esc 取消"), 18, 400, 13, muted);
        }
        else
        {
            Label(pending.Active ? Ui.Tr("当前段    ") + (route == 0 ? Ui.Tr("自动") : routes[route]) : Ui.Tr("点击外圈设置起点"), 18, 331, 16, muted, true);
            Label(Ui.Tr("点击盘内控制点选曲线，再点外圈设终点"), 18, 362, 15, bright);
            Label(Ui.Tr("右键完成    ·    Backspace 撤点"), 18, 395, 14, muted);
        }
    }
}
