using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        int pointMode;
        static bool IsLocation(AlphaNode p) => p.Kind is AlphaPart.Point or AlphaPart.CodePoint or AlphaPart.Orbit;
        void NodeFields()
        {
            nodes.AddRange(AlphaNodes.Read(raw).Where(n => n.Kind != AlphaPart.Modifier));
            int start = Pages(nodes.Count);
            int number = nodes.Take(start).Count(IsLocation);
            for (int i = start; i < Math.Min(start + pageSize, nodes.Count); i++)
            {
                var node = nodes[i];
                int index = i;
                int y = 255 + (i - start) * 39;
                string name = node.Kind switch
                {
                    AlphaPart.Shape => Ui.Tr("路径"), AlphaPart.CodeShape => Ui.Tr("操作码"),
                    AlphaPart.Skin => Ui.Tr("相对路径"), AlphaPart.Radius => Ui.Tr("半径"),
                    AlphaPart.Orbit => Ui.Tr("绕圆 ") + ++number, AlphaPart.CodePoint => Ui.Tr("控制点 ") + ++number,
                    AlphaPart.Duration => Ui.Tr("时长"), _ => ++number == 1 ? Ui.Tr("起点") : Ui.Tr("节点 ") + number
                };
                ActionButton(fields, name, 13, y, 108, 35, () => { current = index; Properties(); },
                    current == i ? cyan : muted, current == i, 15, false);
                ActionButton(fields, node.Value, 125, y, 218, 35, () =>
                {
                    current = index;
                    Properties();
                    if (node.Kind == AlphaPart.Duration)
                    {
                        var subject = Codec.ParseNote(raw, 0, time, app.GridFor(note).At(time).Beat) with { Stream = stream };
                        int span = nodes.Take(index).Count(n => n.Kind == AlphaPart.Duration);
                        app.DurationDialog(subject, subject.Slides.Count > 0, value => Change(value, index), span);
                    }
                    else if (node.Kind == AlphaPart.Skin)
                        app.PickLocalAsset(FileModeChoice.NoteSkin, path => Change(node.Replace(raw, path), index));
                    else app.Input(name, node.Value, s => Change(node.Replace(raw, s.Trim()), index));
                }, current == i ? cyan : bright, true, 15);
            }
            if (nodes.Count == 0) return;
            var nodeHere = nodes[current];
            int yTool = 268 + Math.Min(pageSize, nodes.Count - start) * 39;
            switch (nodeHere.Kind)
            {
                case AlphaPart.Duration:
                    Times(yTool, v =>
                    {
                        int delay = nodeHere.Value.IndexOf("##", StringComparison.Ordinal);
                        Change(nodeHere.Replace(raw, delay < 0 ? v : nodeHere.Value[..(delay + 2)] + v));
                    });
                    break;
                case AlphaPart.Shape:
                case AlphaPart.CodeShape:
                    string[] choices = nodeHere.Kind == AlphaPart.CodeShape ? nodeHere.Code switch
                    {
                        'P' or 'Q' => ["P", "Q"], 'C' => ["C"], _ => ["A", "B"]
                    } : nodeHere.Value switch
                    {
                        "P" or "Q" => ["P", "Q"], "V" => ["V"],
                        _ => ["-", ">", "<", ">>", "<<", "^", "v", "s", "z", "p", "q", "pp", "qq", "rp", "rq", "w"]
                    };
                    for (int i = 0; i < choices.Length; i++)
                    {
                        string item = choices[i];
                        ActionButton(fields, item, 16 + i % 8 * 41, yTool + i / 8 * 36, 37, 31,
                            () => Change(nodeHere.Replace(raw, item)), item == nodeHere.Value ? cyan : muted, true, 15);
                    }
                    return;
                default:
                    if (!IsLocation(nodeHere)) break;
                    string[] modes = [Ui.Tr("自动"), Ui.Tr("按键"), Ui.Tr("D 键"), Ui.Tr("触摸")];
                    for (int i = 0; i < modes.Length; i++)
                    {
                        int mode = i;
                        ActionButton(fields, modes[i], 18 + i * 62, yTool, 58, 34, () => { pointMode = mode; Properties(); },
                            pointMode == i ? cyan : muted, pointMode == i, 16);
                    }
                    if (nodes.Any(n => n.Kind is AlphaPart.Shape or AlphaPart.CodeShape))
                    {
                        ActionButton(fields, "+", 267, yTool, 36, 34, AppendPoint, gold, true, 21);
                        if (AlphaNodes.WithoutPoint(raw, nodeHere) is { } removed)
                            ActionButton(fields, "−", 307, yTool, 36, 34, () => Change(removed, 0), warning, true, 21);
                    }
                    break;
            }

        }

        void AppendPoint()
        {
            int end = nodes.FindLastIndex(n => n.Kind == AlphaPart.Point && n.Branch == nodes[current].Branch);
            if (end < 1 || !nodes.Any(n => n.Kind is AlphaPart.Shape or AlphaPart.CodeShape))
            {
                dialog.Status.Text = Ui.Tr("请先选择轨迹模板");
                return;
            }
            int pos = nodes[end].Start;
            bool code = pos > 0 && raw[pos - 1] == 'K';
            if (code) pos--;
            string step = code ? "B3" : "B3-";
            current = end + (code ? 1 : 0);
            page = current / pageSize;
            Change(raw.Insert(pos, step));
        }

        readonly List<(int Index, Vector2 Position)> handles = [];
        Snapshot? dragPoint;
        Vector2 pointDown;

        void StartPoint(Vector2 p)
        {
            if (app.Playing) app.Toggle();
            var local = app.AlphaLocal(p);
            var match = handles.Where(h => (h.Position - local).Length <= 22)
                .OrderBy(h => (h.Position - local).LengthSquared).ThenBy(h => h.Index != current).ToArray();
            if (match.Length == 0) { Place(local); return; }
            current = match[0].Index;
            page = current / pageSize;
            pointDown = local;
            dragPoint = State();
            Properties();
        }

        void MovePoint(Vector2 p)
        {
            if (dragPoint == null) return;
            var at = app.AlphaLocal(p);
            if ((at - pointDown).Length < 4 && raw == dragPoint.Value.Raw) return;
            Place(at, true);
        }

        void CancelPoint()
        {
            if (dragPoint is not { } initial) return;
            dragPoint = null;
            raw = initial.Raw;
            current = initial.Index;
            Preview();
            Properties();
        }

        void EndPoint(Vector2 p)
        {
            if (dragPoint is not { } initial) return;
            MovePoint(p);
            if (preview == null || (app.AlphaLocal(p) - app.centre).Length > app.R * 1.18f) { CancelPoint(); return; }
            dragPoint = null;
            if (raw == initial.Raw) return;
            undo.Add(initial);
            if (undo.Count > 64) undo.RemoveAt(0);
            redo.Clear();
            Properties();
        }

        void Place(Vector2 point, bool dragging = false)
        {
            if (nodes.Count == 0 || current >= nodes.Count || app.R < 1) return;
            var node = nodes[current];
            if (!IsLocation(node)) { dialog.Status.Text = Ui.Tr("请先选中一个位置或轨道"); return; }
            var d = point - app.centre;
            if (d.Length > app.R * 1.18f) return;
            int key = app.Lane(point);
            int half = app.HalfLane(point);
            var sensor = app.SensorAt(point);
            string where = sensor.Zone + (sensor.Lane == 0 ? "" : sensor.Lane.ToString());
            bool noise = raw.StartsWith('X') || raw.StartsWith('x');
            string target = node.Kind switch
            {
                AlphaPart.Orbit => d.Length < app.R * .2f ? "0" : d.Length >= app.R * .94f ? "9" : half.ToString(),
                AlphaPart.CodePoint => key.ToString(),
                _ when noise || pointMode == 3 => where,
                _ when pointMode == 2 || pointMode == 0 && node.Value.EndsWith('d') => half + "d",
                _ when pointMode == 1 || d.Length >= app.R * .94f => key.ToString(),
                _ => where
            };
            if (dragging)
            {
                string changed = raw;
                if (current + 1 < nodes.Count && nodes[current + 1].Kind == AlphaPart.Radius && target != "C")
                    changed = nodes[current + 1].Replace(changed, Number(Math.Round(d.Length / app.R * 4.8f, 2)));
                changed = node.Replace(changed, target);
                if (changed == raw) return;
                raw = changed;
                Preview();
                Properties();
                return;
            }
            int next = nodes.FindIndex(current + 1, IsLocation);
            if (next < 0) next = current;
            page = next / pageSize;
            if (node.Value != target) Change(node.Replace(raw, target), next);
            else { current = next; Properties(); }
        }

        public void Guides()
        {
            handles.Clear();
            if (!Picking || app.Playing || nodes.Count == 0) return;
            var local = app.AlphaLocal(app.mouse);
            if ((local - app.centre).Length <= app.R && current < nodes.Count && IsLocation(nodes[current]))
                app.HighlightSensor(app.SensorAt(local), cyan, .58f);
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (!IsLocation(n)) continue;
                Vector2 p;
                if (n.Kind == AlphaPart.Point && SlidePathParser.TryReadPosition(n.Value, 0, out var endpoint, out _))
                {
                    if (i + 1 < nodes.Count && nodes[i + 1].Kind == AlphaPart.Radius &&
                        float.TryParse(nodes[i + 1].Value, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out float r) && r is > 0 and < 20)
                        endpoint.radius = r;
                    p = app.OnDisc(Geometry.Pad(endpoint));
                }
                else if (n.Kind == AlphaPart.CodePoint)
                    p = app.KeyAt(n.Value[0] - '0', "", n.Code == 'B' ? .414214f : 1);
                else if (n.Kind == AlphaPart.Orbit)
                {
                    int id = n.Value[0] - '0';
                    p = id is 0 or 9 ? app.centre : app.OnDisc(Geometry.Axis(id, true), .53806f);
                    app.Ring(p.X, p.Y, app.R * (id == 0 ? .38268f : id == 9 ? 1 : .46194f), gold, 2, i == current ? .85f : .27f);
                }
                else continue;
                handles.Add((i, p));
                app.Dot(p.X, p.Y, i == current ? 16 : 9, ink, .82f);
                app.Ring(p.X, p.Y, i == current ? 17 : 10, i == current ? gold : cyan, 3, .95f);
                app.Dot(p.X, p.Y, i == current ? 6 : 4, i == current ? gold : cyan);
            }
        }
    }
}
