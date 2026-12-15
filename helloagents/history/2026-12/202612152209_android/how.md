# 构建设计
使用 .NET 10 Android 与本地 osu!framework 同版本 AndroidGameActivity。通过链接共用编辑器源文件，Android 端独立处理图形、资源、文件导入与导出。优先构建 ARM64，校验 APK 结构、资源与签名，保留原有 Windows 版。

共用 Simai 保存路径按每格 BPM 换算可精确表示的秒数间隔，对无法按标准拍格表达的值保留原文。
