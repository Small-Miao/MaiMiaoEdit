// 触摸面板与物件共用圆盘变换。悬停时点亮鼠标所处的完整区域。
namespace MaiEditor;

public partial class Studio
{
    Sensor SensorAt(Vector2 v) => Sensor.At(new((v.X - centre.X) / R, (v.Y - centre.Y) / R));
    const int sensorRadius = 680, sensorExtent = 760;
    static D.PointF[] Outline(Sensor cell) => cell.Boundary.Select(p =>
        new D.PointF(sensorExtent + p.X * sensorRadius, sensorExtent + p.Y * sensorRadius)).ToArray();
    static void SensorText(Raster.Graphics g, Sensor sensor, Raster.Brush color, bool guide = false)
    {
        var p = sensor.Centre;
        float fontSize = sensor.Zone switch
        {
            "A" => 108,
            "D" => 39,
            "C" => 67,
            _ => 63
        };
        fontSize *= guide ? .74f : sensor.Zone == "A" ? .72f : .85f;
        if (sensor.Zone == "C")
            p.Y = -.215f;
#if ANDROID || LINUX || WEB
        g.Text(sensor.Name, fontSize, color, sensorExtent + p.X * sensorRadius, sensorExtent + p.Y * sensorRadius);
#else
        using var font = new D.Font("Segoe UI", fontSize, D.FontStyle.Bold, D.GraphicsUnit.Pixel);
        using var fmt = new D.StringFormat { Alignment = D.StringAlignment.Center, LineAlignment = D.StringAlignment.Center };
        g.DrawString(sensor.Name, font, color, new D.PointF(sensorExtent + p.X * sensorRadius, sensorExtent + p.Y * sensorRadius), fmt);
#endif
    }
    Texture SensorPlate(bool labels) => Paint("plate/" + labels, 2 * sensorExtent, 2 * sensorExtent, g =>
    {
        using var stroke = new Raster.Pen(D.Color.FromArgb(145, 180, 208, 200), 3);
        using var dotted = new Raster.Pen(D.Color.FromArgb(130, 180, 208, 200), 2.6f) { DashPattern = [2.2f, 2.8f] };
        using var small = new Raster.SolidBrush(D.Color.FromArgb(169, 205, 224, 218));
        using var outer = new Raster.SolidBrush(D.Color.FromArgb(242, 215, 232, 226));
        foreach (var cell in Sensor.All)
        {
            var poly = Outline(cell);
            if (cell.Zone == "A" || cell.Zone == "D")
            {
                g.DrawPolygon(dotted, poly);
            }
            else if (cell.Zone != "C")
            {
                g.DrawPolygon(stroke, poly);
            }
            if (labels)
                SensorText(g, cell, cell.Zone == "A" ? outer : small);
        }
    });
    void HighlightSensor(Sensor cell, string color, float alpha, bool guide = false)
    {
        var key = (guide ? "guide/" : "zone/") + cell.Name + (guide ? !pending.Active : cfg.Numbers);
        if (!cache.TryGetValue(key, out var tex))
        {
            var poly = Outline(cell);
            int x = (int)poly.Min(p => p.X) - 9, y = (int)poly.Min(p => p.Y) - 9;
            int w = (int)poly.Max(p => p.X) - x + 10, h = (int)poly.Max(p => p.Y) - y + 10;
            tex = Paint(key, w, h, g =>
            {
                g.TranslateTransform(-x, -y);
                if (guide)
                {
                    // 填色保持极低不透明度，文字和边线使用独立的覆盖强度。
                    using var tint = new Raster.SolidBrush(D.Color.FromArgb(36, 255, 255, 255));
                    using var border = new Raster.Pen(D.Color.FromArgb(123, 255, 255, 255), 3);
                    using var text = new Raster.SolidBrush(D.Color.FromArgb(236, 255, 255, 255));
                    g.FillPolygon(tint, poly);
                    g.DrawPolygon(border, poly);
                    if (!pending.Active)
                        SensorText(g, cell, text, true);
                    return;
                }
                using var glow = new Raster.Pen(D.Color.FromArgb(100, 255, 255, 255), 15);
                using var edge = new Raster.Pen(D.Color.White, 6);
                using var fill = new Raster.SolidBrush(D.Color.FromArgb(138, 255, 255, 255));
                g.FillPolygon(fill, poly);
                g.DrawPolygon(glow, poly);
                g.DrawPolygon(edge, poly);
                if (cfg.Numbers)
                    SensorText(g, cell, Raster.Brushes.White);
            });
            zoneRects[key] = new(x, y, w, h);
        }
        var rect = zoneRects[key];
        float unit = R / sensorRadius;
        Draw(tex, centre.X + (rect.X + rect.Width / 2 - sensorExtent) * unit, centre.Y + (rect.Y + rect.Height / 2 - sensorExtent) * unit,
             rect.Width * unit, rect.Height * unit, color, alpha);
    }
    Sensor? hoveredZone;
    double zoneEntered;
    void DrawSensors()
    {
        float size = 2 * R * sensorExtent / sensorRadius;
        // 圆盘底板与网格分开绘制，切换工具只改变不透明度，不额外缓存大贴图。
        bool touchTool = page == 1 && (tool is 4 or 5 || extensionShelf != null) || alphaDesk?.Picking == true;
        if (!PlainDisc) Dot(centre.X, centre.Y, size / 2, "000000", (video != null || onAlphaSurface) && BackgroundEnabled ? .5f : 1);
        Draw(SensorPlate(cfg.Numbers), centre.X, centre.Y, size, size, bright, touchTool ? .68f : PlainDisc ? .34f : .25f);
        if (session != null)
            return;
        var hover = page == 1 && (DiscPointer - centre).Length <= R && !pending.Active && activeNode == null && !modal ? SensorAt(DiscPointer) : null;
        if (hoveredZone != hover)
        {
            hoveredZone = hover;
            zoneEntered = Clock.CurrentTime;
        }
        foreach (var cell in Sensor.All)
        {
            if (cell == hover)
            {
                float fade = Math.Clamp((float)(Clock.CurrentTime - zoneEntered) / 90, 0, 1);
#if WEB
                if (reducedMotion) fade = 1;
#endif
                HighlightSensor(cell, cyan, (.2f + .8f * fade) * (touchTool ? .8f : .52f));
            }
            if (page == 1 && selected.Count > 0 && selected.Any(n => n.Zone == cell.Zone && n.Lane == cell.Lane))
                HighlightSensor(cell, gold, .98f);
        }
        foreach (var note in VisibleNotes(EditMap, VisualTime))
        {
            if (note.VisualOnly || note.Mine || !note.Touch || note.Time > VisualTime || note.End < VisualTime - 135)
                continue;
            HighlightSensor(SensorAt(KeyAt(note.Lane, note.Zone)), bright, (float)Math.Clamp((note.End + 135 - VisualTime) / 135, 0, 1));
        }
    }
    readonly Dictionary<string, D.RectangleF> zoneRects = [];
}
