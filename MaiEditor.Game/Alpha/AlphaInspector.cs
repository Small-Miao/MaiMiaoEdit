using System.Globalization;
using MajdataCore;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.Containers;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const int pageSize = 6;
        int pageCount;
        Container fields = null!;
        const string warning = EditorTheme.Danger;
        readonly List<AlphaNode> nodes = [];
        string? sliderPending;
        double nextSlide;
        SettingBar? bar;
        OsuSpriteText? rawLabel;
        bool changing;

        void Properties()
        {
            FlushBar();
            if (inspectorScroll != null) savedFieldOffset = inspectorScroll.Current;
            inspectorScroll = null;
            right.Clear();
            bar = null;
            right.Add(Block(0, 0, 360, app.workHeight, SidebarColour));
            right.Add(Block(0, 0, 360, 60, EditorTheme.Heading));
            Text(right, title == "" ? Ui.Tr("可视化编辑") : NameOf(title), 18, 30, 22, bright, true, 171);
            if (title != "" && names.ContainsKey(title)) Text(right, title, 170, 31, 15, cyan, true, 121);
            ActionButton(right, "", 306, 10, 42, 41, dialog.Docked ? app.ClearEffects : dialog.Close, muted, icon: FontAwesome.Solid.Times);
            if (dialog.Docked && token != null && AutomationSummary(token))
            {
                dialog.Status.Text = "";
                rawLabel = null;
                return;
            }
            Text(right, Stamp(time), 18, 83, 16, muted, true);
            Text(right, Ui.Tr("音符流"), 229, 83, 15, muted, true);
            ActionButton(right, "‹", 16, 101, 34, 36, () => Move(-1), cyan, true, 21).Framed(EditorTheme.Subtle);
            ActionButton(right, Ui.Tr("移至当前拍"), 53, 101, 124, 36, () => Move(0), bright, true).Framed(EditorTheme.Filled);
            ActionButton(right, "›", 180, 101, 34, 36, () => Move(1), cyan, true, 21).Framed(EditorTheme.Subtle);
            if (token is { Name: "叠加流" } marker)
                Text(right, StreamCaption(marker.Stream), 229, 119, 17, cyan, true, 114);
            else if (note != null || raw.StartsWith('@') || raw.StartsWith('&') || original.Alpha?.Streams.Length is not > 0)
                Text(right, StreamName(stream), 229, 119, 17, muted, true, 114);
            else
                ActionButton(right, StreamName(stream) + "   ›", 227, 101, 116, 36, SelectStream, cyan, true).Framed(EditorTheme.Subtle);
            right.Add(Block(18, 152, 324, 1, line));
            ActionButton(right, "", 16, 164, 328, 32, () => app.Input(Ui.Tr("编辑 Simai Alpha"), raw, v =>
            {
                if (dialog.Docked && v.Trim().Length == 0) throw new FormatException(Ui.Tr("请填写事件指令，删除请使用删除按钮"));
                Change(v.Trim());
            })).Framed(EditorTheme.Source);
            right.Add(rawLabel = UiText(Short(raw.Length == 0 ? Ui.Tr("待删除") : raw, 44), 25, 180, 14, EditorTheme.Code, false, 282));
            Text(right, "…", 318, 178, 17, muted, true);
            ReadProperties(raw);
            if (!isNote && properties.Command != null)
                PropertyTools(token);
            else
            {
                if (isNote && examples.Length > 1)
                {
                    ActionButton(right, "‹", 16, 215, 31, 32, () => Cycle(-1), muted, false, 19);
                    ActionButton(right, Ui.F($"模板  {variant + 1} / {examples.Length}"), 48, 215, 115, 32, () => Cycle(1), muted, false, 16);
                    ActionButton(right, "›", 164, 215, 31, 32, () => Cycle(1), muted, false, 19);
                }
                else Text(right, isNote ? Ui.Tr("物件节点") : Ui.Tr("参数"), 18, 231, 15, muted, true);
                ActionButton(right, Ui.Tr("撤销"), 210, 214, 63, 34, () => History(false))
                    .Framed(dialog.Docked || undo.Count > 0 ? EditorTheme.Subtle : EditorTheme.Source);
                ActionButton(right, Ui.Tr("重做"), 280, 214, 64, 34, () => History(true))
                    .Framed(dialog.Docked || redo.Count > 0 ? EditorTheme.Subtle : EditorTheme.Source);
            }
            right.Add(fields = new Container { RelativeSizeAxes = Axes.Both });
            RefreshFields();
            right.Add(Block(16, 580, 328, 1, line));
            ActionButton(right, Ui.Tr("定位"), 16, 590, 93, 37, () => app.Seek(time), muted, false, 15).Framed(EditorTheme.Subtle);
            ActionButton(right, Ui.Tr("播放 / 暂停"), 116, 590, 111, 37, app.Toggle, cyan, false, 15).Framed(EditorTheme.Subtle);
            right.Add(Block(244, 595, 1, 27, line));
            if (token != null || note != null)
                ActionButton(right, Ui.Tr("删除"), 262, 590, 82, 37, () => Change(""), warning, false, 15).Framed(EditorTheme.Delete);
            else
                ActionButton(right, Ui.Tr("重置"), 262, 590, 82, 37, () => Change(examples[variant], 0), muted, true, 15);
            Status();
            if (dialog.Docked)
            {
                var separator = Block(15, -65, 330, 1, line);
                separator.Anchor = Anchor.BottomLeft;
                right.Add(separator);
                Solid(right, Ui.Tr("事件列表   Esc"), 16, -53, 155, 40, app.ClearEffects, anchor: Anchor.BottomLeft);
                Solid(right, Ui.Tr("复制到当前拍"), 178, -53, 166, 40,
                    () => app.CopyDesignTo(app.WithMediaEnds(app.designSelection), app.Snap(app.Time)), anchor: Anchor.BottomLeft);
                return;
            }
            Solid(right, Ui.Tr("取消   Esc"), 18, 669, 140, 42, dialog.Close);
            Solid(right, raw == "" ? Ui.Tr("确认删除") : Ui.Tr("应用   Enter"), 170, 669, 172, 42, Apply,
                preview == null ? null : raw == "" ? warning : cyan);
        }

        void Status()
        {
            dialog.Status.Text = dialog.Docked && hint == "" ? InspectorHint(title) : Short(hint, 120);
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
                if (dialog.Docked && token != null && app.FoldedRun(token) is { } run)
                {
                    app.MoveAutomation(run, id, token.Time);
                    return;
                }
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
            if (dialog.Docked && token != null)
            {
                MoveEvent(token, direction);
                return;
            }
            Remember();
            if (direction == 0) time = app.Snap(app.Time);
            else
            {
                var grid = AlphaEditing.Stream(original, stream);
                double at = time + .001 * direction;
                var t = (app.page == 3 ? AlphaEditing.DesignGrid(original, grid, at) : grid).At(at);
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
            var args = properties.Fields;
            if (args.Count == 0)
            {
                if (title == "SectionColor") Palette(270, value => Change("@" + value));
                if (title == "叠加流")
                {
                    if (token is { } layer && preview == source)
                        Solid(fields, Ui.Tr("编辑此流    Compose"), 18, 374, 324, 42, () =>
                        {
                            if (app.Body != source) throw new FormatException(Ui.Tr("谱面已更新，请重新选择"));
                            dialog.Close();
                            app.ChooseStream(layer.Stream, true);
                        }, cyan);
                    Text(fields, Ui.Tr("分拍"), 18, 285, 18, muted);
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
                    Text(fields, Ui.Tr("拍号"), 18, 282, 16, muted);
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
                    ActionButton(fields, Ui.Tr("试听标记范围"), 18, 278, 200, 39, app.PlayAlphaClip, cyan, true);
                }
                return;
            }
            current = Math.Clamp(current, 0, args.Count - 1);
            LayoutFields(args);
            var content = new Container { Size = new(344, fieldExtent) };
            var scroll = inspectorScroll = new OsuScrollContainer
            {
                Position = new(0, fieldTop), Size = new(360, Math.Min(fieldWindow, fieldExtent)),
                Masking = true, ScrollbarOverlapsContent = true
            };
            scroll.Add(content);
            fields.Add(scroll);
            var offset = Math.Clamp(savedFieldOffset, 0, MaxFieldScroll);
            if (offset > 0) app.Scheduler.Add(() => { if (inspectorScroll == scroll && dialog.Current) scroll.ScrollTo(offset, false); });
            foreach (var row in fieldRows)
            {
                if (row.Left < 0)
                {
                    int group = row.Section;
                    ActionButton(content, SectionTitle(group, title), 10, row.Y, 332, groupHeight - 1,
                        () => { foldedSections ^= 1 << group; Properties(); }, muted, false, 15, false,
                        Folded(group) ? FontAwesome.Solid.ChevronRight : FontAwesome.Solid.ChevronDown);
                    content.Add(Block(237, row.Y + 14, 103, 1, line));
                    continue;
                }
                AddField(row.Left, row.Y + 5);
            }
            void AddField(int at, int y)
            {
                var arg = args[at];
                bool active = at == current, draggable = Scrubbable(arg);
                void Focus() { current = at; Properties(); }
                var tone = active ? EditorTheme.Current : EditorTheme.Subtle;
                if (!draggable)
                {
                    ActionButton(content, "", 14, y - 3, 132, 43, Focus).Framed(tone);
                    Text(content, Ui.Tr(arg.Label.Trim()), 23, y + 10, 15, tone.Text, true, 118);
                    Text(content, Purpose(title, arg), 23, y + 28, 12, muted, false, 118);
                }
                if (arg.Kind == AlphaValueKind.MediaPath || arg.Label == "字体")
                {
                    var kind = arg.Label == "字体" ? FileModeChoice.AlphaFont :
                        title == "AUDIO" ? FileModeChoice.AlphaAudio : FileModeChoice.AlphaOverlay;
                    ActionButton(content, FieldValue(arg, arg.Value), 154, y, 144, 36, () =>
                        app.Input(Ui.Tr(arg.Label), arg.Value, s => Change(arg.Replace(raw, s.Trim()), at)), bright, false, 16).Framed(EditorTheme.Filled);
                    ActionButton(content, "…", 303, y, 40, 35, () => app.PickLocalAsset(kind, path =>
                    {
                        if (path.IndexOfAny([',', '(', ')', '<', '>', '"']) >= 0) throw new FormatException(Ui.Tr("文件名包含指令分隔符"));
                        Change(arg.Replace(raw, path), at);
                    }), cyan, true, 20);
                    return;
                }
                if (arg.Label == "模式" && arg.Options.Length > 1)
                {
                    int span = 194 / arg.Options.Length;
                    for (int k = 0; k < arg.Options.Length; k++)
                    {
                        string option = arg.Options[k];
                        bool selected = arg.Value.Equals(option, StringComparison.OrdinalIgnoreCase);
                        ActionButton(content, OptionName(option), 154 + k * span, y, span - 4, 36, () => SwitchMode(arg, option),
                            selected ? cyan : muted, selected, 15);
                    }
                    return;
                }
                bool step = arg.Options.Length > 0 || draggable;
                if (step) ActionButton(content, "−", 154, y, 26, 36, () => Change(arg.Replace(raw, arg.StepValue(-1)), at), muted, true, 17);
                string displayValue = arg.Label == "暗度" ? Number(Math.Round(CoverValue(arg), 4)) : arg.Value;
                var value = ActionButton(content, FieldValue(arg, displayValue),
                    step ? 184 : 154, y, step ? 128 : 190, 36, () =>
                {
                    current = at;
                    if (arg.Label == "暗度")
                    {
                        app.NumberDialog(Ui.Tr("暗度    0 – 1"), CoverValue(arg), v =>
                            Change(arg.Replace(raw, Number(Math.Round(Math.Clamp(v, 0, 1), 4)))));
                        return;
                    }
                    if (arg.Options.Length > 0)
                    {
                        app.ShowPopup(Ui.Tr(arg.Label), arg.Options.Select(opt => new Option(FieldValue(arg with { Implicit = false }, opt),
                            () => Change(arg.Replace(raw, opt), at), opt.Equals(arg.Value, StringComparison.OrdinalIgnoreCase) ? "●" : "")), app.mouse);
                        return;
                    }
                    if (arg.Kind == AlphaValueKind.Text && arg.Value.StartsWith('"') && arg.Value.EndsWith('"') && arg.Value.Length >= 2)
                    {
                        string plain = arg.Value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
                        app.Input(Ui.Tr(arg.Label), plain, s => Change(arg.Replace(raw, "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"")));
                    }
                    else app.Input(Ui.Tr(arg.Label), arg.Value, s => Change(arg.Replace(raw, s.Trim())));
                }, bright, true, 15).Framed(EditorTheme.Filled);
                if (step) ActionButton(content, "+", 316, y, 28, 36, () => Change(arg.Replace(raw, arg.StepValue(1)), at), muted, true, 17);
                if (active) selectedLabel = value.Title;
                if (draggable)
                {
                    var handle = new ScrubHandle(this, at, arg, value.Title)
                    {
                        Position = new(14, y - 3), Size = new(132, 43), Action = () => dialog.Run(Focus),
                        Masking = true, CornerRadius = 6, BorderThickness = 1, BorderColour = Col(tone.Edge),
                        Children = [
                            Block(0, 0, 132, 43, tone.Fill),
                            Glyph(FontAwesome.Solid.ArrowsAltH, 14, 13, 12, tone.Text),
                            UiText(Ui.Tr(arg.Label.Trim()), 26, 13, 15, tone.Text, true, 100),
                            UiText(Purpose(title, arg), 9, 31, 12, muted, false, 118)
                        ]
                    };
                    content.Add(handle);
                }
            }
            var focus = args[current];
            if (Folded(Section(focus))) return;
            int yTool = FieldToolsY;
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
                    ActionButton(fields, Ui.Tr(choice.Label), 16 + i % 3 * 110, yTool + i / 3 * 36, 106, 33,
                        () => Change(focus.Replace(raw, choice.Key)), active ? cyan : muted, active, 14);
                }
                ActionButton(fields, Ui.Tr("恢复默认"), 126, yTool + 108, 216, 33,
                    () => Change(focus.Replace(raw, "Default")), reset ? cyan : muted, reset, 16);
            }
            else if (focus.Label == "暗度")
            {
                AddSlider(focus, yTool, CoverValue(focus), 0, 1);
                ActionButton(fields, Ui.Tr("恢复默认"), 16, yTool + 51, 326, 38, () => Change(focus.Replace(raw, "Default")),
                    focus.Value.Equals("Default", StringComparison.OrdinalIgnoreCase) ? cyan : muted, true, 16);
            }
            else if (focus.Kind == AlphaValueKind.Color) Palette(yTool, v => Change(focus.Replace(raw, v)));
            else if (focus.Kind == AlphaValueKind.Duration) Times(yTool, v => Change(focus.Replace(raw, v)));
            else if (focus.Options.Length == 0 && focus.Kind is AlphaValueKind.Number or AlphaValueKind.Scale &&
                float.TryParse(focus.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float amount) && float.IsFinite(amount))
            {
                var (min, max) = SliderLimits(title, focus);
                AddSlider(focus, yTool, amount, Math.Min(amount, (float)min), Math.Max(amount, (float)max));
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
                if (selectedLabel != null) selectedLabel.Text = FieldValue(field, value);
                try { sliderPending = field.Replace(before, value); }
                catch (FormatException) { return; }
                if (rawLabel != null) rawLabel.Text = Short(sliderPending, 44);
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
            if (changing && !Scrubbing && bar?.IsDragged != true)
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
