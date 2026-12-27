using osu.Framework.Input.StateChanges;
using osuTK.Input;
using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    // 把鼠标和键盘事件送入当前窗口的框架输入队列，覆盖遮挡、点击穿透和按下/松开顺序。
    void EditingSmoke()
    {
        string root = Path.GetFullPath("MaiEditor.VisualTests/editing");
        Directory.CreateDirectory(root);
        string log = Path.Combine(root, "result.txt");
        File.WriteAllText(log, "");
        string song = Document.Set(Document.Empty, "inote_5", "\n(120){4},,1-5p8[4:2]*q4[4:2]/3h[4:2]/C2f,1,3,1,,,,,,E");
        StartDocument(new Document(Document.Set(song, "title", "Slide Workshop")), null, 1);
        cfg.Sfx = 0;
        string original = doc.Text;
        var input = GetContainingInputManager()!;
        // 只在这个窗口回归中暂停设备鼠标事件，避免外部指针在合成的按下和松开之间改变轨道。
        var mice = Host.AvailableInputHandlers.OfType<osu.Framework.Input.Handlers.Mouse.MouseHandler>()
            .Where(handler => handler.Enabled.Value).ToArray();
        foreach (var handler in mice)
            handler.Enabled.Value = false;
        void FinishAudit()
        {
            foreach (var handler in mice)
                handler.Enabled.Value = true;
            Exit();
        }
        // 隐藏的测试窗口没有系统指针进入事件。只为本进程的测试输入设定窗口内状态。
        var cursor = (osu.Framework.Bindables.Bindable<bool>)Host.Window!.CursorInWindow.GetBoundCopy();
        void Send(IInput change)
        {
            cursor.Value = true;
            change.Apply(input.CurrentState, input);
        }
        void Move(Vector2 p) => Send(new MousePositionAbsoluteInput { Position = stage.ToScreenSpace(p) });
        void Press(MouseButton b, bool down) => Send(new MouseButtonInput(b, down));
        void Click(Vector2 p, MouseButton b = MouseButton.Left)
        {
            Move(p);
            Press(b, true);
            Press(b, false);
        }
        void KeyPress(Key key, bool ctrl = false, bool shift = false, bool alt = false)
        {
            if (ctrl) Send(new KeyboardKeyInput(Key.ControlLeft, true));
            if (shift) Send(new KeyboardKeyInput(Key.ShiftLeft, true));
            if (alt) Send(new KeyboardKeyInput(Key.AltLeft, true));
            Send(new KeyboardKeyInput(key, true));
            Send(new KeyboardKeyInput(key, false));
            if (alt) Send(new KeyboardKeyInput(Key.AltLeft, false));
            if (shift) Send(new KeyboardKeyInput(Key.ShiftLeft, false));
            if (ctrl) Send(new KeyboardKeyInput(Key.ControlLeft, false));
        }
        void DialogClick(float x, float y) => Click((stage.Size - dialogs.Peek().Card.Size) / 2 + new Vector2(x, y));
        void Check(bool ok, string label)
        {
            File.AppendAllText(log, (ok ? "OK " : "FAIL ") + label + Environment.NewLine);
            if (!ok)
                throw new InvalidOperationException($"{label}   {message}  mouse={mouse}  wanted={At(1500)}   focus={focus?.Raw}  targets={string.Join("/", pickGroup.Select(t => t.Label))}  page={page}  menu={menuTitle}  hover={string.Join(",", input.HoveredDrawables.Take(8).Select(x => x.GetType().Name))}  drag={drag}   hits={string.Join(",", timelineHits.Select(h => $"{h.Note.Raw}@{h.Note.Time}:{h.X},{h.Y}"))}");
        }
        Queue<(int Wait, Action? Step, string Shot)> steps = [];
        void Do(Action act, int wait = 100) => steps.Enqueue((wait, act, ""));
        void Shot(string name) => steps.Enqueue((360, null, name));
        void Next()
        {
            if (!steps.TryDequeue(out var action))
            {
                File.AppendAllText(log, "PASS");
                FinishAudit();
                return;
            }
            Scheduler.AddDelayed(async () =>
            {
                try
                {
                    action.Step?.Invoke();
                    if (action.Shot != "")
                    {
                        using var shot = await Host.TakeScreenshotAsync();
                        await shot.SaveAsPngAsync(Path.Combine(root, action.Shot + ".png"));
                    }
                    Scheduler.Add(Next);
                }
                catch (Exception ex)
                {
                    Environment.ExitCode = 1;
                    File.AppendAllText(log, ex.ToString());
                    Scheduler.Add(FinishAudit);
                }
            }, action.Wait);
        }

        Vector2 At(double time, int lane = 1) => new(Tx(time), NoteTracks.Centre(lane));
        Vector2 Row(string name)
        {
            int i = menuItems.FindIndex(item => item.Title.Contains(name, StringComparison.Ordinal));
            if (i < 0 || popup == null)
                throw new InvalidOperationException("找不到菜单项 " + name);
            return popup.Position + new Vector2(67, menuTop + menuRow * (i - menuOffset + .5f));
        }
        void Undo() => KeyPress(Key.Z, true);
        Do(() => Seek(1500), 400);
        Shot("begin");
        Do(() =>
        {
            foreach (int index in new[] { 4, 5 })
            {
                using var icon = NoteToolIcon(index);
                var pieces = ((Container)icon).Children.OfType<Sprite>().ToArray();
                var centre = pieces.Single(p => p.Position == Vector2.Zero);
                var petals = pieces.Where(p => p != centre).ToArray();
                Check(centre.Texture == Skin("touch_point") && petals.Length == 4 &&
                    petals.Select(p => p.Position).Distinct().Count() == 4 &&
                    Enumerable.Range(0, 4).All(i => petals[i].Texture == Skin(index == 4 ? "touch" : "touchhold_" + i)
                        && petals[i].Rotation == 180 + i * 90 + (index == 5 ? 45 : 0)),
                    index == 4 ? "Touch 四向扇片和中心点" : "Touch Hold 四色扇片和中心点");
            }
        });
        Do(() =>
        {
            Click(At(1500));
            Check(focus?.Raw == "1" && pickGroup.Count == 3, "Tap 与双分支起滑点重叠");
            Click(At(1500));
            Check(picked is { Mode: "slide-start", Branch: 0 }, "轮选第一分支");
            Click(At(1500));
            Check(picked is { Mode: "slide-start", Branch: 1 }, "轮选第二分支");
            Click(At(1500));
            Check(focus?.Raw == "1", "轮选回到 Tap");
            Press(MouseButton.Left, true);
            Move(At(1625));
            Check(drag == "move" && dragGhosts.Count == 1 && dragGhosts[0].Raw == "1", "选中后直接拖动 Tap");
            Press(MouseButton.Left, false);
            Check(chart.Notes.Any(n => n.Time == 1625 && n.Raw == "1"), "放置在吸附格");
            Undo();
            Check(doc.Text == original, "拖动单步撤销");
            Seek(1500);
        }, 350);
        Do(() =>
        {
            Send(new KeyboardKeyInput(Key.AltLeft, true));
            Click(At(1500));
            Send(new KeyboardKeyInput(Key.AltLeft, false));
            Check(picked is { Mode: "slide-start" }, "Alt 优先控制点");
            Move(At(2000, 3));
        }, 180);
        Do(() => Move(At(1500)));
        Shot("overlap");
        Do(() =>
        {
            Move(Row("Tap"));
            Press(MouseButton.Left, true);
            Check(drag == "move" && grabbed?.Raw == "1", "列表行可直接按住");
        });
        Do(() =>
        {
            Move(down + new Vector2((float)(125 / dragScale), 0));
            Check(dragGhosts.Count == 1 && dragGhosts[0].Time == 1625, "列表拖动相对行起点计算");
            Press(MouseButton.Left, false);
            Check(!ObjectDrag && chart.Notes.Any(n => n.Raw == "1" && n.Time == 1625), "跨帧松开列表拖动");
            Undo();
            Seek(1500);
        });
        Do(() => Move(At(1500)), 210);
        Do(() =>
        {
            Check(chooser && menuItems.Count == 3, "悬停展开三项");
            Click(Row("Tap"));
            Check(!ObjectDrag && focus?.Raw == "1" && doc.Text == original, "点选列表无穿透");
            Click(At(1500), MouseButton.Right);
        }, 440);
        Shot("menu");
        Do(() =>
        {
            Check(popup != null && !chooser && menuItems.Any(i => i.Title.Contains("重叠")), "同位右键选择器");
            Move(Row("左右翻转"));
        });
        Do(() =>
        {
            Check(dragGhosts.Any(n => n.Raw == "8") && doc.Text == original, "悬停变换只预览");
            Click(Row("左右翻转"));
            Check(focus?.Raw == "8" && popup == null, "菜单操作与重选");
            Undo();
            Seek(1000);
        });
        Do(() =>
        {
            // 同头轨迹已分行，轨道中线可能落在两条轨迹之间。
            var firstBranch = timelineHits.Single(h => h.Note.Time == 1000 && Edits.BranchIndex(h.Note) == 0);
            var point = new Vector2(firstBranch.X, firstBranch.Y);
            Click(point);
            Click(point);
            Check(session is { Branch: 0 }, "双击第一条轨迹进入对应的 Slide 分支");
        }, 350);
        Shot("slide");
        Do(() =>
        {
            KeyPress(Key.B, alt: true);
            Check(session!.Path.Break && !session.Current.Slides[1].Break && !session.Current.Flags.Contains('b'), "Alt+B 只切换当前滑轨");
            KeyPress(Key.B);
            Check(session.Path.Break && session.Current.Flags.Contains('b'), "B 独立切换星头");
            Undo();
            Undo();
            Check(!session.Changed, "修饰符撤销保留原写法");
            var end = nodeHits.First(h => h.Node.Kind == NodeKind.End && h.Node.Part == 0);
            Move(end.Position);
            Press(MouseButton.Left, true);
            Move(KeyAt(4));
            Press(MouseButton.Left, false);
            Check(session.Section.To == 4 && session.Path.Parts[1].From == 4, "拖动接点同时修改相邻段");
            Undo();
        });
        Do(() =>
        {
            Check(session!.Path.Parts.Count == 2 && session.Current.Slides.Count == 2, "原分支加载");
            Click(new(W - 225, 365 + extraY / 2), MouseButton.Right);
            Check(popup != null && session.Part == 1, "右键选中第二段");
        });
        Shot("segment");
        Do(() => Click(Row("拆分")));
        Do(() =>
        {
            Check(splitting, "进入拆分模式");
            Click(KeyAt(3));
            Check(!splitting && session!.Path.Parts.Count == 3 && session.Path.Duration == 1000, "点击外圈拆分不改变总时长");
            Undo();
            Check(session!.Path.Parts.Count == 2 && doc.Text == original, "草稿局部撤销");
        });
        Do(() => Click(plusPoint));
        Shot("append");
        Do(() =>
        {
            Check(pending.Active && pending.Last == 8, "加号续画");
            Click(KeyAt(4, "A"));
            KeyPress(Key.Enter);
            Check(!pending.Active && session!.Path.Parts.Count == 3, "触摸区追加");
            KeyPress(Key.B, shift: true);
            Click(KeyAt(5, "A"));
            KeyPress(Key.Enter);
            Check(session!.Current.Slides.Count == 3 && doc.Text == original, "新分支保留在草稿内");
            KeyPress(Key.Enter);
            Check(session == null && focus?.Slides.Count == 3, "确认整个草稿");
            Undo();
            Check(doc.Text == original, "整次 Slide 修改一步撤销");
        });
        Do(() =>
        {
            var n = chart.Notes.First(n => n.Slides.Count > 0);
            StartSlideEdit(n);
            session!.SetUnified(false);
            session.SetDuration(.5);
            KeyPress(Key.Escape);
            Check(doc.Text == original && session == null, "Esc 完整丢弃");
            KeyPress(Key.D, true);
            Check(chart.Notes.Count == 6 && chart.Notes[0].Slides.Count == 4 &&
                selected.SetEquals(Edits.VisualNotes(chart.Notes[0]).Skip(2)), "Duplicate selects only the two appended paths");
            KeyPress(Key.Delete);
            Check(doc.Text == original && selected.Count == 0, "删除副本恢复原图");
            KeyPress(Key.A, true);
            KeyPress(Key.B, alt: true);
            Check(selected.SelectMany(n => n.Slides).All(s => s.Break) && selected.All(n => !n.Flags.Contains('b')), "多选滑轨 Break 不影响星头或普通物件");
            Undo();
            Check(doc.Text == original, "批量轨迹修改一步撤销");
            KeyPress(Key.A, true);
            KeyPress(Key.X, true);
            Check(copied.Count == 7 && chart.Notes.Count == 0, "Cut all seven visual notes");
            Seek(1000);
            KeyPress(Key.V, true);
            Check(selected.Count == 7 && chart.Notes.Count == 6 && selected.Max(n => n.Time) == 2500, "Paste preserves visual selection and timing");
            Undo();
            Undo();
            Check(doc.Text == original, "剪切粘贴各一步撤销");
            Seek(1500);
        });
        Do(() => Click(At(1500), MouseButton.Right), 310);
        Do(() => Click(Row("转换类型")));
        Do(() => Click(Row("Slide")));
        Do(() =>
        {
            Check(converting?.Raw == "1" && pending.Last == 1 && doc.Text == original, "转换为 Slide 仅创建草稿");
            KeyPress(Key.B);
            KeyPress(Key.M, alt: true);
            Click(KeyAt(5, "A"));
            KeyPress(Key.Enter);
            Check(chart.Notes.Count == 6 && focus is { Slides.Count: 1, Time: 1500 }, "Slide 直接替换原物件");
            Check(focus!.Flags == "b" && focus.Slides[0].Mine && !focus.Slides[0].Break, "转换中分别设置星头和滑轨");
            Check(ModifiersForPlacement.Head == "" && ModifiersForPlacement.Path == "", "转换不影响后续放置修饰符");
            Undo();
            Check(doc.Text == original, "物件转换一步撤销");
            KeyPress(Key.A, true);
            KeyPress(Key.B);
            Check(selected.SetEquals(VisualNotes(chart.Notes)) && selected.All(n => n.Flags.Contains('b')), "Break keeps every visual note selected");
            KeyPress(Key.B);
            Check(selected.All(n => !n.Flags.Contains('b')), "多选 Break 统一关闭");
            KeyPress(Key.F);
            Check(selected.Where(n => !n.Touch).All(n => !n.Flags.Contains('f')) && selected.Any(n => n.Touch && !n.Flags.Contains('f')), "烟花只处理 Touch");
            messageUntil = 0;
            KeyPress(Key.K, true);
            Check(modal, "打开自定义按键");
        }, 230);
        Do(() =>
        {
            DialogClick(598, 163); // 筛选物件修饰命令。
        }, 300);
        Shot("keys");
        Do(() =>
        {
            var d = dialogs.Peek();
            DialogClick(512, 219);
            KeyPress(Key.X);
            Check(d.Status.Text.ToString().Contains("EX"), "录入冲突提示");
            KeyPress(Key.B, true, true);
            DialogClick(718, 718);
        });
        Do(() =>
        {
            Check(!modal && MatchKey("Ctrl+Shift+B") == Cmd.Break && MatchKey("B") == null, "保存后重新绑定");
            var roundtrip = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(cfg))!;
            Check(roundtrip.Shortcuts["Break"] == "Ctrl+Shift+B", "设置序列化");
            KeyPress(Key.B);
            Check(!selected.Any(n => n.Flags.Contains('b')), "旧按键失效");
            KeyPress(Key.B, true, true);
            Check(selected.All(n => n.Flags.Contains('b')), "新按键生效");
            Undo();
            Undo();
            Check(doc.Text == original, "改键不占用谱面撤销历史");
            KeyPress(Key.Escape);
            Move(At(1500));
            Click(At(1500, 7), MouseButton.Right);
            Check(menuItems.Any(i => i.Title.Contains("在此处放置")), "空白菜单");
            KeyPress(Key.Escape);
            Check(popup == null, "Esc 关闭菜单");
            KeyPress(Key.K, true);
        }, 260);
        Do(() => ((DialogField)dialogs.Peek().InitialFocus!).Text = "Break", 270);
        Do(() =>
        {
            DialogClick(512, 219);
            KeyPress(Key.Escape);
            Check(modal, "Esc 取消按键录入而不退出配置");
            DialogClick(695, 219);
            DialogClick(574, 718);
            Check(!modal && MatchKey("Ctrl+Shift+B") == Cmd.Break, "取消关闭不写入草稿按键");
            KeyPress(Key.K, true);
        }, 260);
        Do(() => ((DialogField)dialogs.Peek().InitialFocus!).Text = "Break", 270);
        Do(() =>
        {
            DialogClick(695, 219);
            DialogClick(714, 645);
            DialogClick(718, 718);
            Check(!modal && MatchKey("Ctrl+Shift+B") == null && MatchKey("B") == null && cfg.InvertWheel, "解除快捷键并反转滚轮");
            KeyPress(Key.K, true);
        }, 270);
        Do(() => ((DialogField)dialogs.Peek().InitialFocus!).Text = "Break", 270);
        Do(() =>
        {
            DialogClick(751, 219);
            DialogClick(718, 718);
            Check(MatchKey("B") == Cmd.Break && cfg.InvertWheel, "单独恢复默认不改其他选项");
            KeyPress(Key.K, true);
        }, 270);
        Do(() =>
        {
            DialogClick(134, 642);
            Check(dialogs.Count == 2, "恢复全部默认需要确认");
        }, 220);
        Shot("reset-bindings");
        Do(() => KeyPress(Key.Escape), 220);
        Do(() =>
        {
            Check(dialogs.Count == 1 && cfg.InvertWheel, $"取消重置保留按键草稿，对话框 {dialogs.Count} 反向 {cfg.InvertWheel}");
        }, 240);
        Do(() => DialogClick(134, 642), 240);
        Do(() => DialogClick(633, 217), 240);
        Do(() =>
        {
            Check(dialogs.Count == 1 && cfg.InvertWheel, "确认重置后仍需保存");
            DialogClick(718, 718);
            Check(cfg.Shortcuts.Count == 0 && !cfg.InvertWheel && cfg.HoverDelay == 300, "全部恢复默认");
            Check(commands.Select((b, i) => (int)b.Id == i && (b.Default == "" || MatchKey(b.Default) == b.Id)).All(ok => ok), "所有默认命令与按键唯一对应");
            KeyPress(Key.Number2);
            KeyPress(Key.B);
            Check(tool == 1 && HeadFlagsFor(tool) == "b", "放置前切换 Break");
            KeyPress(Key.X);
            Click(KeyAt(6));
            Check(focus is { Raw: "6bx" }, "新物件继承 Break 和 EX");
            Undo();
            KeyPress(Key.Escape);
            KeyPress(Key.F);
            KeyPress(Key.S);
            Click(At(1500, 7), MouseButton.Right);
        }, 270);
        Do(() => Click(Row("在此处放置")));
        Do(() =>
        {
            Click(Row("Touch Hold"));
            Check(focus is { Touch: true, IsHold: true, Lane: 7, Flags: "bxfh" }, "右键放置保留可用修饰符并过滤星头");
            Undo();
            KeyPress(Key.Number4);
            KeyPress(Key.B, alt: true);
            Click(KeyAt(1, "A"));
            KeyPress(Key.M, alt: true);
            KeyPress(Key.H, shift: true);
            KeyPress(Key.H);
            messageUntil = 0;
        });
        Shot("modifiers");
        Do(() =>
        {
            Click(KeyAt(5, "A"));
            KeyPress(Key.Enter);
            KeyPress(Key.KeypadEnter);
            Check(!pending.Active && touchRoute == null && priorRoutes.Count == 0, "回车提交后清空草稿，重复确认无效");
            var drawn = chart.Notes.Single(n => n.Slides.Count == 1);
            Check(drawn.Flags == "bx$" && drawn.Slides[0].Break && drawn.Slides[0].Mine, "新滑轨分别继承起点与绘制期间设置的修饰符");
            Undo();
            KeyPress(Key.Escape);
            Check(doc.Text == original, "修饰符与放置共用一步撤销");
            StartNewSlide(2, 2000);
            Click(KeyAt(6, "A"));
            Click(centre, MouseButton.Right);
            KeyPress(Key.Enter);
            Check(!pending.Active && chart.Notes.Count(n => n.Slides.Count == 1) == 1, "右键后再次回车只放置一次");
            Undo();
            Check(doc.Text == original, "右键放置可一步撤销");
            KeyPress(Key.Escape);
            Seek(1000);
        });
        Do(() =>
        {
            var n = chart.Notes.First(n => n.Slides.Count > 0);
            StartSlideEdit(n);
            session!.ReplaceRaw("1-5-8[4:2]");
            KeyPress(Key.Delete);
            Check(connection != null && session.Current.Raw == "1-5-8[4:2]", "非法连接保持原草稿");
        }, 240);
        Shot("repair");
        Do(() =>
        {
            Click(new(W - 190, 310 + extraY / 2));
            Check(connection == null && session!.Current.Raw == "1^8[4:2]", "确认采用合法连接");
            KeyPress(Key.Escape);
            Check(doc.Text == original, "取消编辑后原文完整");
        });
        void HoldHead(double time, int lane)
        {
            Move(At(time, lane));
            Press(MouseButton.Left, true);
            Check(drag == "move" && grabbed?.Time == time, "按住目标物件头");
        }
        Do(() =>
        {
            cfg.HoverDelay = 0;
            KeyPress(Key.Escape);
            messageUntil = 0;
            Seek(1500);
        });
        Do(() => HoldHead(1500, 1), 300);
        Do(() =>
        {
            Check(drag == "track" && dropLane == 1 && dragGhosts.Count == 0, "静止长按进入换轨");
            Move(At(1810, 6));
            Check(dragGhosts is [{ Time: 1500, Raw: "6" }] && doc.Text == original, "重叠 Tap 预览换轨不改时间或原文");
        }, 420);
        Shot("track-drag");
        Do(() =>
        {
            Press(MouseButton.Left, false);
            Check(focus is { Raw: "6", Time: 1500 } && chart.Notes[0].Raw == "1-5p8[4:2]*q4[4:2]", "重叠拖动不改底下的 Slide");
            Undo();
            Check(doc.Text == original, "换轨一步撤销");
            Seek(1000);
        });
        Do(() =>
        {
            KeyPress(Key.A, true);
            HoldHead(1000, 3);
        }, 280);
        Do(() =>
        {
            Move(At(1125, 8));
            Check(dragGhosts.Count == 6 && dragGhosts.All(g => g.Zone != "C") &&
                  dragGhosts.Any(g => g.Raw == "6-2p5[4:2]") && dragGhosts.Any(g => g.Raw == "6q1[4:2]") && dragGhosts.Any(g => g.Raw == "8h[4:2]"),
                "多选以抓取的 Hold 为准，分支旋转且 C 留在圆心");
            Press(MouseButton.Left, false);
            Check(selected.Count == 7 && selected.Any(n => n.Raw == "C2f") && chart.Notes.Any(n => n.Raw == "6-2p5[4:2]*q1[4:2]") &&
                  selected.Any(n => n is { Time: 1000, Raw: "8h[4:2]", End: 2000 }), "多选换轨保留时值和选区");
            Undo();
            Check(doc.Text == original, "成组换轨整组撤销");
            Seek(1000);
        }, 420);
        Do(() => HoldHead(1000, 8));
        Do(() =>
        {
            Move(At(1000, 5));
            Press(MouseButton.Left, false);
            Check(doc.Text == original && focus?.Raw == "C2f", "圆心触摸不转换区域");
            HoldHead(1000, 3);
        }, 420);
        Do(() =>
        {
            Move(At(1000, 7));
            Check(dragGhosts is [{ Raw: "7h[4:2]" }], "Hold 换轨虚影");
            Move(new(Tx(1000), NoteTracks.Bottom + 8));
            Check(dropLane == 0 && dragGhosts.Count == 0, "越界清空预览");
            Press(MouseButton.Left, false);
            Check(doc.Text == original, "越界松手取消");
            HoldHead(1500, 1);
        }, 420);
        Do(() =>
        {
            Move(At(1500, 5));
            KeyPress(Key.Escape);
            Press(MouseButton.Left, false);
            Check(doc.Text == original && !ObjectDrag && dragGhosts.Count == 0, "Esc 取消换轨");
            HoldHead(1000, 3);
            Move(At(1125, 3));
        }, 420);
        Do(() =>
        {
            Move(At(1125, 7));
            Check(drag == "move" && dragGhosts is [{ Raw: "3h[4:2]", Time: 1125 }], "先横拖再停顿仍然只调时间");
            Click(mouse, MouseButton.Right);
            Press(MouseButton.Left, false);
            Check(doc.Text == original, "取消横拖");
            Move(At(2000, 3));
            Press(MouseButton.Left, true);
        }, 420);
        Do(() =>
        {
            Move(At(2125, 6));
            Check(drag == "tail" && dragGhosts is [{ Lane: 3, End: 2125 }], "长按 Hold 尾点仍然只调时长");
            Click(mouse, MouseButton.Right);
            Press(MouseButton.Left, false);
            Check(doc.Text == original, "手柄测试不写盘");
            KeyPress(Key.Escape);
            Seek(1500);
        }, 420);
        Do(() =>
        {
            Click(At(1500));
            HoldHead(1500, 1);
            Move(At(1500, 4));
            Press(MouseButton.Left, false);
            Check(focus?.Raw == "1" && doc.Text == original, "短暂纵向滑动不轮选或换轨");
            cfg.HoverDelay = 150;
            Move(At(1500, 1));
        }, 250);
        Do(() =>
        {
            Check(chooser && menuItems.Count == 3, "再次展开重叠候选");
            Move(Row("Tap"));
            Press(MouseButton.Left, true);
            Check(grabbed?.Raw == "1" && drag == "move", "从列表按住重叠 Tap");
        }, 420);
        Do(() =>
        {
            Move(At(1800, 7));
            Check(drag == "track" && dragGhosts is [{ Raw: "7", Time: 1500 }], "候选列表长按也能锁时换轨");
            Move(At(1800, 1));
            Press(MouseButton.Left, false);
            Check(doc.Text == original && focus?.Raw == "1", "移回原轨不写入");
            cfg.HoverDelay = 0;
            var touch = Document.Set(Document.Empty, "inote_5", "\n(120){4},,E8f/B2h[4:2]/4bx,3,E");
            StartDocument(new Document(touch), null, 1);
            original = doc.Text;
            Seek(1000);
        }, 420);
        Do(() => HoldHead(1000, 8), 280);
        Do(() =>
        {
            Check(drag == "track" && grabbed?.Raw == "E8f", "Touch 长按锁定");
            Move(At(1125, 1));
            Check(dropLane == 1 && dragGhosts is [{ Raw: "E1f", Time: 1000 }], "Touch 首轨虚影保持时刻与烟花");
            Press(MouseButton.Left, false);
            Check(focus is { Raw: "E1f", Time: 1000 }, "Touch 跨越八轨边界保留区域与烟花");
            Undo();
            Check(doc.Text == original, "Touch 换轨撤销");
        }, 420);
        Do(() =>
        {
            KeyPress(Key.A, true);
            HoldHead(1000, 2);
        }, 200);
        Do(() =>
        {
            Move(At(800, 7));
            Check(dragGhosts.Any(n => n is { Raw: "B7h[4:2]", Time: 1000, End: 2000 }) &&
                  dragGhosts.Any(n => n is { Raw: "1bx", Time: 1000 }) &&
                  dragGhosts.Any(n => n is { Raw: "8", Time: 1500 }), "Touch Hold、修饰符与跨拍选区虚影");
            Press(MouseButton.Left, false);
            Check(selected.Count == 4 && selected.Any(n => n.Raw == "E5f") && selected.Any(n => n.Raw == "B7h[4:2]"),
                "Touch Hold 为基准成组换轨");
            Undo();
            Check(doc.Text == original && !ObjectDrag, "混合换轨撤销");
        }, 420);
        Next();
    }
}
