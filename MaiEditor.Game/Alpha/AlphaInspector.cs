using System.Globalization;
using MajdataCore;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Sprites;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const int pageSize = 6;
        int pageCount;
        Container fields = null!;
        const string warning = "FF879A";
        readonly List<AlphaNode> nodes = [];
        string? sliderPending;
        double nextSlide;
        SettingBar? bar;
        OsuSpriteText? rawLabel;
        bool changing;

        void Properties()
        {
            FlushBar();
            right.Clear();
            bar = null;
            right.Add(Block(0, 0, 360, app.workHeight, panel));
            right.Add(Block(0, 0, 360, 61, "2C3935"));
            Text(right, title == "" ? "可视化编辑" : names.GetValueOrDefault(title, title), 18, 30, 22, bright, true, 171);
            if (title != "" && names.ContainsKey(title)) Text(right, title, 170, 31, 15, cyan, true, 121);
            ActionButton(right, "", 306, 10, 42, 41, dialog.Docked ? app.ClearEffects : dialog.Close, muted, icon: FontAwesome.Solid.Times);
            Text(right, "时间", 18, 86, 16, muted);
            Text(right, "音符流", 229, 86, 16, muted);
            ActionButton(right, "‹", 16, 101, 34, 36, () => Move(-1), cyan, true, 21);
            ActionButton(right, "移至当前拍", 53, 101, 124, 36, () => { Move(0); }, bright, true);
            ActionButton(right, "›", 180, 101, 34, 36, () => Move(1), cyan, true, 21);
            if (token is { Name: "叠加流" } marker)
                Text(right, StreamCaption(marker.Stream), 229, 119, 17, cyan, true, 114);
            else if (note != null || raw.StartsWith('@') || raw.StartsWith('&') || original.Alpha?.Streams.Length is not > 0)
                Text(right, StreamName(stream), 229, 119, 17, muted, true, 114);
            else
                ActionButton(right, StreamName(stream) + "   ›", 227, 101, 116, 36, SelectStream, cyan, true);
            right.Add(Block(18, 152, 324, 1, line));
            ActionButton(right, "", 16, 165, 328, 42, () => app.Input("编辑 Simai Alpha", raw, v => Change(v.Trim())), cyan, true);
            right.Add(rawLabel = UiText(Short(raw.Length == 0 ? "待删除" : raw, 120), 27, 186, 17, cyan, true, 305));
            if (!isNote && raw != "" && (title == "COMBODISPLAY" ||
                AlphaArgument.Parse(raw).FirstOrDefault() is { Label: "模式", Options.Length: > 1 }))
                Text(right, "参数", 18, 231, 15, muted, true);
            else if (examples.Length > 1)
            {
                ActionButton(right, "‹", 16, 215, 31, 32, () => Cycle(-1), muted, false, 19);
                ActionButton(right, $"模板  {variant + 1} / {examples.Length}", 48, 215, 115, 32, () => Cycle(1), muted, false, 16);
                ActionButton(right, "›", 164, 215, 31, 32, () => Cycle(1), muted, false, 19);
            }
            else Text(right, isNote ? "物件节点" : "参数", 18, 231, 15, muted, true);
            ActionButton(right, "撤销", 225, 215, 55, 32, () => History(false), dialog.Docked || undo.Count > 0 ? bright : muted, false, 16);
            ActionButton(right, "重做", 287, 215, 55, 32, () => History(true), dialog.Docked || redo.Count > 0 ? bright : muted, false, 16);
            right.Add(fields = new Container { RelativeSizeAxes = Axes.Both });
            RefreshFields();
            right.Add(Block(18, 576, 324, 1, line));
            ActionButton(right, "定位", 16, 587, 104, 36, () => app.Seek(time), muted, true, 15);
            ActionButton(right, "播放 / 暂停", 127, 587, 110, 36, app.Toggle, cyan, true, 15);
            if (token != null || note != null)
                ActionButton(right, "删除", 246, 587, 98, 36, () => Change(""), warning, true, 15);
            else
                ActionButton(right, "重置", 246, 587, 98, 36, () => Change(examples[variant], 0), muted, true, 15);
            Status();
            if (dialog.Docked)
            {
                Solid(right, "事件列表   Esc", 18, 669, 150, 42, app.ClearEffects);
                Solid(right, "复制到当前拍", 178, 669, 164, 42, () => app.CopyDesignTo(app.WithMediaEnds(app.designSelection), app.Snap(app.Time)));
                return;
            }
            Solid(right, "取消   Esc", 18, 669, 140, 42, dialog.Close);
            Solid(right, raw == "" ? "确认删除" : "应用   Enter", 170, 669, 172, 42, Apply,
                preview == null ? null : raw == "" ? warning : cyan);
        }

        void Status()
        {
            dialog.Status.Text = Short(hint, 120);
            dialog.Status.Colour = Col(hint == "" ? muted : warning);
        }

        void SelectStream()
        {
            if (app.Playing) app.Toggle();
            var menu = app.Popup(null, 284, 350);
            menu.Dim.Alpha = .23f;
            menu.Card.Anchor = menu.Card.Origin = Anchor.TopRight;
            menu.Card.Position = new(-17, NoteTracks.Bottom + 144);
            menu.Card.CornerRadius = 10;
            var browser = new StreamBrowser(app, original, stream, id => menu.Run(() =>
            {
                menu.Close();
                if (!dialog.Current || stream == id) return;
                Remember();
                stream = id;
                if (id > 0) time = Math.Max(time, original.Alpha!.Streams[id - 1].Time);
                if (title != "") Preview();
                if (!dialog.Docked || title == "") Properties();
            }), menu.Close);
            menu.Card.Add(browser);
            menu.Scroll = browser.Scroll;
            menu.Shortcut = e => browser.Navigate(e.Key);
            menu.Back = () => browser.Navigate(Key.Escape);
            menu.Point = (button, p) =>
            {
                if (button != MouseButton.Left || !browser.Contains(app.stage.ToScreenSpace(p))) menu.Close();
            };
        }

        void Move(int direction)
        {
            Remember();
            if (direction == 0) time = app.Snap(app.Time);
            else
            {
                var t = AlphaEditing.Stream(original, stream).At(time + .001 * direction);
                time = Math.Clamp(t.Snap(time + direction * t.Beat / app.divisor, app.divisor), 0, app.Duration);
            }
            app.Seek(time);
            if (title != "") Preview();
            Properties();
        }

        void Cycle(int direction)
        {
            variant = (variant + direction + examples.Length) % examples.Length;
            page = 0;
            Change(examples[variant], 0);
        }

        void RefreshFields()
        {
            pageCount = 1;
            selectedLabel = null;
            bar = null;
            fields.Clear();
            nodes.Clear();
            if (raw == "") return;
            if (isNote) NodeFields();
            else ArgumentFields();
        }

        void TurnPage(int delta)
        {
            if (pageCount <= 1 || bar?.IsDragged == true || changing) return;
            int next = Math.Clamp(page + delta, 0, pageCount - 1);
            if (page == next) return;
            page = next;
            current = page * pageSize;
            RefreshFields();
        }

        int Pages(int count)
        {
            int pages = pageCount = Math.Max(1, (count + pageSize - 1) / pageSize);
            page = Math.Clamp(page, 0, pages - 1);
            current = Math.Clamp(current, 0, Math.Max(0, count - 1));
            if (pages > 1)
            {
                ActionButton(fields, "‹", 243, 533, 29, 32, () => TurnPage(-1), muted, true, 20);
                Text(fields, $"{page + 1}/{pages}", 280, 549, 14, muted);
                ActionButton(fields, "›", 314, 533, 29, 32, () => TurnPage(1), muted, true, 20);
            }
            return page * pageSize;
        }

        readonly Dictionary<string, string> modeValues = new(StringComparer.OrdinalIgnoreCase);
        bool changingMode;
        void SwitchMode(AlphaArgument field, string value)
        {
            if (field.Value.Equals(value, StringComparison.OrdinalIgnoreCase)) return;
            modeValues[field.Value] = raw;
            changingMode = true;
            try { Change(AlphaModes.Switch(raw, value, modeValues.GetValueOrDefault(value)), 0); }
            finally { changingMode = false; }
        }

        void ArgumentFields()
        {
            var args = AlphaArgument.Parse(raw);
            if (args.Count == 0)
            {
                if (title == "SectionColor") Palette(270, value => Change("@" + value));
                if (title == "叠加流")
                {
                    if (token is { } layer && preview == source)
                        Solid(fields, "编辑此流    Compose", 18, 374, 324, 42, () =>
                        {
                            if (app.Body != source) throw new FormatException("谱面已更新，请重新选择");
                            dialog.Close();
                            app.ChooseStream(layer.Stream, true);
                        }, cyan);
                    Text(fields, "分拍", 18, 285, 18, muted);
                    int open = raw.IndexOf('{'), close = raw.IndexOf('}');
                    if (open >= 0 && close > open)
                    {
                        int[] grids = [4, 8, 12, 16, 24, 32];
                        for (int i = 0; i < grids.Length; i++)
                        {
                            string value = grids[i].ToString();
                            ActionButton(fields, value, 18 + i * 54, 312, 50, 36,
                                () => Change(raw[..(open + 1)] + value + raw[close..]),
                                raw[(open + 1)..close] == value ? cyan : muted, true, 17);
                        }
                    }
                }
                else if (title == "Meter")
                {
                    Text(fields, "拍号", 18, 282, 16, muted);
                    string[] signatures = ["2/4", "3/4", "4/4", "5/4", "6/8", "7/8", "9/8", "12/8"];
                    for (int i = 0; i < signatures.Length; i++)
                    {
                        string value = signatures[i];
                        ActionButton(fields, value, 18 + i % 4 * 82, 307 + i / 4 * 43, 77, 37,
                            () => Change("@" + value), raw == "@" + value ? cyan : muted, true);
                    }
                }
                else if (title is "ClipStart" or "ClipEnd")
                {
                    ActionButton(fields, "试听标记范围", 18, 278, 200, 39, app.PlayAlphaClip, cyan, true);
                }
                return;
            }
            int start = Pages(args.Count);
            for (int i = start; i < Math.Min(start + pageSize, args.Count); i++)
            {
                var arg = args[i];
                int at = i;
                int y = 255 + (i - start) * 39;
                ActionButton(fields, arg.Label, 13, y, 108, 35, () => { current = at; Properties(); }, at == current ? cyan : muted, at == current, 16, false);
                if (arg.Kind == AlphaValueKind.MediaPath || arg.Label == "字体")
                {
                    var kind = arg.Label == "字体" ? FileModeChoice.AlphaFont :
                        title == "AUDIO" ? FileModeChoice.AlphaAudio : FileModeChoice.AlphaOverlay;
                    ActionButton(fields, arg.Value, 124, y, 175, 35, () =>
                        app.Input(arg.Label, arg.Value, s => Change(arg.Replace(raw, s.Trim()), at)), bright, false, 16);
                    ActionButton(fields, "…", 303, y, 40, 35, () => app.PickLocalAsset(kind, path =>
                    {
                        if (path.IndexOfAny([',', '(', ')', '<', '>', '"']) >= 0) throw new FormatException("文件名包含指令分隔符");
                        Change(arg.Replace(raw, path), at);
                    }), cyan, true, 20);
                    continue;
                }
                if (arg.Label == "模式" && arg.Options.Length > 1)
                {
                    int span = 222 / arg.Options.Length;
                    for (int k = 0; k < arg.Options.Length; k++)
                    {
                        string option = arg.Options[k];
                        bool selected = arg.Value.Equals(option, StringComparison.OrdinalIgnoreCase);
                        ActionButton(fields, option, 124 + k * span, y, span - 4, 35, () => SwitchMode(arg, option),
                            selected ? cyan : muted, selected, 15);
                    }
                    continue;
                }
                bool switchable = arg.Options.Length > 0 || arg.Kind is AlphaValueKind.Number or AlphaValueKind.Scale or AlphaValueKind.Duration;
                if (switchable) ActionButton(fields, "−", 124, y, 31, 35, () => Change(arg.Replace(raw, arg.StepValue(-1)), at), muted, true, 17);
                var value = ActionButton(fields, arg.Label == "暗度" ? Number(Math.Round(CoverValue(arg), 4)) : arg.Value, switchable ? 159 : 124, y, switchable ? 150 : 218, 35, () =>
                {
                    current = at;
                    if (arg.Label == "暗度")
                    {
                        app.NumberDialog("暗度    0 – 1", CoverValue(arg), v =>
                            Change(arg.Replace(raw, Number(Math.Round(Math.Clamp(v, 0, 1), 4)))));
                        return;
                    }
                    if (arg.Options.Length > 0) { Change(arg.Replace(raw, arg.StepValue(1))); return; }
                    if (arg.Kind == AlphaValueKind.Text && arg.Value.StartsWith('"') && arg.Value.EndsWith('"') && arg.Value.Length >= 2)
                    {
                        string plain = arg.Value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
                        app.Input(arg.Label, plain, s => Change(arg.Replace(raw, "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"")));
                    }
                    else app.Input(arg.Label, arg.Value, s => Change(arg.Replace(raw, s.Trim())));
                }, bright, true, 16);
                if (switchable) ActionButton(fields, "+", 313, y, 31, 35, () => Change(arg.Replace(raw, arg.StepValue(1)), at), muted, true, 17);
                if (at == current) selectedLabel = value.Title;
            }
            var focus = args[current];
            int yTool = 267 + Math.Min(pageSize, args.Count - start) * 39;
            if (focus.Label == "字体")
            {
                string[] fonts = ["Default", "Allerta", "NotoSansSC"];
                for (int i = 0; i < fonts.Length; i++)
                {
                    var font = fonts[i];
                    ActionButton(fields, font, 16 + i * 110, yTool, 106, 36, () => Change(focus.Replace(raw, font)),
                        focus.Value == font ? cyan : muted, true, 15);
                }
            }
            else if (focus.Kind == AlphaValueKind.ComboMode)
            {
                bool reset = focus.Value.Equals("Default", StringComparison.OrdinalIgnoreCase);
                var selected = ComboMode(focus.Value);
                for (int i = 0; i < AlphaArgument.ComboChoices.Count; i++)
                {
                    var choice = AlphaArgument.ComboChoices[i];
                    bool active = !reset && selected == ComboMode(choice.Key);
                    ActionButton(fields, choice.Label, 16 + i % 2 * 166, yTool + i / 2 * 38, 161, 34,
                        () => Change(focus.Replace(raw, choice.Key)), active ? cyan : muted, active, 16);
                }
                ActionButton(fields, "恢复默认", 16, yTool + 190, 327, 34,
                    () => Change(focus.Replace(raw, "Default")), reset ? cyan : muted, reset, 16);
            }
            else if (focus.Label == "暗度")
            {
                AddSlider(focus, yTool, CoverValue(focus), 0, 1);
                ActionButton(fields, "恢复默认", 16, yTool + 51, 326, 38, () => Change(focus.Replace(raw, "Default")),
                    focus.Value.Equals("Default", StringComparison.OrdinalIgnoreCase) ? cyan : muted, true, 16);
            }
            else if (focus.Kind == AlphaValueKind.Color) Palette(yTool, v => Change(focus.Replace(raw, v)));
            else if (focus.Kind == AlphaValueKind.Duration) Times(yTool, v => Change(focus.Replace(raw, v)));
            else if (focus.Options.Length == 0 && focus.Kind is AlphaValueKind.Number or AlphaValueKind.Scale &&
                float.TryParse(focus.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float amount) && float.IsFinite(amount))
            {
                var (min, max) = focus.Label switch
                {
                    "角度" or "方向" or "起始角度" or "结束角度" => (-180, 180),
                    "横坐标" or "纵坐标" or "水平偏移" or "垂直偏移" => (-1, 1),
                    "出生半径" or "终点半径" => (-6, 8),
                    "字号" or "频率" => (1, 120),
                    "图层" => (0, 16),
                    _ when title is "SV" or "HS" => (-4, 4),
                    _ when title is "SIZE" or "SIZEV" or "ZOOM" or "BLOOM" => (0, 4),
                    _ when title == "LENSDISTORT" => (-1, 1),
                    _ => (0, 1)
                };
                AddSlider(focus, yTool, amount, Math.Min(amount, min), Math.Max(amount, max));
            }
        }

        float CoverValue(AlphaArgument arg) => float.TryParse(arg.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)
            && float.IsFinite(v) ? Math.Clamp(v, 0, 1) : app.cfg.Dim;

        void AddSlider(AlphaArgument field, int y, float amount, float min, float max)
        {
            string before = raw;
            fields.Add(bar = new SettingBar(min, max, field.Step == 1 ? 1 : .01f, amount, amount, v =>
            {
                string value = Number(Math.Round((double)v, 3));
                if (selectedLabel != null) selectedLabel.Text = value;
                sliderPending = field.Replace(before, value);
                if (rawLabel != null) rawLabel.Text = Short(sliderPending, 120);
            }) { Position = new(22, y + 5), Width = 316 });
        }

        OsuSpriteText? selectedLabel;
        void FlushBar()
        {
            if (sliderPending != null)
            {
                if (!changing) { Remember(); changing = true; }
                raw = sliderPending;
                sliderPending = null;
                Preview();
                Status();
                nextSlide = app.Clock.CurrentTime + 45;
            }
            if (changing && bar?.IsDragged != true)
            {
                changing = false;
                if (dialog.Docked)
                {
                    app.UseChart(original);
                    dialog.Run(CommitFieldEdit);
                }
                else app.Scheduler.Add(() => { if (dialog.Current && !changing) Properties(); });
            }
        }

        void Palette(int y, Action<string> pick)
        {
            string[] values = ["FF749F", "FFB35D", "FFE751", "7CF78F", cyan, "6BCFFF", "A38BFF", "FFFFFF"];
            for (int index = 0; index < values.Length; index++)
            {
                string color = values[index];
                var chip = new StudioButton { Position = new(18 + index * 41, y), Size = new(36, 29),
                    BackgroundColour = Col(color), Action = () => dialog.Run(() => pick(color)) };
                fields.Add(chip);
            }
        }

        void Times(int y, Action<string> pick)
        {
            string[] spans = ["16:1", "8:1", "4:1", "2:1", "1:1"];
            for (int i = 0; i < spans.Length; i++)
            {
                string value = spans[i];
                ActionButton(fields, value, 18 + i * 66, y, 61, 30, () => pick(value), cyan, true, 16);
            }
        }
    }
}
