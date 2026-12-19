# Linux 桌面自动构建

维护者需要从 GitHub Actions 获得可运行的 Linux 便携版。原桌面项目只面向 Windows，依赖 GDI+。单独编译核心库不能验证编辑器能否启动。

目标是在现有 push、pull_request 和手动工作流中提供 Linux x64、ARM64 自包含包，保留 Windows 行为和 Android 暂缓约定。
