# Windows 0.11.0 编辑增强

- [√] 统一时间轴重叠候选、重复点击、悬停展开和拖动判定
- [√] 右键菜单、选择范围、剪贴板、物件属性与空白区域操作
- [√] 旋转、双轴翻转、形状变换和虚影预览
- [√] Slide 编辑会话、节点操作、分段与分支管理器
- [√] 追加、插入、拆分、删除、反向、计时模式与单步事务
- [√] 可自定义的编辑与播放快捷键、冲突检测、持久化与菜单同步
- [√] Windows 交互、实谱、语法、安全检查和双架构打包
- [√] 更新知识库、归档、版本与 Git 交付

## 验证记录

- Windows Release 构建成功。默认回归通过 123249 项断言，带《系ぎて》的回归通过 135968 项断言，五个难度均无解析错误。曲包仅用于本地验证。
- 编辑窗口通过 70 项交互检查，包括重叠选择、跨帧拖动、右键放置、转换、分段与分支、临时修饰符、改键冲突、恢复默认与独立撤销。另覆盖起始页、更新日志、边界、触摸区、星头、滑轨、Timing 与 Offset。
- Windows x64 使用解压后的程序复核。ARM64 交叉发布并检查原生文件架构，未在 ARM64 设备启动。Android 本次暂缓。
- 保留原有的 SixLabors.ImageSharp 3.1.12。NuGet 对该版本报告六项安全公告。试用 3.2.1 时构建要求提供许可证，本次未变更依赖或关闭审计。

## 变更文件

- [`.github/workflows/build.yml`](../../../../.github/workflows/build.yml)
- [`Directory.Build.props`](../../../../Directory.Build.props)
- [`MaiEditor.Desktop/MaiEditor.Desktop.csproj`](../../../../MaiEditor.Desktop/MaiEditor.Desktop.csproj)
- [`MaiEditor.Game/BrushDrawing.cs`](../../../../MaiEditor.Game/BrushDrawing.cs)
- [`MaiEditor.Game/Controls.cs`](../../../../MaiEditor.Game/Controls.cs)
- [`MaiEditor.Game/Dialogs.cs`](../../../../MaiEditor.Game/Dialogs.cs)
- [`MaiEditor.Game/Disc.cs`](../../../../MaiEditor.Game/Disc.cs)
- [`MaiEditor.Game/DragPreview.cs`](../../../../MaiEditor.Game/DragPreview.cs)
- [`MaiEditor.Game/EditingSmoke.cs`](../../../../MaiEditor.Game/EditingSmoke.cs)
- [`MaiEditor.Game/EditorContextMenu.cs`](../../../../MaiEditor.Game/EditorContextMenu.cs)
- [`MaiEditor.Game/EditorPopup.cs`](../../../../MaiEditor.Game/EditorPopup.cs)
- [`MaiEditor.Game/EditorShell.cs`](../../../../MaiEditor.Game/EditorShell.cs)
- [`MaiEditor.Game/OsuInterface.cs`](../../../../MaiEditor.Game/OsuInterface.cs)
- [`MaiEditor.Game/Panels.cs`](../../../../MaiEditor.Game/Panels.cs)
- [`MaiEditor.Game/SensorOverlay.cs`](../../../../MaiEditor.Game/SensorOverlay.cs)
- [`MaiEditor.Game/ShortcutDialog.cs`](../../../../MaiEditor.Game/ShortcutDialog.cs)
- [`MaiEditor.Game/Shortcuts.cs`](../../../../MaiEditor.Game/Shortcuts.cs)
- [`MaiEditor.Game/SlideDrawing.cs`](../../../../MaiEditor.Game/SlideDrawing.cs)
- [`MaiEditor.Game/SlideEditing.cs`](../../../../MaiEditor.Game/SlideEditing.cs)
- [`MaiEditor.Game/SlideNodes.cs`](../../../../MaiEditor.Game/SlideNodes.cs)
- [`MaiEditor.Game/SlideWorkspace.cs`](../../../../MaiEditor.Game/SlideWorkspace.cs)
- [`MaiEditor.Game/Studio.cs`](../../../../MaiEditor.Game/Studio.cs)
- [`MaiEditor.Game/TimelineIcons.cs`](../../../../MaiEditor.Game/TimelineIcons.cs)
- [`MaiEditor.Game/TimelinePicking.cs`](../../../../MaiEditor.Game/TimelinePicking.cs)
- [`MaiEditor.Game/TouchDrawing.cs`](../../../../MaiEditor.Game/TouchDrawing.cs)
- [`MaiEditor.Game/Welcome.cs`](../../../../MaiEditor.Game/Welcome.cs)
- [`MaiEditor.Simai/Edits.cs`](../../../../MaiEditor.Simai/Edits.cs)
- [`MaiEditor.Simai/NoteOperations.cs`](../../../../MaiEditor.Simai/NoteOperations.cs)
- [`MaiEditor.Simai/SlideEditor.cs`](../../../../MaiEditor.Simai/SlideEditor.cs)
- [`MaiEditor.Tests/EditingTests.cs`](../../../../MaiEditor.Tests/EditingTests.cs)
- [`MaiEditor.Tests/Program.cs`](../../../../MaiEditor.Tests/Program.cs)
- [`README.md`](../../../../README.md)
- [`helloagents/CHANGELOG.md`](../../../../helloagents/CHANGELOG.md)
- [`helloagents/history/2026-12/202612182302_editing/how.md`](../../../../helloagents/history/2026-12/202612182302_editing/how.md)
- [`helloagents/history/2026-12/202612182302_editing/task.md`](../../../../helloagents/history/2026-12/202612182302_editing/task.md)
- [`helloagents/history/2026-12/202612182302_editing/why.md`](../../../../helloagents/history/2026-12/202612182302_editing/why.md)
- [`helloagents/history/index.md`](../../../../helloagents/history/index.md)
- [`helloagents/project.md`](../../../../helloagents/project.md)
- [`helloagents/wiki/MaiEditor-功能介绍.md`](../../../../helloagents/wiki/MaiEditor-功能介绍.md)
- [`helloagents/wiki/images/note-shortcuts.png`](../../../../helloagents/wiki/images/note-shortcuts.png)
- [`helloagents/wiki/images/slide-editor.png`](../../../../helloagents/wiki/images/slide-editor.png)
- [`helloagents/wiki/modules/editor.md`](../../../../helloagents/wiki/modules/editor.md)
