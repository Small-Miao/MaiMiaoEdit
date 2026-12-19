# Linux 桌面构建

- [√] 核对上游架构、依赖来源、图形 API 和静态资源。
- [√] 添加 Linux 桌面目标、绘图后端和图片读写，复用桌面编辑与协作。
- [√] 在 GitHub Actions 增加 Linux x64、ARM64 发布和验证，保留执行权限。
- [√] 完成本地构建和回归，更新使用说明、第三方声明及知识库。

## 本地验证

- Linux x64 与 ARM64 自包含发布成功，应用与 SDL3、Skia、BASS、FFmpeg、SPIR-V 动态库的 ELF 架构正确，116 个皮肤文件与 15 个音效文件和 Git 跟踪的名称完全一致。
- 在 Windows 测试宿主单独编译并运行 Linux 绘图路径，检查 33 个触摸区、编辑 112 项、审阅 66 项、谱面包 42 项、协作 98 项。Linux 原生窗口由 Ubuntu 任务解包验证。
- Windows Release 构建和 124793 项断言通过。新增的 SkiaSharp 4.159.0 依赖未引入新的 NuGet 审计告警，原有 ImageSharp 3.1.12 仍报告 NU1902 与 NU1903。
