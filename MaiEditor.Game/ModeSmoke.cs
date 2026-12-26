#if !ANDROID && !WEB
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void ModeSmoke()
    {
        SetMaster(0);
        var w = new WindowChecks(this, "editor-modes");
        w.Do(() => w.Check(Window.Title == "MaiEditor", "桌面窗口标题只显示 MaiEditor"));
        ShowHome(false, false);
        ShowFirstRun();
        w.Until("新用户选择编辑方式", () => modal && dialogs.Peek().IsLoaded && dialogs.Peek().Alpha > .95f && cfg.EditorMode == 0);
        w.Do(() => w.Press(Key.Escape));
        w.Until("需完成首次模式选择", () => modal && cfg.EditorMode == 0 && dialogs.Peek().Status.Text.ToString().Contains("请选择"));
        w.Shot("01-wizard");
        w.Do(() => w.InDialog(694, 455));
        w.Shot("02-simai");
        w.Do(() => w.InDialog(100, 556));
        w.Do(() => w.InDialog(207, 454), 350);
        w.Shot("03-vm");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => w.InDialog(700, 460), 350);
        w.Do(() => w.InDialog(655, 444), 350);
        w.Do(() => w.InDialog(819, 561), 350);
        w.Until("向导选用 Simai 并关闭自动下载", () => !modal && cfg.EditorMode == 2 && !cfg.AutoUpdate);
        string text = "&title=Simai\n&lv_5=13\n&inote_5=\n(120){8}\n1,2,3,4,\n5,6,7,8,\n1,2,3,4,\nE";
        CodeView View() => (CodeView)simaiPane!.InitialFocus!;
        string distant = "(120){2}1," + new string('\n', 41) + new string(' ', 140) + "2/6,E";
        w.Do(() => StartDocument(new Document(Document.Set(text, "inote_5", distant)), null, 1));
        w.Until("长行测试已进入分屏", () => simaiPane?.InitialFocus?.IsLoaded == true && track.IsLoaded && body == distant);
        w.Do(() =>
        {
            View().TestBuffer.Move(0);
            View().Reveal();
            rate.Value = .25;
            Seek(1000);
            Toggle();
        });
        w.Until("跨屏与长行跟随，保留文本光标", () => View().TestPlayheadVisible &&
            View().TestPlayhead == new SimaiHighlight(41, 140, 3) && View().TestBuffer.Caret == 0);
        w.Do(() => Seek(0));
        w.Until("回跳时同时恢复横纵视野", () => View().TestPlayheadVisible &&
            View().TestPlayhead == new SimaiHighlight(0, 8, 1));
        w.Do(Toggle);
        Vector2 Rail(float fraction) => View().ToSpaceOfOtherDrawable(View().TestRail(fraction), stage);
        w.Do(() =>
        {
            var view = View();
            view.TestBuffer.Move(8);
            view.TestBuffer.Move(10, true);
            view.Reveal();
            w.Click(Rail(.08f));
            w.Check(view.TestTop == 0, "靠边按住滑块时不跳行");
            w.Drag(Rail(.08f), Rail(1.02f) - new Vector2(35, 0));
        });
        w.Until("拖离滑块仍滚到最底，保留选区与正文", () => View().TestTop == View().TestLast &&
            View().TestBuffer.Selection == "1," && View().TestBuffer.Caret == 10 && body == distant && View().HasFocus);
        w.Do(() =>
        {
            w.Move(Rail(.92f));
            w.MouseState(MouseButton.Left, true);
            Seek(0);
            Toggle();
        });
        w.Do(() =>
        {
            w.Check(Playing && View().TestPlayhead == new SimaiHighlight(0, 8, 1) && View().TestTop == View().TestLast, "长按滑块时不被播放跟随拉回");
            w.Move(Rail(-.03f));
            w.MouseState(MouseButton.Left, false);
            Toggle();
            rate.Value = 1;
        }, 1650);
        w.Until("分屏拖回开头后输入选区不变", () => View().TestTop == 0 && View().TestBuffer.Selection == "1,");
        Vector2 Horizontal(float fraction) => View().ToSpaceOfOtherDrawable(View().TestHorizontal(fraction), stage);
        w.Do(() =>
        {
            w.Check(View().TestHorizontalVisible && scriptCaretTime == 1000, "长行显示横向滑块，选区活动端指向下一拍");
            w.Drag(Horizontal(.12f), Horizontal(1.02f) - new Vector2(0, 36));
        });
        w.Until("横向拖出轨道能抵达最右端，光标及选区不动", () =>
            View().TestLeft == View().TestLastColumn && View().TestLeft > 0 && View().TestBuffer.Selection == "1," &&
            scriptCaretTime == 1000 && View().HasFocus && body == distant);
        w.Shot("04-simai-scroll");
        w.Do(() => w.Drag(Horizontal(.91f), Horizontal(-.05f)));
        w.Until("横向拖回起点", () => View().TestLeft == 0 && View().TestBuffer.Selection == "1,");
        bool Plate(bool numbers) => cache.TryGetValue("plate/" + numbers, out var plate) &&
            pool.Take(used).Any(item => item.Texture == plate && item.Alpha > 0 && item.Position == centre);
        int KeyLabels() => Enumerable.Range(1, 8).Count(i => labels.Take(labelCount).Any(label =>
            label.Text.ToString() == i.ToString() && (label.Position - KeyAt(i, "", 1.09f)).Length < .1f));
        foreach (bool sensors in new[] { false, true })
        foreach (bool numbers in new[] { false, true })
        {
            w.Do(() => { cfg.Sensors = sensors; cfg.Numbers = numbers; });
            w.Until($"分屏触区 {sensors} 与编号 {numbers} 独立生效", () =>
                Plate(true) == (sensors && numbers) && Plate(false) == (sensors && !numbers) &&
                KeyLabels() == (numbers && !sensors ? 8 : 0));
        }
        w.Do(() => { StartDocument(new Document(text), null, 1); Seek(500); });
        w.Until("文本区在左，圆盘在右", () => simaiPane != null && page == simaiPage && centre.X > scriptWidth && PreviewIndicatorsVisible && !modal);
        w.Shot("04-split");
        w.Do(() =>
        {
            w.Check(!View().TestHorizontalVisible, "短行不显示横向滑块");
            w.Press(Key.Right);
            w.Press(Key.Right);
        });
        w.Until("键盘移动编辑标记，不跳转播放位置", () => scriptCaretTime == 750 && Math.Abs(Time - 500) < 1);
        w.Shot("04-simai-caret");
        w.Do(() =>
        {
            w.Check(cfg.FollowSimai, "Simai 正文点击定位默认开启");
            cfg.FollowSimai = false;
            w.Click(View().ToSpaceOfOtherDrawable(View().TestCell(3, 0), stage));
        });
        w.Until("关闭跟随后点击只更新紫线，播放时间不动", () => scriptCaretTime == 1000 && Math.Abs(Time - 500) < 1);
        w.Do(() => SetZoom(500));
        w.Until("右侧出现编辑位置标签", () => zoom == 500 && Tx(1000) > timelineW);
        w.Do(() => w.Move(new(timelineW - 26, 48)));
        w.Shot("04-caret-right");
        w.Do(() => w.Click(new(timelineW - 26, 48)));
        w.Until("点击右侧标签跳到当前格并恢复正文焦点", () =>
            Math.Abs(Time - 1000) < 1 && scriptCaretTime == 1000 && View().HasFocus && !Playing);
        w.Do(() =>
        {
            var view = View();
            view.TestBuffer.Move(view.TestBuffer.At(2, 0));
            view.TestBuffer.Move(view.TestBuffer.At(2, 1), true);
            view.Reveal();
            w.Move(new(trackGutter + 23, 48));
        });
        w.Until("左侧出现编辑位置标签", () => scriptCaretTime == 0 && Tx(0) < trackGutter && Time > 999);
        w.Shot("04-caret-left");
        w.Do(() => w.Click(new(trackGutter + 23, 48)));
        w.Until("点击左侧标签保留反向定位前的选区", () =>
            Math.Abs(Time) < 1 && View().TestBuffer.Selection == "1" && View().HasFocus && !Playing);
        w.Do(() => SetZoom(6000));
        w.Do(() =>
        {
            cfg.FollowSimai = true;
            w.Click(View().ToSpaceOfOtherDrawable(View().TestCell(2, 2), stage));
        });
        w.Until("开启跟随后点击定位时间轴", () => scriptCaretTime == 250 && Math.Abs(Time - 250) < 1);
        w.Do(() =>
        {
            var view = View();
            w.Click(view.ToSpaceOfOtherDrawable(view.TestCell(2, 0), stage));
            var buffer = view.TestBuffer;
            buffer.Move(buffer.Text.IndexOf("5,6", StringComparison.Ordinal));
            view.TestTyping("2/");
        });
        w.Until("输入后实时重建预览", () => body.Contains("2/5,6") && chart.Notes.Count == 13);
        w.Do(() => w.Check(scriptCaretTime == 1000, "输入后时间轴光标留在当前同押拍格"));
        w.Shot("05-text-change");
        w.Do(() => View().TestTyping("\n&inote_2=1,2,3,E"));
        w.Until("拦截整份谱面字段且不改其他难度", () => !doc.Text.Contains("inote_2") && View().TestBuffer.Text == body && simaiPane!.Status.Text.ToString().Contains("只能"));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("文本撤销", () => doc.Text == text);
        w.Do(() => w.Press(Key.Y, true));
        w.Until("文本重做", () => body.Contains("2/5,6"));
        int caret = 0;
        w.Do(() =>
        {
            cfg.FollowSimai = false;
            var buffer = View().TestBuffer;
            caret = buffer.Text.IndexOf("2/5", StringComparison.Ordinal);
            buffer.Move(caret + 2);
            buffer.Move(caret, true);
            View().Reveal();
            w.Move(new(scriptWidth + 30, NoteTracks.Bottom + 28));
            w.Press(Key.Enter, true);
        });
        w.Until("关闭跟随仍可从光标试听并标出同押", () => Playing && View().TestPlayheadVisible && View().TestPlayhead.Length == 3);
        w.Do(() => cfg.FollowSimai = true);
        w.Shot("05-playhead");
        w.Until("播放标记跟随下一格", () => Playing && View().TestPlayheadVisible && View().TestPlayhead.Length == 1);
        w.Do(() =>
        {
            var buffer = View().TestBuffer;
            w.Check(buffer.Caret == caret && buffer.Selection == "2/" && buffer.Text == body, "播放不移动光标和选区");
            w.Press(Key.Enter, true);
        });
        w.Until("再次按下暂停并清除标记", () => !Playing && !View().TestPlayheadVisible && View().TestPlayhead == default);
        w.Do(() => w.Press(Key.F5));
        w.Until("全屏预览收起正文", () => full && simaiPane == null && Playing);
        w.Do(() => w.Move(new(PreviewLeft + 50, PreviewY)));
        w.Until("移动鼠标唤醒控制条", () => PreviewOpacity == 1);
        w.Do(() => w.Click(new(PreviewLeft + 50, PreviewY)));
        w.Until("控制条暂停且保留全屏", () => full && !Playing);
        w.Do(() => w.Click(new(PreviewLeft + 600, PreviewY)));
        w.Until("播放速度联动", () => rate.Value == .75);
        w.Do(() => w.Drag(new(PreviewLeft + progressStart, PreviewY), new(PreviewLeft + progressStart + progressWidth / 2, PreviewY)));
        w.Until("全屏进度条拖动定位", () => !SeekingPreview && Math.Abs(Time / Duration - .5) < .005);
        w.Do(() => w.Check((PreviewY - barHalfHeight - centre.Y - R * 1.027f) * stage.Scale.X >= 24,
            "全屏控制条距判定圈至少 24 像素"));
        w.Shot("05-transport");
        w.Until("暂停静止两秒后收起全屏控制", () => PreviewOpacity == 0);
        w.Shot("05-immersive");
        w.Do(() => w.Click(new(PreviewLeft + 600, PreviewY)));
        w.Until("第一次轻点仅唤醒", () => full && rate.Value == .75 && PreviewOpacity == 1);
        w.Do(() => { rate.Value = 1; Seek(500); });
        w.Do(() => w.Press(Key.Escape));
        w.Until("退出预览恢复分屏和输入焦点", () => !full && simaiPane != null && View().HasFocus);
        w.Do(() => w.Press(Key.F6));
        w.Until("F6 切换保留正文", () => cfg.EditorMode == 1 && page == 1 && simaiPane == null && body.Contains("2/5,6"));
        w.Shot("06-visual");
        w.Do(() => { w.Press(Key.Tab); w.Press(Key.Tab); });
        w.Until("收起途中再次按 Tab 保留编排面板", () => !compact && leaving == null && hiddenFraction == 0 && toolsUI[0].X == 16);
        w.Do(() => w.Move(new(140, 20)));
        w.Shot("06-menu-hover");
        w.Do(() => w.Click(new(140, 20)));
        w.Do(() => w.Move(new(160, 58)));
        w.Shot("06-menu-open");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => w.Move(new(415, 510)));
        w.Until("收起文件菜单保留当前编辑", () => !modal && page == 1 && body.Contains("2/5,6"));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("可视化撤销文本操作", () => doc.Text == text && chart.Notes.Count == 12);
        w.Do(() => w.Click(new(modeLeft + 130, 19)));
        w.Until("顶部切换 Simai", () => page == simaiPage && simaiPane != null && cfg.EditorMode == 2);
        w.Until("切换后直接输入正文", () => View().HasFocus);
        w.Do(() =>
        {
            View().TestBuffer.Move(body.LastIndexOf('E'));
            View().TestTyping(new string(' ', 33000) + "3,");
        });
        w.Do(() => w.Press(Key.F2), 45);
        w.Until("大谱校验尚未结束时返回编排仍写入最新文本", () => cfg.EditorMode == 1 && page == 1 && body.Length > 33000 && chart.Notes.Count == 13);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("大谱切换只写一条撤销记录", () => doc.Text == text && chart.Notes.Count == 12);
        w.Do(() => w.Press(Key.F6));
        w.Until("可再次进入分屏", () => simaiPane != null && page == simaiPage);
        w.Do(() => w.Click(new(modeLeft + 35, 19)));
        w.Until("顶部返回 VM", () => page == 1 && simaiPane == null && cfg.EditorMode == 1);
        w.Do(() => w.Press(Key.F6));
        w.Until("切回分屏", () => simaiPane != null);
        w.Do(() => w.Click(TabCentre(2)));
        w.Until("分屏可切换对拍", () => page == 2 && simaiPane == null && hiddenFraction == 0);
        w.Do(() =>
        {
            w.Press(Key.F6);
            w.Press(Key.F6);
        });
        w.Until("对拍中快速两次 F6 保留分屏偏好", () => leaving == null && page == 2 && cfg.EditorMode == 2);
        w.Do(() => w.Click(TabCentre(1)));
        w.Until("返回编排保留分屏偏好", () => page == simaiPage && simaiPane != null);
        w.Do(() => w.Click(new(levelLeft + 70, 20)));
        w.Until("分屏全局难度菜单", () => popup != null && menuItems.Count == 7);
        w.Shot("06-difficulty");
        w.Do(() => w.Press(Key.Escape));
        w.Until("关闭难度菜单", () => popup == null && !modal);
        w.Do(() => w.Check(doc.Text == text, "关闭菜单不影响正文"));
        w.Do(() => w.Press(Key.F6));
        w.Until("返回编排且没有悬挂的输入", () => page == 1 && !EditingGesture && !doc.Dirty);
        w.Do(() => w.Click(TabCentre(0)));
        w.Until("项目页显示七难度字段", () => page == 0 && projectSlots.Count == 19);
        w.Do(() => w.Click(new(projectSlots[0].X + 40, projectSlots[0].Y + 18)));
        w.Until("曲名原位输入", () => !modal && projectField?.HasFocus == true && projectKey == "title");
        w.Do(() => { projectField!.Text = "改名测试"; w.Press(Key.Tab); });
        w.Until("Tab 提交曲名后进入曲师", () => title == "改名测试" && projectKey == "artist" && projectField?.HasFocus == true);
        w.Shot("06-inline");
        w.Do(() => { projectField!.Text = "放弃"; w.Press(Key.Escape); });
        w.Until("Esc 只取消当前字段", () => projectFocus < 0 && doc.Get("artist") == "" && title == "改名测试");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("内联输入只产生一次撤销", () => doc.Text == text && !doc.Dirty);
        w.Do(() => StartDocument(new Document(text.Replace("1,2,3,4,", "1h[4:2],1,2b,4,")), null, 1));
        w.Until("显示编排速览", () => page == 1 && !Playing && focus == null && measures?.Map == EditMap);
        w.Do(() => Seek(500));
        w.Shot("06-summary");
        w.Do(() => w.Click(new(W - 360 + 179, 465 + extraY / 2)));
        w.Until("速览只选中 Break", () => selected.Count == 2 && selected.All(n => n.Flags.Contains('b')));
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => w.Click(TabCentre(4)));
        w.Until("校验列出长按重叠", () => page == 4 && FindingCount == 2 && health != null);
        w.Shot("06-verify");
        w.Do(() => w.Click(new(W - 279, 245 + extraY / 2)));
        w.Until("无语法错误时不会混入提示", () => FindingCount == 0 && findingFilter == FindingKind.Errors);
        w.Do(() => w.Click(new(W - 175, 245 + extraY / 2)));
        w.Until("恢复当前难度检查提示", () => FindingCount == 2 && findingFilter == FindingKind.Warnings);
        w.Do(() => w.Click(new(W - 71, 245 + extraY / 2)));
        w.Until("无理只作警告，可正常保存", () => FindingCount == 2 && findingFilter == FindingKind.Muri &&
            VisibleWarnings.All(f => f.Kind == ChartWarning.Overlap) && chart.Errors.Count == 0 && ReadyToSave());
        w.Shot("06-muri");
        w.Do(() => w.Click(new(W - 78, 668 + extraY / 2)));
        w.Until("下一条定位并保持校验页面", () => page == 4 && findingIndex == 0 && Math.Abs(Time - 250) < 1);
        w.Do(() => w.Click(new(W - 78, 668 + extraY / 2)));
        w.Until("连续步进至第二条", () => page == 4 && findingIndex == 1 && Math.Abs(Time - 2250) < 1);
        w.Shot("06-step");
        w.Do(() => w.Click(new(W - 72, 310 + extraY / 2)));
        w.Until("直接定位分屏正文", () => page == simaiPage && simaiPane != null && repairOffset == null);
        w.Shot("06-source");
        w.Do(() => w.Press(Key.F6));
        w.Until("分屏返回校验保留选中", () => page == 4 && hiddenFraction == 0 && findingIndex == 0 && simaiPane == null);
        w.Do(() => w.Click(new(67 + (W - 570) * 1000f / (float)health!.Span, 330 + extraY / 2)));
        w.Until("曲线定位到第二秒的首个判定", () => Math.Abs(Time - 1000) < 1);
        w.Do(() => w.Click(new(W - 184, 323 + extraY / 2)));
        w.Until("无理关联按钮定位到被重叠的长按", () => page == 1 && selected.Count == 1 &&
            focus is { IsHold: true, Time: 0 } && Math.Abs(Time) < 1);
        w.Do(() => w.Click(TabCentre(4)));
        // 等右侧抽屉归位，再分别点时间和说明，防止动画中的时间按钮滑入说明的测试坐标。
        w.Until("返回校验后仍可定位原提示", () => page == 4 && hiddenFraction == 0 && FindingCount == 2);
        w.Do(() => w.Click(new(W - 318, 296 + extraY / 2)));
        w.Until("点击警告时间只定位试听", () => page == 4 && findingIndex == 0 && Math.Abs(Time - 250) < 1);
        w.Do(() => w.Click(new(W - 360, 323 + extraY / 2)));
        w.Until("提示跳回编排并高亮目标", () => page == 1 && selected.Count == 1 && focus?.Time == 250 && Math.Abs(Time - 250) < 1);
        w.Shot("06-located");
        w.Do(() => w.Press(Key.F5));
        w.Until("选中物件后可进入试玩", () => full && Playing);
        w.Do(() => w.Move(new(PreviewLeft + 716, PreviewY)));
        w.Until("退出按钮可见", () => PreviewOpacity == 1);
        w.Do(() => w.Click(new(PreviewLeft + 716, PreviewY)));
        w.Until("退出按钮保留选区", () => !full && page == 1 && focus?.Time == 250);
        w.Do(() => OpenSmokeExample(true));
        w.Until("载入 Orbit 界面测试谱", () => page == 3 && !Playing && !cfg.DesignStats &&
            Math.Abs(Time - 1120) < 1 && captionHits.Count == 2);
        w.Do(() =>
        {
            var caption = captionHits.MinBy(item => item.Min.Y);
            w.Click((caption.Min + caption.Max) / 2);
        });
        w.Until("同谱同帧的 STARLIGHT 字幕检查器", () => designShelf?.Raw.Contains("\"STARLIGHT\"") == true &&
            designShelf.FieldScroll == 0 && !doc.Dirty && Math.Abs(Time - 1120) < 1);
        w.Do(() => w.Move(new(5, 186)));
        w.Shot("06-orbit");
        w.Do(() => StartDocument(new Document(text), null, 1));
        w.Do(() => { ReturnHome(); updatePhase = UpdatePhase.Latest; });
        w.Shot("home-empty");
        Vector2 RecentArea(float x, float y) => new((W - HomeLayout.Width) / 2f + HomeLayout.PanelX + x,
            (H - HomeLayout.Height) / 2f + y);
        w.Do(() =>
        {
            // 冒烟进程仅在内存中使用虚拟路径，不读写实际历史。
            for (int i = 1; i <= ProjectHistory.Limit; i++)
                history.Visit(Path.Combine("练习 " + i, "maidata.txt"), "节奏练习 " + i, "MaiEditor", levels: 62);
            welcome!.RefreshList();
        });
        w.Until("最近项目从最新条目开始", () => welcome?.FirstVisible == 0 && history.Entries.Count == ProjectHistory.Limit);
        w.Shot("home-recent");
        w.Do(() => w.Wheel(RecentArea(220, 230), -1));
        w.Until("最近项目滚轮浏览", () => welcome?.FirstVisible == 1);
        w.Do(() => w.Press(Key.PageUp));
        w.Do(() => w.Drag(RecentArea(HomeLayout.Rail + 8, 118), RecentArea(HomeLayout.Rail - 30, 574)));
        w.Until("最近项目拖至底部", () => welcome?.FirstVisible == ProjectHistory.Limit - HomeLayout.Rows);
        w.Do(() => w.Click(RecentArea(HomeLayout.PanelWidth - 60, HomeLayout.ListTop + 43)));
        w.Until("删除后夹紧最近项目起始行", () => history.Entries.Count == ProjectHistory.Limit - 1 &&
            welcome?.FirstVisible == ProjectHistory.Limit - 1 - HomeLayout.Rows && !modal);
        w.Do(() => w.Click(new(W - 108, H - 32)));
        w.Until("起始页可查看 GitHub 更新", () => modal && updatePhase == UpdatePhase.Latest);
        w.Shot("07-current");
        w.Do(() =>
        {
            updateAsset = new(new Version(1, 2, 3), Updates.DesktopPlatform.Current(), 210_000_000, new string('A', 64));
            updatePhase = UpdatePhase.Downloading;
            downloaded = .48;
        });
        w.Shot("08-download");
        w.Do(() => w.InDialog(475, 386));
        w.Until("收起更新面板后保留下载状态", () => !modal && updatePhase == UpdatePhase.Downloading);
        w.Do(() =>
        {
            EnterEditor();
            updatePhase = UpdatePhase.Ready;
            OpenUpdates();
            w.Check(RestartBlocker() == null, "已保存的谱面可重启");
            doc.Change(text.Replace("2,3,4", "4,3,2"));
            w.Check(RestartBlocker()?.Contains("保存当前谱面") == true, "拦截尚未保存的谱面");
        });
        w.Shot("09-ready");
        w.Do(() => w.Press(Key.Escape));
        w.Until("稍后更新保留文档", () => !modal && doc.Dirty);
        w.Run();
    }
}
#endif
