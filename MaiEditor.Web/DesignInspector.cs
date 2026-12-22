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
                throw new FormatException("事件已更新，请重新选择");
            double when = time ?? token.Time;
            int target = stream ?? token.Stream;
            if (raw.Length == 0)
                throw new FormatException("请填写事件指令，删除请使用删除按钮");
            if (raw == token.Raw && when == token.Time && target == token.Stream)
                return;
            string text = AlphaEditing.Write(app.body, app.chart, when, target, raw, token);
            app.CommitDesign(text, [(raw, when, target)]);
        }
        void MoveEvent(AlphaToken token, int direction)
        {
            var grid = AlphaEditing.Stream(app.chart, token.Stream);
            var tempo = grid.At(token.Time + direction * .001);
            double when = direction == 0 ? app.Snap(app.Time, grid) :
                app.Snap(token.Time + direction * tempo.Beat / app.divisor, grid);
            var related = app.WithMediaEnds([token]);
            double earliest = grid.Cells.FirstOrDefault()?.Time ?? 0;
            double last = Math.Max(earliest, app.Duration - (related[^1].Time - token.Time));
            when = Math.Clamp(when, earliest, last);
            if (Math.Abs(when - token.Time) < .001)
            {
                app.Seek(token.Time);
                return;
            }
            if (related.Length == 1)
                Change(token, token.Raw, when);
            else
            {
                string result = AlphaEditing.EditEvents(app.body, app.chart, (double)app.doc.FirstMilliseconds(app.doc.Level),
                    related, when - token.Time);
                app.CommitDesign(result, [(token.Raw, when, token.Stream)]);
            }
            app.Seek(when);
        }

        void PickStream(AlphaToken token)
        {
            int count = app.chart.Alpha?.Streams.Length ?? 0;
            if (count == 0)
                return;
            app.ShowPopup("音符流", Enumerable.Range(0, count + 1).Select(id =>
                new Option(StreamCaption(id), () =>
                {
                    if (id == token.Stream)
                        return;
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
                }, id == token.Stream ? "当前" : "")), app.mouse);
        }

        void Inspector(AlphaToken token)
        {
            int footer = app.workHeight - 53;
            app.Label(token.Name, 170, 30, 15, cyan, true, false, 121);
            app.Label(Stamp(token.Time), 18, 83, 16, muted, true);
            app.Label("音符流", 229, 83, 15, muted, true);
            app.OutlineButton("‹", 16, 101, 34, 36, () => MoveEvent(token, -1), EditorTheme.Subtle, 21);
            app.OutlineButton("移至当前拍", 53, 101, 124, 36, () => MoveEvent(token, 0), EditorTheme.Filled, 16);
            app.OutlineButton("›", 180, 101, 34, 36, () => MoveEvent(token, 1), EditorTheme.Subtle, 21);
            if (app.chart.Alpha?.Streams.Length > 0)
                app.OutlineButton(StreamName(token.Stream) + "   ›", 227, 101, 116, 36, () => PickStream(token), EditorTheme.Subtle);
            else
                app.Label("主谱", 229, 119, 17, muted, true);
            app.Box(18, 152, 324, 1, line);
            app.Box(16, 164, 328, 32, line, 1, 6);
            app.Box(17, 165, 326, 30, app.Hover(16, 164, 328, 32) > .5f ? EditorTheme.Button : EditorTheme.Input, 1, 5);
            app.Label(Summary(slider?.Raw ?? token.Raw, 44), 25, 180, 14, EditorTheme.Code, false, false, 282);
            app.Label("…", 318, 178, 17, muted, true);
            app.Hit(16, 164, 328, 32, () => app.Input("编辑 Simai Alpha", token.Raw, s => Change(token, s.Trim())));
            if (variants.Length > 1)
                app.OutlineButton("模板  " + variants.Length + "  ›", 16, 214, 116, 34, () => app.ShowPopup("替换为模板",
                    variants.Select(raw => new Option(raw, () => { focusField = 0; Change(token, raw); })), app.mouse), EditorTheme.Subtle);
            else
                app.Label("参数", 18, 231, 16, muted, true);
            app.OutlineButton("撤销", 210, 214, 63, 34, () => app.RunCommand(Cmd.Undo), EditorTheme.Subtle, 16);
            app.OutlineButton("重做", 280, 214, 64, 34, () => app.RunCommand(Cmd.Redo), EditorTheme.Subtle, 16);
            DrawFields(token);
            app.Box(16, 580, 328, 1, line);
            app.OutlineButton("定位", 16, 590, 93, 37, () => app.Seek(token.Time), EditorTheme.Subtle);
            app.OutlineButton("播放 / 暂停", 116, 590, 111, 37, app.Toggle, EditorTheme.Subtle);
            app.Box(244, 595, 1, 27, line);
            app.OutlineButton("删除", 262, 590, 82, 37, app.DeleteEffects, EditorTheme.Delete);
            app.Label(InspectorHint(token.Name), 18, 648, 14, muted, false, false, 322);
            app.Btn("事件列表   Esc", 16, footer, 155, app.ClearEffects, false, 40);
            app.Btn("复制到当前拍", 178, footer, 166, () =>
                app.CopyDesignTo(app.WithMediaEnds(app.designSelection),app.Snap(app.Time),app.designSelection), false, 40);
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
                Field(token, arguments[row.Left], row.Left, y, 14, row.Right >= 0);
                if (row.Right >= 0) Field(token, arguments[row.Right], row.Right, y, 182, true);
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
            if (arguments.Count <= 2 || !Folded(Section(focus))) FieldTools(token, focus, FieldToolsY);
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

        void Field(AlphaToken token, AlphaArgument arg, int index, int y, int x, bool paired)
        {
            bool chosen = focusField == index;
            string value = slider?.Field == arg ? slider.Value : arg.Value;
            bool scrub = Scrubbable(arg);
            app.OutlineButton((scrub ? "↔ " : "") + arg.Label, x, y, paired ? 73 : 104, 35, () =>
            {
                focusField = index;
                if (!scrub) return;
                if (app.Playing) app.Toggle();
                slider = new(token, arg, app.chart, app.mouse.X, 0, 0, 0, app.cfg.Dim);
            }, chosen ? EditorTheme.Current : EditorTheme.Subtle, 14);
            void Choose(string s)
            {
                focusField = index;
                SetValue(token, arg, s);
            }
            if (arg.Label == "模式" && arg.Options.Length > 1)
            {
                int span = 224 / arg.Options.Length;
                for (int i = 0; i < arg.Options.Length; i++)
                {
                    string option = arg.Options[i];
                    app.Btn(option, 124 + i * span, y, span - 4, () => Choose(option),
                        option.Equals(value, StringComparison.OrdinalIgnoreCase), 34, cyan, 14);
                }
                return;
            }
            void Edit()
            {
                focusField = index;
                if (arg.Label=="缓动")
                {
                    var channel = new AlphaChannel(token.Raw);
                    int part = AlphaChannel.EntryOf(arguments,arg);
                    app.EasingPicker(arg.Value,name => Change(token,channel.Ease(part,name)));
                    return;
                }
                if (arg.Options.Length > 0)
                {
                    app.ShowPopup(arg.Label, arg.Options.Select(o => new Option(
                        arg.Kind == AlphaValueKind.ComboMode ? AlphaArgument.ComboChoices.FirstOrDefault(c => c.Key == o).Label ?? "恢复默认" : o,
                        () => Choose(o), o.Equals(value, StringComparison.OrdinalIgnoreCase) ? "当前" : "")), app.mouse);
                    return;
                }
                if (arg.Label == "内容" && value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                {
                    var plain = value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
                    app.Input("字幕内容", plain, s => Choose("\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""));
                }
                else
                    app.Input(arg.Label, value, s => Choose(s.Trim()));
            }
            if (arg.Kind == AlphaValueKind.MediaPath || arg.Label == "字体")
            {
                app.Btn(Summary(value, 20), 124, y, 174, Edit, false, 34);
                app.Btn("…", 304, y, 40, () => PickAsset(arg.Label == "字体" ? "font" : token.Name == "AUDIO" ? "audio" : "overlay", Choose), false, 34);
                return;
            }
            if (paired)
            {
                app.Btn(Summary(FieldValue(arg, value), 11), x + 76, y, 85, Edit, false, 34, bright, 14);
                return;
            }
            bool step = arg.Options.Length > 0 || scrub;
            if (step)
                app.Btn("−", 124, y, 32, () => Choose(arg.StepValue(-1)), false, 34);
            app.Btn(Summary(FieldValue(arg, value), step ? 16 : 24), step ? 161 : 124, y, step ? 146 : 220, Edit, false, 34, bright, 15);
            if (step)
                app.Btn("+", 312, y, 32, () => Choose(arg.StepValue(1)), false, 34);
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
                    app.Btn(name, 16 + (i % 2) * 167, y + i / 2 * 39, 161, () => Set(key), ComboMode(key) == ComboMode(arg.Value) && arg.Value != "Default", 34);
                }
                app.Btn("恢复默认", 16, y + 195, 328, () => Set("Default"), arg.Value == "Default", 34);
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
                    app.Btn("默认", 283, y, 61, () => Set("Default"), false, 33);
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
            string raw = s.Field.Replace(s.Token.Raw, value);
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
                    throw new FormatException("工程或所选事件已改变，请重新选择素材");
                choose(path);
            });
        }
    }
}
