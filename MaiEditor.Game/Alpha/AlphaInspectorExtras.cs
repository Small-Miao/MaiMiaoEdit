using MajdataCore;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Sprites;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    // 24 种缓动函数可视化曲线矩阵弹窗、定向目标芯片、出生态↔实时态(V)与定值↔过渡一键互转。
    sealed partial class AlphaWorkbench
    {
        static string ToggleLiveCommand(string raw)
        {
            int star = raw.IndexOf('*');
            if (star < 2 || !raw.StartsWith('<')) return raw;
            string name = raw[1..star].Trim().ToUpperInvariant();
            string next = name switch
            {
                "COLOR" => "COLORV", "COLORV" => "COLOR",
                "SIZE" => "SIZEV", "SIZEV" => "SIZE",
                "ALPHA" => "ALPHAV", "ALPHAV" => "ALPHA",
                "ANGLE" => "ANGLEV", "ANGLEV" => "ANGLE",
                _ => name
            };
            return next == name ? raw : "<" + next + raw[star..];
        }

        static bool SupportsLiveToggle(string name) =>
            name.ToUpperInvariant() is "COLOR" or "COLORV" or "SIZE" or "SIZEV" or "ALPHA" or "ALPHAV" or "ANGLE" or "ANGLEV";

        static string AppendTargetToCommand(string raw, AlphaCommandDescriptor cmd, string target)
        {
            int star = raw.IndexOf('*');
            if (star < 2 || !raw.EndsWith('>')) return raw;
            string body = raw[(star + 1)..^1].Trim();
            string defVal = cmd.TypedValueSpec?.defaultText is { Length: > 0 } d ? d :
                cmd.name.StartsWith("COLOR", StringComparison.OrdinalIgnoreCase) ? "00BBFF" :
                cmd.name.Equals("FAKE", StringComparison.OrdinalIgnoreCase) ? "True" :
                cmd.name.Equals("BOUNCE", StringComparison.OrdinalIgnoreCase) ? "8:1" : "1";
            if (!body.Contains('='))
                return raw[..(star + 1)] + $"{target}={defVal}>";
            return raw[..^1] + $",{target}={defVal}>";
        }

        static string ToggleTransitionForm(string raw, AlphaCommandDescriptor cmd)
        {
            if (cmd.scalar is not { allowsTransition: true }) return raw;
            int star = raw.IndexOf('*');
            if (star < 2 || !raw.EndsWith('>')) return raw;
            string body = raw[(star + 1)..^1].Trim();
            if (body.Contains('=')) return raw;
            var args = AlphaArgument.Parse(raw);
            if (args.Any(a => a.Label == "缓动"))
            {
                // 过渡 → 定值：保留结束值。
                var endArg = args.FirstOrDefault(a => a.Label.StartsWith("结束", StringComparison.Ordinal)) ?? args[0];
                return raw[..(star + 1)] + endArg.Value + ">";
            }
            string currentVal = body.Trim('(', ')');
            if (currentVal.Equals("NULL", StringComparison.OrdinalIgnoreCase)) currentVal = cmd.scalar.defaultText;
            string startVal = cmd.name.StartsWith("COLOR", StringComparison.OrdinalIgnoreCase) ? "NULL"
                : cmd.name.StartsWith("ALPHA", StringComparison.OrdinalIgnoreCase) ? (currentVal == "0" ? "1" : "0")
                : cmd.name.StartsWith("SIZE", StringComparison.OrdinalIgnoreCase) ? "1"
                : cmd.name.StartsWith("ANGLE", StringComparison.OrdinalIgnoreCase) ? "0" : "1";
            return raw[..(star + 1)] + $"({startVal},{currentVal},4:1,easeout)>";
        }

        void RenderAlphaQuickBar(AlphaCommandDescriptor cmd)
        {
            // 严格限制在 x = 16..202（撤销按钮位于 x = 210），绝不与撤销/重做重叠。
            var buttons = new List<(string Label, string Color, bool Active, Action Click)>();
            if (SupportsLiveToggle(cmd.name))
            {
                bool live = cmd.name.EndsWith('V');
                buttons.Add((live ? "实时V" : "出生", live ? gold : cyan, live, () =>
                {
                    string next = ToggleLiveCommand(raw);
                    if (next != raw) Change(next, 0);
                }));
            }
            if (cmd.SupportsTargets)
            {
                buttons.Add(("+目标", cyan, false, () =>
                {
                    var choices = cmd.targets.Select(t => new Option(t, () =>
                    {
                        string next = AppendTargetToCommand(raw, cmd, t);
                        if (next != raw) Change(next, 0);
                    })).ToArray();
                    app.ShowPopup("添加定向目标", choices, app.mouse);
                }));
            }
            if (cmd.scalar is { allowsTransition: true } && !raw.Contains('='))
            {
                bool isCurve = AlphaArgument.Parse(raw).Any(a => a.Label == "缓动");
                buttons.Add((isCurve ? "曲线∿" : "+曲线", isCurve ? cyan : muted, isCurve, () =>
                {
                    string next = ToggleTransitionForm(raw, cmd);
                    if (next != raw) Change(next, 0);
                }));
            }
            if (buttons.Count == 0) return;
            const int startX = 16, totalW = 186, gap = 6;
            int w = buttons.Count == 1 ? 124 : (totalW - gap * (buttons.Count - 1)) / buttons.Count;
            int fontSize = buttons.Count >= 3 ? 13 : 14;
            for (int i = 0; i < buttons.Count; i++)
            {
                var (label, color, active, click) = buttons[i];
                ActionButton(right, label, startX + i * (w + gap), 214, w, 34, click, color, active, fontSize)
                    .Framed(active ? EditorTheme.Current : EditorTheme.Subtle);
            }
        }

        void RenderEasingPreviewTool(AlphaArgument focus, int yTool)
        {
            // 内联迷你曲线预览 + 点击展开 4×6 24 种真实缓动波形选择矩阵。
            var card = new Container
            {
                Position = new(16, yTool), Size = new(328, 42),
                Masking = true, CornerRadius = 6, BorderThickness = 1, BorderColour = Col(EditorTheme.Border)
            };
            card.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Input) });
            DrawCurveGraph(card, focus.Value, 10, 6, 86, 30, cyan);
            card.Add(UiText(focus.Value, 108, 21, 15, bright, true, 120));
            fields.Add(card);
            ActionButton(fields, "24 种缓动 ›", 224, yTool + 4, 114, 34,
                () => ShowEasingMatrix(focus), cyan, true, 14);
        }

        void ShowEasingMatrix(AlphaArgument focus)
        {
            var d = app.Popup("选择缓动曲线（24 种）", 660, 520);
            d.Caption("实时按 NoteValueTransition 函数绘制；点击直接应用", 26, 90, 14, muted);
            var funcs = NoteValueTransition.Functions;
            const int cols = 4, cellW = 148, cellH = 56, gapX = 8, gapY = 8;
            for (int i = 0; i < funcs.Length; i++)
            {
                string fn = funcs[i];
                bool active = focus.Value.Equals(fn, StringComparison.OrdinalIgnoreCase);
                int cx = 22 + (i % cols) * (cellW + gapX);
                int cy = 114 + (i / cols) * (cellH + gapY);
                var btn = new StudioButton
                {
                    Position = new(cx, cy), Size = new(cellW, cellH),
                    BackgroundColour = Col(active ? EditorTheme.Current.Fill : EditorTheme.Button),
                    Action = () =>
                    {
                        d.Close();
                        Change(focus.Replace(raw, fn), current);
                    }
                };
                DrawCurveGraph(btn, fn, 8, 8, 52, 40, active ? gold : cyan);
                btn.Add(UiText(fn, 66, 28, 13, active ? cyan : bright, active, 76));
                d.Card.Add(btn);
            }
        }

        static void DrawCurveGraph(Container parent, string easing, float x, float y, float w, float h, string colour)
        {
            var curve = new NoteValueTransition { from = 0, to = 1, duration = 1, easing = easing.ToLowerInvariant(), parameter = 2f };
            parent.Add(Block(x, y + h - 1, w, 1, muted, .25f));
            parent.Add(Block(x, y, 1, h, muted, .25f));
            const int samples = 18;
            for (int i = 0; i <= samples; i++)
            {
                double t = (double)i / samples;
                float p = Math.Clamp(curve.Progress(t), -.25f, 1.25f);
                float px = x + (float)t * w;
                float py = y + h - Math.Clamp((p + .25f) / 1.5f, 0f, 1f) * h;
                parent.Add(Block(px - 1.2f, py - 1.2f, 2.6f, 2.6f, colour, .95f));
            }
        }
    }
}
