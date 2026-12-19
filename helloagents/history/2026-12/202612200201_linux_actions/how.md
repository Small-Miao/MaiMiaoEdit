# Linux 构建与验证

复用 .NET 10、现有桌面入口和固定 osu!framework 源码，在 Linux 条件下使用跨平台图形后端完成图标、圆盘、触摸遮罩和图片处理。编译范围包括协作与审阅。Linux 与 Windows 使用相同的游戏资源和许可。仅 Linux 引入 SkiaSharp 及其原生运行库。

GitHub Actions 在匹配架构的 Ubuntu 上执行发布，检查原生组件与启动、渲染结果。使用 tar.gz 保留执行位，上传压缩包和 SHA-256。确认现有 Windows 构建及回归测试不受影响。
