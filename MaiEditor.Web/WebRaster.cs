namespace MaiEditor;

// SensorOverlay 与 TimelineIcons 需要的绘图操作只在纹理首次生成时发送。
static class WebRaster
{
    internal class Brush(D.Color colour) : IDisposable
    {
        public string Css => $"#{colour.R:X2}{colour.G:X2}{colour.B:X2}{colour.A:X2}";
        public void Dispose() { }
    }
    internal sealed class SolidBrush(D.Color colour) : Brush(colour);
    internal static class Brushes { public static readonly Brush White = new(D.Color.White); }
    internal sealed class Pen(D.Color colour, float width) : Brush(colour)
    {
        public float Width => width;
        public float[] DashPattern { get; init; } = [];
    }
    internal sealed class Graphics
    {
        public List<object[]> Operations { get; } = [];
        public void Glyph(string kind) => Operations.Add(["glyph", kind]);
        public void TranslateTransform(float dx, float dy) => Operations.Add(["translate", dx, dy]);
        public void FillEllipse(Brush colour, float x, float y, float w, float h) =>
            Operations.Add(["ellipse", colour.Css, x, y, w, h]);
        public void Text(string value, float size, Brush colour, float x, float y) =>
            Operations.Add(["text", colour.Css, value, size, x, y]);
        public void FillPolygon(Brush colour, D.PointF[] points) =>
            Operations.Add(["fill", colour.Css, points]);
        public void DrawPolygon(Pen pen, D.PointF[] points) =>
            Operations.Add(["stroke", pen.Css, points, pen.Width, pen.DashPattern]);
    }
}
