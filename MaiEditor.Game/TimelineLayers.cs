using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    const int layerPanelWidth = 240, layerRows = 4, layerHeight = NoteTracks.Height / (layerRows + 1);
    const int layerTop = NoteTracks.MenuHeight + layerHeight;
    const int eyeEnd = 34, nameEnd = 151, soloEnd = 205;
    bool layersCollapsed;
    int layerOffset;
    string[] layerNames = [];

    int LayerWidth => LayerSurface && session == null && layers.Count > 1 ? layersCollapsed ? 32 : layerPanelWidth : 0;
    bool OverLayers => LayerWidth > 0 && Over(0, NoteTracks.MenuHeight, LayerWidth, NoteTracks.Height);
    int HoverLayer => !OverLayers || layersCollapsed || mouse.Y < layerTop ? -1 : layerOffset + ((int)mouse.Y - layerTop) / layerHeight;
    bool OverLayerName => mouse.X is >= eyeEnd and < nameEnd && HoverLayer >= 0 && HoverLayer < layers.Count;

    static readonly string[] layerPalette = [cyan, "FFA980", "B7A0FF", "74CAFF", "FF92BA", "C7E47F", "F6C95E", "65D8C9"];
    static string LayerColour(int id) => layerPalette[id % layerPalette.Length];
    string LayerName(int id) => (uint)id < layerNames.Length && layerNames[id].Length != 0 ? layerNames[id] : StreamCaption(id);

    string TargetLabel => Ui.Tr(!layers.Visible(ActiveLayer) ? "已隐藏" : layers.Locked(ActiveLayer) ? "已锁定" : "写入") +
        " · " + LayerName(ActiveLayer);

    void ScrollLayers(int by) => layerOffset = Math.Clamp(layerOffset + by, 0, Math.Max(0, layers.Count - layerRows));
    void RevealLayer()
    {
        layerOffset = Math.Clamp(layerOffset, Math.Max(0, layers.Target - layerRows + 1), layers.Target);
        ScrollLayers(0);
    }

    void ChangeLayers(Action change, bool follow = false)
    {
        if (pending.Active || converting != null || DrawingExtension) CancelDrawing();
        activeNode = null;
        drag = "";
        ClosePopup();
        change();
        if (message == Ui.Tr("请先解锁图层") || message == Ui.Tr("请先显示图层")) messageUntil = 0;
        layerReferences = false;
        if (follow) RevealLayer();
        if (follow) selected.Clear();
        if (page == 3) ClearEffects();
        PrepareStream();
        if (follow && ActiveLayer > 0 && Time < boundLayers[ActiveLayer - 1].Time)
            Seek(boundLayers[ActiveLayer - 1].Time);
    }

    void LayerMouse(MouseButton button, bool alt)
    {
        int id = HoverLayer;
        if (button == MouseButton.Right)
        {
            LayerMenu(id >= 0 && id < layers.Count ? id : layers.Target);
            return;
        }
        if (button != MouseButton.Left) return;
        if (layersCollapsed) { layersCollapsed = false; RevealLayer(); return; }
        if (id < 0)
        {
            if (mouse.X >= soloEnd) layersCollapsed = true;
            else if (mouse.X >= 168) LayerMenu(layers.Target);
            else if (mouse.X >= 132) CreateLayer(false);
            else if (mouse.X >= 80) ChangeLayers(layers.ShowAll);
            else if (layers.Count > layerRows) ScrollLayers(mouse.X < 40 ? -layerRows : layerRows);
            return;
        }
        if (id >= layers.Count) return;
        if (mouse.X >= soloEnd) ChangeLayers(() => layers.ToggleLock(id));
        else if (mouse.X >= nameEnd || alt && mouse.X < eyeEnd) ChangeLayers(() => layers.ToggleSolo(id), true);
        else if (mouse.X < eyeEnd) ChangeLayers(() => layers.ToggleVisible(id));
        else ChangeLayers(() => layers.Select(id), true);
    }

    void LayerMenu(int id)
    {
        bool editable = layers.Editable(id);
        ShowPopup(LayerName(id), [
            new(Ui.Tr("定位到开头"), () => { ChangeLayers(() => layers.Select(id), true); Seek(id == 0 ?
                (double)doc.FirstMilliseconds(doc.Level) : boundLayers[id - 1].Time); }),
            new(Ui.Tr("重命名图层"), editable ? () => RenameLayer(id) : null),
            new(Ui.Tr("复制图层"), id > 0 ? () => DuplicateLayer(id) : null),
            new(Ui.Tr("删除图层"), id > 0 && editable ? () => DeleteLayer(id) : null, Danger: true)
        ], mouse);
    }

    void RenameLayer(int id)
    {
        EnsureLayerWritable(id);
        var stream = id == 0 ? null : boundLayers[id - 1];
        string source = layerSource;
        Input(Ui.Tr("重命名图层"), LayerName(id), value =>
        {
            if (body != source) throw new FormatException(Ui.Tr("叠加流已变化，请重新选择"));
            EnsureLayerWritable(id);
            string text = LayerText.Rename(source, stream, value.Trim() == StreamCaption(id) ? "" : value);
            if (text != source) Commit(text);
        });
    }

    void DuplicateLayer(int id)
    {
        var text = LayerText.Duplicate(body, boundLayers[id - 1]);
        copiedLayer = id + 1;
        try { Commit(text); }
        catch { copiedLayer = null; throw; }
    }

    void DeleteLayer(int id)
    {
        string source = layerSource;
        var item = boundLayers[id - 1];
        Confirm(Ui.Tr("删除图层"), Ui.F($"删除「{LayerName(id)}」及其中的全部物件和事件？"), Ui.Tr("删除"), () =>
        {
            if (body != source) throw new FormatException(Ui.Tr("叠加流已变化，请重新选择"));
            EnsureLayerWritable(id);
            var text = LayerText.Delete(source, item);
            deletedLayer = id;
            try { Commit(text); }
            catch { deletedLayer = null; throw; }
        });
    }

    void DrawLayers()
    {
        int width = LayerWidth;
        if (width == 0) return;
        const int top = NoteTracks.MenuHeight, mid = top + layerHeight / 2;
        Box(0, top, width, NoteTracks.Height, EditorTheme.Base);
        Box(0, top, width, layerHeight, EditorTheme.Heading);
        Box(width - 1, top, 1, NoteTracks.Height, muted, .3f);
        int edge = width - 17;
        int dir = layersCollapsed ? 1 : -1;
        bool hover = Over(width - 34, top, 34, layerHeight);
        Line(new(edge - 3 * dir, mid - 5), new(edge + 2 * dir, mid), 2, hover ? cyan : bright);
        Line(new(edge - 3 * dir, mid + 5), new(edge + 2 * dir, mid), 2, hover ? cyan : bright);
        if (layersCollapsed)
        {
            for (int i = 0; i < Math.Min(layers.Count, layerRows); i++)
            {
                int id = i + layerOffset;
                if (id >= layers.Count) break;
                int y = layerTop + i * layerHeight + 16;
                if (id == layers.Target) Box(0, y - 14, width - 2, 28, LayerColour(id), .18f, 3);
                Label(id.ToString(), 15, y, 14, LayerColour(id), true, true, 28, layers.Visible(id) ? 1 : .35f);
            }
            return;
        }
        if (layers.Count > layerRows)
        {
            Label("↑", 16, mid, 16, layerOffset == 0 ? muted : bright, true, true);
            Label(layers.Count.ToString(), 40, mid, 13, cyan, true, true, 31);
            Label("↓", 66, mid, 16, layerOffset + layerRows >= layers.Count ? muted : bright, true, true);
        }
        else
        {
            Label(Ui.Tr("图层"), 10, mid, 15, bright, true, false, 48);
            Label(layers.Count.ToString(), 63, mid, 13, cyan, true, true);
        }
        bool all = !layers.Filtered;
        Box(81, top + 4, 50, layerHeight - 8, all ? cyan : EditorTheme.Button, all ? .15f : 1, 5);
        Label(Ui.Tr("全部"), 106, mid, 13, all || Over(80, top, 52, layerHeight) ? cyan : bright, true, true, 44);
        Label("+", 150, mid, 22, Over(132, top, 36, layerHeight) ? cyan : bright, true, true);
        for (int i = -1; i <= 1; i++) Dot(186 + i * 6, mid, 1.7f, Over(168, top, 37, layerHeight) ? cyan : bright);

        for (int row = 0; row < layerRows && row + layerOffset < layers.Count; row++)
        {
            int id = layerOffset + row, y = layerTop + row * layerHeight + layerHeight / 2;
            bool current = id == layers.Target, visible = layers.Visible(id), solo = layers.Solo == id, locked = layers.Locked(id);
            bool hot = HoverLayer == id;
            string colour = LayerColour(id);
            Box(0, y - 16, width - 1, 1, muted, .1f);
            if (current || hot) Box(3, y - 14, width - 7, 28, current ? colour : bright, current ? .135f : .07f, 4);
            LayerEye(17, y, visible, hot && mouse.X < eyeEnd ? cyan : visible ? bright : muted);
            Box(eyeEnd, y - 8, 4, 16, colour, visible ? 1 : .4f, 2);
            Label(LayerName(id), eyeEnd + 11, y, 14, current ? colour : bright, current, false, nameEnd - eyeEnd - 14, visible ? 1 : .5f);
            bool overSolo = hot && mouse.X is >= nameEnd and < soloEnd;
            if (solo || overSolo) Box(nameEnd + 3, y - 11, soloEnd - nameEnd - 6, 22, cyan, solo ? 1 : .12f, 5);
            Label(Ui.Tr("独显"), (nameEnd + soloEnd) / 2, y, 13, solo ? ink : overSolo ? cyan : muted, true, true, 43);
            LayerLock(222, y, locked, locked ? gold : hot && mouse.X >= soloEnd ? cyan : muted);
        }
        if (layers.Count > layerRows)
        {
            float step = (NoteTracks.Bottom - layerTop) / (float)layers.Count;
            Box(width - 4, layerTop + layerOffset * step, 3, Math.Max(3, step * layerRows), muted, .65f, 1);
        }
    }

    void LayerEye(float x, float y, bool visible, string colour)
    {
        if (visible) Dot(x, y, 3, colour);
        for (int side = -1; side <= 1; side += 2)
        {
            Line(new(x + 9 * side, y), new(x + 4 * side, y + 4), 1.6f, colour);
            Line(new(x + 4 * side, y + 4), new(x, y + 5), 1.6f, colour);
            if (!visible)
            {
                Line(new(x + 7 * side, y + 2), new(x + 9 * side, y + 5), 1.5f, colour);
                continue;
            }
            Line(new(x + 9 * side, y), new(x + 4 * side, y - 4), 1.6f, colour);
            Line(new(x + 4 * side, y - 4), new(x, y - 5), 1.6f, colour);
        }
    }

    void LayerLock(float x, float y, bool locked, string colour)
    {
        float left = locked ? x - 4 : x - 2;
        Box(left, y - 7, 8, 2, colour, 1, 1);
        Box(left, y - 6, 2, 6, colour);
        Box(left + 6, y - 6, 2, locked ? 6 : 3, colour);
        Box(x - 6, y - 1, 12, 9, colour, locked ? 1 : .75f, 2);
        Dot(x, y + 3, 1.5f, ink);
    }
}
