// 属性修改只替换事件自身的字段。拖动期间临时替换预览图，释放后向文档提交一次。
using System.Globalization;
using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const string warning = EditorTheme.Danger;
        void Change(AlphaToken token, string raw, double? time = null, int? stream = null)
        {
            if (Active != token || bound != app.chart || app.designDrag != null)
                throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
            double when = time ?? token.Time;
            int target = stream ?? token.Stream;
            if (raw.Length == 0)
                throw new FormatException(Ui.Tr("请填写事件指令，删除请使用删除按钮"));
            if (raw == token.Raw && when == token.Time && target == token.Stream)
                return;
            string text = AlphaEditing.Write(app.body, app.chart, when, target, raw, token);
            app.CommitDesign(text, [(raw, when, target)]);
        }
        void PickStream(AlphaToken token)
        {
            int count = app.chart.Alpha?.Streams.Length ?? 0;
            if (count == 0)
                return;
            app.ShowPopup(Ui.Tr("音符流"), Enumerable.Range(0, count + 1).Select(id =>
                new Option(StreamCaption(id), () =>
                {
                    if (id == token.Stream)
                        return;
                    if (app.FoldedRun(token) is { } run)
                    {
                        app.MoveAutomation(run, id, token.Time);
                        return;
                    }
                    var grid = AlphaEditing.Stream(app.chart, id);
                    double when = Math.Max(token.Time, grid.Tempos[0].Time);
                    var pair = app.WithMediaEnds([token]);
                    if (pair.Length > 1)
                    {
                        var source = AlphaEditing.EditEvents(app.body, app.chart, (double)app.doc.FirstMilliseconds(app.doc.Level),
                            pair, remove: true);
                        foreach (var change in pair)
                        {
                            var map = new Codec().Parse(source, (double)app.doc.FirstMilliseconds(app.doc.Level));
                            source = AlphaEditing.Write(source, map, when + change.Time - token.Time, id, change.Raw);
                        }
                        app.CommitDesign(source, [(token.Raw, when, id)]);
                    }
                    else
                        Change(token, token.Raw, when, id);
                }, id == token.Stream ? Ui.Tr("当前") : "")), app.mouse);
        }

        void Inspector(AlphaToken token)
        {
            int footer = app.workHeight - 53;
            app.Label(token.Name, 170, 30, 15, cyan, true, false, 121);
            if (AutomationSummary(token)) return;
            app.Label(Stamp(token.Time), 18, 83, 16, muted, true);
            app.Label(Ui.Tr("音符流"), 229, 83, 15, muted, true);
            app.OutlineButton("‹", 16, 101, 34, 36, () => MoveEvent(token, -1), EditorTheme.Subtle, 21);
            app.OutlineButton(Ui.Tr("移至当前拍"), 53, 101, 124, 36, () => MoveEvent(token, 0), EditorTheme.Filled, 16);
            app.OutlineButton("›", 180, 101, 34, 36, () => MoveEvent(token, 1), EditorTheme.Subtle, 21);
            if (app.chart.Alpha?.Streams.Length > 0)
                app.OutlineButton(StreamName(token.Stream) + "   ›", 227, 101, 116, 36, () => PickStream(token), EditorTheme.Subtle);
            else
                app.Label(Ui.Tr("主谱"), 229, 119, 17, muted, true);
            app.Box(18, 152, 324, 1, line);
            app.Box(16, 164, 328, 32, line, 1, 6);
            app.Box(17, 165, 326, 30, app.Hover(16, 164, 328, 32) > .5f ? EditorTheme.Button : EditorTheme.Input, 1, 5);
            app.Label(Summary(slider?.Raw ?? token.Raw, 44), 25, 180, 14, EditorTheme.Code, false, false, 282);
            app.Label("…", 318, 178, 17, muted, true);
            app.Hit(16, 164, 328, 32, () => app.Input(Ui.Tr("编辑 Simai Alpha"), token.Raw, s => Change(token, s.Trim())));
            if (properties.Command != null) PropertyTools(token);
            DrawFields(token);
            app.Box(16, 580, 328, 1, line);
            app.OutlineButton(Ui.Tr("定位"), 16, 590, 93, 37, () => app.Seek(token.Time), EditorTheme.Subtle);
            app.OutlineButton(Ui.Tr("播放 / 暂停"), 116, 590, 111, 37, app.Toggle, EditorTheme.Subtle);
            app.Box(244, 595, 1, 27, line);
            app.OutlineButton(Ui.Tr("删除"), 262, 590, 82, 37, app.DeleteEffects, EditorTheme.Delete);
            app.Label(InspectorHint(token.Name), 18, 648, 14, muted, false, false, 322);
            app.Btn(Ui.Tr("事件列表   Esc"), 16, footer, 155, app.ClearEffects, false, 40);
            app.Btn(Ui.Tr("复制到当前拍"), 178, footer, 166, () =>
                app.CopyDesignTo(app.WithMediaEnds(app.designSelection), app.Snap(app.Time)), false, 40);
        }

        void DrawFields(AlphaToken token)
        {
            if (arguments.Count == 0) return;
            var bounds = new D.RectangleF(app.shiftX, app.shiftY + fieldTop, 360, fieldWindow);
            int first = app.clicks.Count;
            app.Add(Primitive.Clip, bounds.X, bounds.Y, bounds.Width, bounds.Height, bright, 1);
            foreach (var row in fieldRows)
            {
                int y = fieldTop + row.Y - fieldOffset;
                if (y + fieldHeight <= fieldTop || y >= fieldTop + fieldWindow) continue;
                if (row.Left < 0)
                {
                    int g = row.Section;
                    app.Label((Folded(g) ? "›   " : "⌄   ") + SectionTitle(g, token.Name), 18, y + 14, 15, muted, true);
                    app.Box(237, y + 14, 103, 1, line);
                    app.Hit(14, y, 330, groupHeight, () =>
                    {
                        foldedSections ^= 1 << g;
                        LayoutFields(arguments);
                        fieldOffset = Math.Min(fieldOffset, MaxFieldScroll);
                    });
                    continue;
                }
                Field(token, arguments[row.Left], row.Left, y + 5);
            }
            app.Add(Primitive.EndClip, 0, 0, 0, 0, bright, 1);
            // 限制按钮命中范围，防止半露出的字段盖住上方撤销或下方滑杆。
            for (int i = first; i < app.clicks.Count; i++)
            {
                var (rect, action) = app.clicks[i];
                app.clicks[i] = (D.RectangleF.Intersect(rect, bounds), action);
            }
            if (MaxFieldScroll > 0)
            {
                float height = (float)fieldWindow * fieldWindow / fieldExtent;
                float y = fieldTop + fieldOffset * (fieldWindow - height) / MaxFieldScroll;
                app.Box(350, y, 4, height, muted, .7f, 2);
            }
            var focus = arguments[focusField];
            if (!Folded(Section(focus))) FieldTools(token, focus, FieldToolsY);
        }

        void SetValue(AlphaToken token, AlphaArgument arg, string value)
        {
            if (arg.Label == "模式" && arg.Options.Length > 1)
            {
                modes[arg.Value] = token.Raw;
                Change(token, AlphaModes.Switch(token.Raw, value, modes.GetValueOrDefault(value)));
            }
            else
                Change(token, arg.Replace(token.Raw, value));
        }

        void Field(AlphaToken token, AlphaArgument arg, int index, int y)
        {
            bool chosen = focusField == index;
            string value = slider?.Field == arg ? slider.Value : arg.Value;
            bool scrub = Scrubbable(arg);
            var tone = chosen ? EditorTheme.Current : EditorTheme.Subtle;
            app.OutlineButton("", 14, y - 3, 132, 43, () =>
            {
                focusField = index;
                if (!scrub) return;
                if (app.Playing) app.Toggle();
                slider = new(token, arg, app.chart, app.mouse.X, 0, 0, 0, app.cfg.Dim);
            }, tone, 14);
            app.Label((scrub ? "↔ " : "") + Ui.Tr(arg.Label.Trim()), 23, y + 10, 15, tone.Text, true, false, 118);
            app.Label(Purpose(token.Name, arg), 23, y + 28, 12, muted, false, false, 118);
            void Choose(string s)
            {
                focusField = index;
                SetValue(token, arg, s);
            }
            if (arg.Label == "模式" && arg.Options.Length > 1)
            {
                int span = 194 / arg.Options.Length;
                for (int i = 0; i < arg.Options.Length; i++)
                {
                    string option = arg.Options[i];
                    app.Btn(OptionName(option), 154 + i * span, y, span - 4, () => Choose(option),
                        option.Equals(value, StringComparison.OrdinalIgnoreCase), 34, cyan, 14);
                }
                return;
            }
            void Edit()
            {
                focusField = index;
                if (arg.Options.Length > 0)
                {
                    app.ShowPopup(Ui.Tr(arg.Label), arg.Options.Select(o => new Option(
                        FieldValue(arg with { Implicit = false }, o),
                        () => Choose(o), o.Equals(value, StringComparison.OrdinalIgnoreCase) ? Ui.Tr("当前") : "")), app.mouse);
                    return;
                }
                if (arg.Label == "内容" && value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                {
                    var plain = value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
                    app.Input(Ui.Tr("字幕内容"), plain, s => Choose("\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""));
                }
                else
                    app.Input(Ui.Tr(arg.Label), value, s => Choose(s.Trim()));
            }
            if (arg.Kind == AlphaValueKind.MediaPath || arg.Label == "字体")
            {
                app.Btn(Summary(FieldValue(arg, value), 20), 154, y, 144, Edit, false, 34);
                app.Btn("…", 304, y, 40, () => PickAsset(arg.Label == "字体" ? "font" : token.Name == "AUDIO" ? "audio" : "overlay", Choose), false, 34);
                return;
            }
            bool step = arg.Options.Length > 0 || scrub;
            if (step) app.Btn("−", 154, y, 26, () => Choose(arg.StepValue(-1)), false, 36);
            app.Btn(Summary(FieldValue(arg, value), step ? 16 : 24), step ? 184 : 154, y, step ? 128 : 190, Edit, false, 36, bright, 15);
            if (step) app.Btn("+", 316, y, 28, () => Choose(arg.StepValue(1)), false, 36);
        }

        void FieldTools(AlphaToken token, AlphaArgument arg, int y)
        {
            void Set(string s) => SetValue(token, arg, s);
            if (arg.Label == "字体")
            {
                string[] fonts = ["Default", "Allerta", "NotoSansSC"];
                for (int i = 0; i < fonts.Length; i++)
                {
                    string font = fonts[i];
                    app.Btn(font, 16 + i * 111, y, 106, () => Set(font), arg.Value == font, 33, cyan, 14);
                }
            }
            else if (arg.Kind == AlphaValueKind.Color)
            {
                string[] colors = ["FFFFFF", "77FFD9", "8CB7FF", "B184FF", "FF87AD", "FF6464", "FFD966", "88EE77"];
                for (int i = 0; i < colors.Length; i++)
                {
                    string color = colors[i];
                    app.Btn(color == arg.Value ? "✓" : "", 16 + 42 * i, y, 34, () => Set(color), true, 32, color);
                }
            }
            else if (arg.Kind == AlphaValueKind.Duration)
            {
                string[] times = ["16:1", "8:1", "4:1", "2:1", "1:1"];
                for (int i = 0; i < times.Length; i++)
                {
                    string time = times[i];
                    app.Btn(time, 16 + 67 * i, y, 60, () => Set(time), arg.Value == time, 32);
                }
            }
            else if (arg.Kind == AlphaValueKind.ComboMode)
            {
                for (int i = 0; i < AlphaArgument.ComboChoices.Count; i++)
                {
                    var (key, name) = AlphaArgument.ComboChoices[i];
                    app.Btn(Ui.Tr(name), 16 + i % 3 * 110, y + i / 3 * 36, 106, () => Set(key), ComboMode(key) == ComboMode(arg.Value) && arg.Value != "Default", 33, cyan, 14);
                }
                app.Btn(Ui.Tr("恢复默认"), 126, y + 108, 216, () => Set("Default"), arg.Value == "Default", 34);
            }
            else if (arg.Options.Length == 0 && arg.Kind is AlphaValueKind.Number or AlphaValueKind.Scale)
            {
                if (!double.TryParse(slider?.Value ?? arg.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    || !double.IsFinite(value))
                {
                    if (arg.Label != "暗度")
                        return;
                    value = app.cfg.Dim;
                }
                var (lo, hi) = SliderLimits(token.Name, arg);
                lo = Math.Min(lo, value);
                hi = Math.Max(hi, value);
                float width = arg.Label == "暗度" ? 242 : 306;
                float fill = (float)((value - lo) / (hi - lo)) * width;
                app.Box(26, y + 14, width, 5, EditorTheme.Border, 1, 2);
                app.Box(26, y + 14, fill, 5, cyan, 1, 2);
                app.Dot(app.shiftX + 26 + fill, app.shiftY + y + 16, 7, cyan);
                app.Hit(16, y, width + 20, 34, () =>
                {
                    if (app.Playing)
                        app.Toggle();
                    slider = new(token, arg, app.chart, app.W - 360 + 26, width, lo, hi);
                    Adjust(app.mouse.X, false, false);
                });
                if (arg.Label == "暗度")
                    app.Btn(Ui.Tr("默认"), 283, y, 61, () => Set("Default"), false, 33);
            }
        }

        sealed class Adjustment(AlphaToken token, AlphaArgument field, Chart original, float x, float width, double lo, double hi, double? dim = null)
        {
            public readonly Chart Original = original;
            public readonly AlphaToken Token = token;
            public readonly AlphaArgument Field = field;
            public string Value = field.Value, Raw = token.Raw;
            public string Read(float cursor)
            {
                if (dim.HasValue) return ScrubValue(Field, cursor - x, dim.Value);
                double value = lo + (hi - lo) * Math.Clamp((cursor - x) / width, 0, 1);
                return Number(Math.Round(value, Field.Step == 1 || Field.Label is "字号" or "图层" ? 0 : 3));
            }
        }

        Adjustment? slider;
        public bool Adjusting => slider != null;
        void Slide(float x)
        {
            if (slider is not { } s)
                return;
            string value = s.Read(x);
            if (s.Value == value)
                return;
            string raw;
            try { raw = value == s.Field.Value ? s.Token.Raw : s.Field.Replace(s.Token.Raw, value); }
            catch (FormatException) { return; }
            string next = AlphaEditing.Write(app.body, s.Original, s.Token.Time, s.Token.Stream, raw, s.Token);
            var map = new Codec().Parse(next, (double)app.doc.FirstMilliseconds(app.doc.Level));
            if (map.Errors.Count > 0)
                return;
            app.UseChart(map);
            s.Value = value;
            s.Raw = raw;
        }

        public void Adjust(float x, bool end, bool cancel)
        {
            if (slider is not { } s)
                return;
            try
            {
                if (!cancel)
                    Slide(x);
                if (!end && !cancel)
                    return;
            }
            catch
            {
                cancel = true;
                throw;
            }
            finally
            {
                if (end || cancel)
                {
                    slider = null;
                    if (!ReferenceEquals(s.Original, app.chart))
                        app.UseChart(s.Original);
                }
            }
            if (!cancel)
                Change(s.Token, s.Raw);
        }

        void PickAsset(string kind, Action<string> choose)
        {
            if (app.Playing)
                app.Toggle();
            var original = app.doc;
            var current = Active;
            app.Request("asset-" + kind, null, path =>
            {
                if (app.doc != original || Active != current || app.designShelf != this && app.extensionShelf != this)
                    throw new FormatException(Ui.Tr("工程或所选事件已改变，请重新选择素材"));
                choose(path);
            });
        }
    }
}
