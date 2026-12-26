using osuTK.Input;
#if !WEB
using osu.Framework.Graphics.Shapes;
#endif

namespace MaiEditor;

public partial class Studio
{
    // 两端使用同一套采样、命中和拖动逻辑。图上金色小点是识别到的原始值。
    sealed class AutomationGraph(Studio app, EditorDialog dialog, double[]? original, Action<AutomationCurve> changed)
    {
        const int left = 380, top = 237, width = 468, height = 226;
        const int resolution = 80;
        AutomationCurve curve;
        int handle, segments;
        readonly Vector2[] knots = new Vector2[AlphaAutomation.MaxSteps];
        bool active;
        readonly Vector2[] samples = new Vector2[resolution + 1];

        static Vector2 At(double x, double y) => new(left + (float)x * width, top + (1 - (float)y) * height);
        Vector2 P1 => At(curve.X1, curve.Y1);
        Vector2 P2 => At(curve.X2, curve.Y2);

#if WEB
        Vector2 Origin => new((app.W - 908) / 2f, (app.H - 684) / 2f);
        Vector2 Local(Vector2 p) => p - Origin;
        void Stroke(Vector2 start, Vector2 end, float size, string colour, float alpha) =>
            app.Line(start + Origin, end + Origin, size, colour, alpha);
        void Dot(Vector2 point, float r, string colour, float opacity) =>
            app.Dot(point.X + Origin.X, point.Y + Origin.Y, r, colour, opacity);
#else
        readonly Container plot = new() { RelativeSizeAxes = Axes.Both };
        readonly List<Box> lines = [];
        readonly List<Circle> dots = [];
        int lineCount, dotCount;
        Vector2 Local(Vector2 p) => dialog.Card.ToLocalSpace(app.stage.ToScreenSpace(p));
        void Stroke(Vector2 start, Vector2 end, float size, string colour, float alpha)
        {
            if (lines.Count == lineCount)
            {
                var stroke = new Box { Origin = Anchor.CentreLeft };
                lines.Add(stroke);
                plot.Add(stroke);
            }
            var current = lines[lineCount++];
            current.Position = start;
            current.Size = new((end - start).Length + .5f, size);
            current.Colour = Col(colour);
            current.Alpha = alpha;
            current.Rotation = MathF.Atan2(end.Y - start.Y, end.X - start.X) * (180 / MathF.PI);
        }

        void Dot(Vector2 point, float radius, string colour, float opacity)
        {
            if (dots.Count == dotCount)
            {
                var dot = new Circle { Origin = Anchor.Centre };
                dots.Add(dot);
                plot.Add(dot);
            }
            var current = dots[dotCount++];
            current.Position = point;
            current.Size = new(radius * 2);
            current.Colour = Col(colour);
            current.Alpha = opacity;
        }
#endif

        public void Attach()
        {
#if WEB
            dialog.Decorate(() =>
            {
                app.Box(left - 20, top - 20, width + 40, height + 40, EditorTheme.Input, 1, 8);
                Draw();
                app.Hit(left - 20, top - 20, width + 40, height + 40, () => Down(app.mouse));
            });
            dialog.DragPoint = (kind, p) =>
            {
                if (handle == 0) return false;
                if (kind != "cancel") Drag(p);
                if (kind != "move") handle = 0;
                return true;
            };
#else
            dialog.Card.Add(Block(left - 20, top - 20, width + 40, height + 40, EditorTheme.Input));
            dialog.Card.Add(plot);
            dialog.Point = (button, p) => { if (button == MouseButton.Left) Down(p); };
            dialog.Motion = Drag;
            dialog.Release = p => { Drag(p); handle = 0; };
#endif
        }

        public void Update(AutomationCurve value, bool enabled, int count)
        {
            active = enabled;
            curve = value;
            segments = count;
            for (int i = 1; i < segments; i++)
            {
                double t = (double)i / segments;
                knots[i] = At(t, curve.Evaluate(t));
            }
            for (int i = 0; i <= resolution; i++)
            {
                double t = i / (double)resolution;
                samples[i] = At(t, curve.Evaluate(t));
            }
#if !WEB
            Draw();
#endif
        }

        void Down(Vector2 point)
        {
            var p = Local(point);
            if (p.X < left - 20 || p.Y < top - 20 || p.X > left + width + 20 || p.Y > top + height + 20) return;
            handle = (P1 - p).LengthSquared <= (P2 - p).LengthSquared ? 1 : 2;
            Drag(point);
        }

        void Drag(Vector2 point)
        {
            if (handle == 0) return;
            var p = Local(point);
            double x = Math.Round(Math.Clamp((p.X - left) / width, 0, 1), 4);
            double y = Math.Round(Math.Clamp(1 - (p.Y - top) / height, 0, 1), 4);
            changed(handle == 1 ? curve with { X1 = x, Y1 = y } : curve with { X2 = x, Y2 = y });
        }

        void Draw()
        {
#if !WEB
            lineCount = dotCount = 0;
#endif
            for (int i = 0; i <= 4; i++)
            {
                double t = i / 4d;
                Stroke(At(t, 0), At(t, 1), 1, line, .7f);
                Stroke(At(0, t), At(1, t), 1, line, .7f);
            }
            float opacity = active ? 1 : .4f;
            Stroke(At(0, 0), P1, 2, muted, opacity * .7f);
            Stroke(At(1, 1), P2, 2, muted, opacity * .7f);
            for (int i = 1; i <= resolution; i++) Stroke(samples[i - 1], samples[i], 3, cyan, opacity);
            for (int i = 1; i < segments; i++)
                Dot(knots[i], 2.75f, bright, .85f);
            if (original is { Length: > 2 } && original[0] != original[^1])
            {
                for (int i = 1; i < original.Length - 1; i++)
                    Dot(At(i / (double)(original.Length - 1), (original[i] - original[0]) / (original[^1] - original[0])), 3, gold, .9f);
            }
            Dot(At(0, 0), 5, cyan, opacity);
            Dot(At(1, 1), 5, cyan, opacity);
            Dot(P1, 9, bright, opacity);
            Dot(P1, 5.5f, EditorTheme.Button, opacity);
            Dot(P2, 9, bright, opacity);
            Dot(P2, 5.5f, EditorTheme.Button, opacity);
#if !WEB
            for (int i = dotCount; i < dots.Count; i++) dots[i].Alpha = 0;
#endif
        }
    }
}
