# 任务
- [√] 嵌入并读取版本记录，验证版本与日期
- [√] 接入起始页和编辑器，完成列表、详情、导航和动效
- [√] 验证桌面交互、实谱、升级包与文档
- [√] 生成 x64 和 ARM64 两种完整免安装包并独立解压校验

## 验收

单元测试与《系ぎて》回归通过 6726 项断言。x64 增量目录通过更新日志、星型、Offset、Slide、视频和实谱六组桌面测试。完整包各含 116 个贴图和 15 个音效，解压后比对 x64 的 514 个发布文件与 ARM64 的 511 个发布文件。x64 完整包独立启动，起始页与日志测试均通过。ARM64 未在真机运行。用户取消 IPA 构建。

## 变更清单

- Directory.Build.props
- MaiEditor.Core/MaiEditor.Core.csproj
- MaiEditor.Core/ReleaseNotes.cs
- MaiEditor.Game/ChangelogView.cs
- MaiEditor.Game/ChangelogSmoke.cs
- MaiEditor.Game/Welcome.cs
- MaiEditor.Game/Dialogs.cs
- MaiEditor.Game/Studio.cs
- MaiEditor.Game/EditorShell.cs
- MaiEditor.Tests/Program.cs
- helloagents/CHANGELOG.md
- helloagents/project.md
- helloagents/wiki/MaiEditor-功能介绍.md
- helloagents/wiki/modules/editor.md
- helloagents/history/index.md
- helloagents/history/2026-12/202612142337_changelog/why.md
- helloagents/history/2026-12/202612142337_changelog/how.md
- helloagents/history/2026-12/202612142337_changelog/task.md
