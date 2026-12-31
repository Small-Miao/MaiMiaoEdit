#if !ANDROID
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void LayerSmoke()
    {
        master.Value = 0;
        cfg.Muted = true;
        var w = new WindowChecks(this, "layers");
        const string source = """
            &title=Layers
            &inote_5=
            (120){4}<TEXT*("主谱",4:2)>1,
            @*{8}(240)<TEXT*("副旋律",4:2)><SV*0.8>3b,4,5,6h[1:8],*@
            @{4}<HS*1.25>7h[4:1],8,3h[1:12],
            2,6,5,3,7,1,4,E
            """;
        Vector2 Row(int id, int x) => new(x, layerTop + (id - layerOffset) * layerHeight + 16);
        void Pick(string name)
        {
            int i = menuItems.FindIndex(m => m.Title == name);
            w.Check(i >= 0, name);
            w.Click(popup!.Position + new Vector2(50, menuTop + menuRow * (i + .5f)));
        }
        w.Do(() =>
        {
            StartDocument(new Document(source), null, 1);
            w.Check(chart.Errors.Count == 0, string.Join(" ", chart.Errors.Select(e => e.Message)));
            cfg.ComposeEffects = true;
            Seek(500);
        });
        w.Until("默认主谱写入，三层都可见", () => layers.Count == 3 && !layers.Filtered && EditStream == 0 &&
            LayerWidth == layerPanelWidth && timelineHits.Count(t => t.Note.Time == 500) == 3 && EditMap == chart);
        w.Until("底部下半区同时显示两条重合的叠加流，主谱不占行", () => streamTicks?.Height == 2);
        w.Do(() => w.Move(new(414, 62)));
        w.Shot("all");
        w.Do(() => w.Click(Row(1, 70)));
        w.Until("点击名称只切换写入与拍格", () => EditStream == 1 && EditMap.At(500).Bpm == 240 && !layers.Filtered &&
            EditMap.Notes.Count == chart.Notes.Count && timelineHits.Count(t => t.Note.Time == 500) == 3);
        w.Do(() => Put("1", 625));
        w.Until("多层同时显示时只写入目标层", () => focus is { Stream: 1, Time: 625 } && chart.Notes.Count == 16);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤销保留目标", () => doc.Text == source && EditStream == 1);
        w.Do(() => w.Click(Row(2, 17)));
        w.Until("隐藏后不渲染、不命中", () => !layers.Visible(2) && streamTicks?.Height == 1 && EditMap.Notes.All(n => n.Stream != 2) &&
            timelineHits.All(h => h.Note.Stream != 2) && timelineTails.All(h => h.Note.Stream != 2) && targets.All(h => h.n.Stream != 2));
        w.Do(() => w.Click(Row(1, 222)));
        w.Until("锁定层保留试听，移除命中", () => layers.Locked(1) && EditMap.Notes.Any(n => n.Stream == 1) &&
            events.Any(e => e.Name == "break") && timelineHits.All(h => h.Note.Stream == 0) && targets.All(h => h.n.Stream == 0));
        w.Do(() => { w.Press(Key.A, true); Safe(() => Put("6", 500)); });
        w.Until("全选和新增均不越过锁", () => selected.Count == 8 && selected.All(n => n.Stream == 0) &&
            doc.Text == source && message == Ui.Tr("请先解锁图层"));
        w.Shot("filtered");
        w.Do(() => { w.KeyState(Key.AltLeft, true); w.Click(Row(2, 17)); w.KeyState(Key.AltLeft, false); });
        w.Until("Alt 加眼睛独显，不保留灰色参照", () => layers.Solo == 2 && EditStream == 2 && !ShowReferences &&
            streamTicks == null && !events.Any(e => e.Name == "break") && EditMap.Notes.Count == 3 && LayerTimeline?.Captions.Count == 0);
        w.Do(() => w.Move(new(414, 62)));
        w.Shot("solo");
        w.Do(() => { page = 3; });
        w.Until("演出页跟随独显、过滤事件列表与时间轴", () => designShelf?.ListedEffects is [{ Stream: 2 }] &&
            designHits.Count > 0 && designHits.All(h => h.Clip.Token.Stream == 2) && DesignTarget == 2);
        w.Do(() => w.Click(Row(2, 177)));
        w.Until("再次独显恢复先前组合和锁定", () => layers.Solo == null && !layers.Visible(2) && layers.Locked(1) &&
            DesignTarget == 1 && designHits.Any(h => h.Clip.Token.Stream == 1) && designShelf?.ListedEffects.All(t => t.Stream == 0) == true);
        w.Do(() => { w.Click(Row(1, 222)); w.Click(new(105, 56)); });
        w.Until("显示全部后仍向副流写入", () => layers.Target == 1 && !layers.Filtered && !layers.HasLocks && streamTicks?.Height == 2 &&
            designShelf?.ListedEffects.Any(t => t.Stream == 2) == true);
        w.Do(() => AddEffect("SV", "<SV*2>", 625));
        w.Until("演出新增事件归属目标层", () => designSelection is [{ Stream: 1, Raw: "<SV*2>" }]);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("演出单次撤销", () => doc.Text == source);
        w.Do(() => { w.Click(Row(1, 72)); w.Click(Row(1, 72)); }, 350);
        w.Until("双击名称弹出对话框", () => modal && dialogs.Peek().InitialFocus?.HasFocus == true);
        w.Do(() =>
        {
            dialogs.Peek().Card.Children.OfType<DialogField>().Single().Text = "副旋律";
            w.InDialog(520, 206);
        });
        w.Until("名称保存，事件索引仍正确", () => !modal && LayerName(1) == "副旋律" && chart.Notes.Count == 15);
        w.Shot("design");
        w.Do(() => w.Click(Row(1, 75), MouseButton.Right));
        w.Until("显示图层菜单", () => popup != null && menuItems.Count == 4);
        w.Do(() => Pick("复制图层"));
        w.Until("复制后切换至新层", () => layers.Count == 4 && layers.Target == 2 && LayerName(1) == "副旋律" &&
            chart.Notes.Count == 19 && chart.Notes.Count(n => n.Stream == 2) == 4);
        w.Do(() => w.Click(new(185, 56)));
        w.Do(() => Pick("删除图层"));
        w.Until("删除前确认", () => modal && layers.Count == 4);
        w.Do(() => w.InDialog(635, 218), 300);
        w.Until("删除当前层不伤及相邻层", () => !modal && layers.Count == 3 && chart.Notes.Count == 15 && LayerName(1) == "副旋律");
        w.Do(() => w.Click(new(150, 56)));
        w.Until("当前拍添加空层并保持其他层可见", () => layers.Count == 4 && layers.Target > 0 && !layers.Filtered &&
            boundLayers[layers.Target - 1].Raw == emptyStream && EditMap.Notes.Count == 15);
        w.Do(() => w.Click(new(222, 56)));
        w.Until("收起面板归还时间轴宽度", () => LayerWidth == 32 && trackGutter == 144);
        w.Do(() => w.Click(new(15, 55)));
        w.Until("重新展开", () => LayerWidth == layerPanelWidth && trackGutter == 352);
        w.Do(() =>
        {
            StartDocument(new Document("&inote_5=(120){4}" + string.Concat(Enumerable.Repeat("@*{4}1,*@", 12)) + "2,E"), null, 1);
            Seek(0);
        });
        w.Until("切谱重置显隐和锁定，密集重叠最多四行", () => layers.Count == 13 && layers.Target == 0 &&
            !layers.HasLocks && !layers.Filtered && layerOffset == 0 && streamTicks?.Height == StreamOverview.MaxRows);
        w.Do(() => w.Wheel(new(107, 106), -1));
        w.Until("滚轮只滚动图层", () => layerOffset == 1 && Time < 1);
        w.Do(() => w.Click(new(62, 56)));
        w.Until("触屏翻页", () => layerOffset == 5);
        w.Do(() => w.Click(Row(6, 178)));
        w.Until("长列表正确命中独显", () => layers.Solo == 6 && EditMap.Notes is [{ Stream: 6 }]);
        w.Do(() => w.Press(Key.F5));
        w.Until("整谱试听不受图层限制", () => full && EditMap == chart && EditMap.Notes.Count == 13 && LayerTimeline == chart.Alpha);
        w.Do(() => { if (Playing) Toggle(); w.Press(Key.Escape); });
        w.Until("退出后恢复图层", () => !full && layers.Solo == 6 && EditMap.Notes.Count == 1);
        w.Run();
    }
}
#endif
