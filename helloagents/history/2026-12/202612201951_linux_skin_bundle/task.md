# Linux 桌面包

- [√] 复现旧路径检查的失败。
- [√] 修复 Linux 的皮肤资源检查，保留触摸区和 Alpha 预览测试。
- [√] 交叉发布两个架构并核对成品。
- [√] 同步版本号、操作说明和更新记录，归档后推送。

## 处理记录

- [v0.14.1 发布工作流](https://github.com/Small-Miao/MaiMiaoEdit/actions/runs/50620846723) 的两个 Linux 任务都在原第 8 步退出。复现时 x64 发布目录内两套皮肤各有 126 张图，旧的 Skin/tap.png 与 Skin/judge_text_cPerfect.png 均不存在。
- v0.14.2 已在独立目录交叉发布 linux-x64 与 linux-arm64。每个架构核对了 ELF、22 个必需文件、依赖、版本号和 252 张 PNG 的大小写与 SHA-256。
- 原生 Xvfb 窗口检查由各架构的 GitHub Actions 运行器执行。资源检查单独列出，缺少或改动贴图时标出文件路径。
