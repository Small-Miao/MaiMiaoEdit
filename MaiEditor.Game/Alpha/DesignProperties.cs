using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        string propertyTarget = "";
        AlphaProperties properties = new("");

        static string TargetName(string id) => id switch
        {
            "" => Ui.Tr("全部"), "tap" => "Tap", "each" => "Each", "hold" => "Hold", "slide" => "Slide",
            "star" => "Star", "break" => "Break", "mine" => "Mine", "touch" => "Touch",
            "touchhold" => "Touch Hold", "slidestar" => "Slide Star", "blockarea" => Ui.Tr("噪域"), "tapline" => "Tap Line",
            _ => id
        };

        static string OptionName(string value) => value switch
        {
            "True" => Ui.Tr("开启"), "False" => Ui.Tr("关"), "Default" => Ui.Tr("默认"), "Instant" => Ui.Tr("瞬时"),
            "Timed" => Ui.Tr("定时"), "Envelope" => Ui.Tr("渐入与渐出"), "Fade" => Ui.Tr("淡入淡出"), "Typewriter" => Ui.Tr("打字机"),
            "TopLeft" => Ui.Tr("左上"), "Center" => Ui.Tr("居中"), "Rewind" => Ui.Tr("回退"), "Once" => Ui.Tr("单次"),
            "NULL" => Ui.Tr("重置"), _ => value
        };

        void ReadProperties(string source)
        {
            properties = new(source, propertyTarget);
            propertyTarget = properties.Target;
        }

        void ApplyProperty(AlphaProperties before, string next, string? target = null)
        {
            if (properties != before) throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
            propertyTarget = target ?? before.Target;
#if WEB
            focusField = fieldOffset = foldedSections = 0;
            if (next != before.Raw) Change(Active!, next);
            else SelectEffect(false);
#else
            current = 0;
            ResetFields();
            if (next != before.Raw) Change(next, 0);
            else Properties();
#endif
        }

        void MoveEvent(AlphaToken token, int direction)
        {
            if (app.designDrag != null || !app.designSelection.Contains(token))
                throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
            var stream = app.EventGrid(token.Stream);
            var grid = AlphaEditing.Ruler(app.chart, stream);
            double when = direction == 0 ? app.Snap(app.Time, grid) :
                BeatGrid.Step(grid, token.Time, app.divisor, direction);
            var related = app.WithMediaEnds([token]);
            double earliest = stream.Cells.FirstOrDefault()?.Time ?? 0;
            double last = Math.Max(earliest, app.Duration - (related[^1].Time - token.Time));
            when = Math.Clamp(when, earliest, last);
            if (Math.Abs(when - token.Time) < .001)
            {
                app.Seek(token.Time);
                return;
            }
            string result;
            AlphaToken placed;
            if (related.Length == 1)
                result = AlphaEditing.WritePlaced(app.body, app.chart,
                    (double)app.doc.FirstMilliseconds(app.doc.Level), when, token.Stream, token.Raw, token, out placed);
            else
            {
                result = AlphaEditing.EditEvents(app.body, app.chart,
                    (double)app.doc.FirstMilliseconds(app.doc.Level), related, when - token.Time, out var placements);
                placed = placements.Single(t => t.Position == token.Position);
            }
            app.CommitDesign(result, [(placed.Raw, placed.Time, placed.Stream)]);
            app.Seek(placed.Time);
        }

        void PickTarget()
        {
            var p = properties;
            var options = new List<Option>();
            void All()
            {
                void Apply() => ApplyProperty(p, p.OnlyTarget(""), "");
                if (p.Targets.Length > 1)
                    app.Confirm(Ui.Tr("改为全部对象？"), Ui.Tr("将使用当前对象的值替换本条指令中其他对象的配置。可撤销。"), Ui.Tr("应用到全部"), Apply);
                else Apply();
            }
            options.Add(new(Ui.Tr("全部"), All, p.Target == "" ? "●" : Ui.Tr("统一设置")));
            foreach (string key in p.Command!.targets)
            {
                string id = AlphaCommandGrammar.NormalizeTarget(key);
                bool exists = p.Targets.Contains(id);
                string status = id == p.Target ? "●" : exists ? Ui.Tr("已设置") : p.Target == "" ? Ui.Tr("选择") : Ui.Tr("+ 添加");
                options.Add(new(TargetName(id), () => ApplyProperty(p, exists ? p.Raw : p.AddTarget(id), id), status));
            }
            if (p.Targets.Length > 1)
                options.Add(new(Ui.Tr("移除当前对象"), () => ApplyProperty(p, p.RemoveTarget(), p.Targets.First(t => t != p.Target)),
                    TargetName(p.Target), Danger: true));
            app.ShowPopup(Ui.Tr("作用对象"), options, app.mouse);
        }

        void PropertyOptions()
        {
            var p = properties;
            var command = p.Command!;
            var options = new List<Option>();
            void Add(string name, Func<string> operation, bool active = false) =>
                options.Add(new(name, () => ApplyProperty(p, operation()), active ? "●" : ""));
            if (p.ValueSpec is { } scalar)
            {
                if (scalar.allowsTransition)
                {
                    Add(Ui.Tr("固定值"), () => p.SetTransition(false), !p.Transition);
                    Add(Ui.Tr("起止值过渡"), () => p.SetTransition(true), p.Transition);
                }
                if (scalar.kind == AlphaValueKind.Scale)
                {
                    Add(Ui.Tr("等比缩放"), () => p.SetSeparateScale(false), !p.SeparateScale);
                    Add(Ui.Tr("独立 X / Y"), () => p.SetSeparateScale(true), p.SeparateScale);
                }
                if (command.name.TrimEnd('V') is "COLOR" or "ALPHA" or "SIZE" or "ANGLE")
                {
                    bool live = command.name.EndsWith('V');
                    Add(Ui.Tr("出生时生效"), () => p.Live(false), !live);
                    Add(Ui.Tr("实时生效"), () => p.Live(true), live);
                }
                if (scalar.allowsNull) Add(Ui.Tr("清除效果"), () => p.SetTargetValue("NULL"), scalar.IsReset(p.TargetValue));
                Add(Ui.Tr("恢复初始值"), () => p.SetTargetValue(command.scalar!.defaultText));
            }
            else
            {
                var modes = AlphaModes.Options(command).AsEnumerable();
                if (p.CanUseEnvelope) modes = modes.Concat(["Timed", "Envelope"]);
                else if (command.name == "JUDGELINEEXPAND") modes = modes.Append("Timed");
                foreach (var mode in modes)
                {
                    if (mode == "Default" && p.Fields[0].Label != "模式")
                        Add(Ui.Tr("恢复默认"), () => p.Fields[0].Replace(p.Raw, "Default"));
                    else Add(OptionName(mode), () => p.SwitchForm(mode), p.CurrentForm == mode);
                }
                if (command.SupportsNullReset) Add(Ui.Tr("清除效果"), () => p.Fields[0].Replace(p.Raw, "NULL"));
            }
            foreach (var item in p.Fields.Where(f => f.Resettable))
                options.Add(new(Ui.Tr(item.Label), () => ApplyProperty(p, item.Reset(p.Raw)), Ui.Tr("恢复默认")));
            options.Add(new(Ui.Tr("撤销"), () => PropertyHistory(false), "Ctrl + Z"));
            options.Add(new(Ui.Tr("重做"), () => PropertyHistory(true), "Ctrl + Y"));
            app.ShowPopup(Ui.Tr("参数选项"), options, app.mouse);
        }

        void PropertyHistory(bool forward)
        {
#if WEB
            app.RunCommand(forward ? Cmd.Redo : Cmd.Undo);
#else
            History(forward);
#endif
        }

        void PropertyTools(AlphaToken? selected)
        {
            var p = properties;
            int x = 16;
            void Tool(string name, int width, Action run)
            {
#if WEB
                app.OutlineButton(name, x, 214, width, 34, run, EditorTheme.Subtle, 15);
#else
                ActionButton(right, name, x, 214, width, 34, run, size: 15).Framed(EditorTheme.Subtle);
#endif
                x += width + 6;
            }
            if (p.Command?.SupportsTargets == true)
            {
                string counter = p.Targets.Length > 1 ? " +" + (p.Targets.Length - 1) : "";
                Tool(TargetName(p.Target) + counter + " ›", 120, PickTarget);
            }
            string form = p.ValueSpec?.allowsTransition == true ? p.Transition ? Ui.Tr("过渡") : Ui.Tr("固定值") :
                p.CanUseEnvelope || p.Command?.name == "JUDGELINEEXPAND" ? OptionName(p.CurrentForm) : Ui.Tr("参数选项");
            Tool(form + " ›", x == 16 ? 122 : 102, PropertyOptions);
            if (selected != null && app.page == 3)
            {
                if (p.Command?.category != AlphaCommandCategory.Media && app.automationByPoint.TryGetValue(selected.Position, out var run))
                {
                    Tool(run.IsPair ? Ui.Tr("折叠事件") : Ui.Tr("折叠曲线"), 344 - x, () => app.ToggleRun(run));
                    return;
                }
                bool state = p.CurrentForm == "True" && p.Fields[0].Options.Contains("False") ||
                    selected.Name == "FAKE" && (p.TargetValue == "1" || p.TargetValue.Equals("True", StringComparison.OrdinalIgnoreCase));
                bool values = p.ValueSpec?.kind is AlphaValueKind.Number or AlphaValueKind.Scale ||
                    selected.Name is "INNERBRIGHTNESS" or "OUTERBRIGHTNESS";
                if (state || values)
                {
                    Tool(state ? Ui.Tr("时长与自动化") : Ui.Tr("自动化"), 344 - x, () => app.EditAutomation(selected, p.Target));
                    return;
                }
            }
            int width = (338 - x) / 2;
            Tool(Ui.Tr("撤销"), width, () => PropertyHistory(false));
            Tool(Ui.Tr("重做"), 344 - x, () => PropertyHistory(true));
        }
    }
}
