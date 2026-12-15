# MaiEditor 0.10.0 安卓测试版

[查看源码标签](https://github.com/Small-Miao/MaiMiaoEdit/tags) · [返回项目首页](../../README.md)

Git 仓库仅保存源码和运行素材。以下验证记录对应本地构建的测试包。

## 使用

1. 在 ARM64 安卓设备上打开 APK 安装。清单最低要求为 Android 7.0（API 24）及 OpenGL ES 3.0。编辑器横屏运行。
2. 点「打开项目 → 选择谱面文件夹」，选择直接包含 maidata.txt 的目录。支持同目录下的 track.mp3、track.ogg、track.wav 或 track.flac，以及 bg 图片和 pv、mv 或 bg 视频。也可单独选择 TXT 谱面，在 Setup 中载入音乐和背景。
3. 编辑时使用应用内副本。绘制 Slide 可点「撤点」「取消」「完成」或「采用预览」。从菜单进入全屏预览后，轻触屏幕返回。
4. 点「保存」后可从最近项目继续。点「文件 → 导出 maidata.txt」选择写入位置。仅导出谱面文本，音乐和背景沿用原目录的素材。卸载或清除应用数据前请先导出。
5. 保存会按每段 BPM 将可精确换算的秒数间隔写为标准拍格。控制点、音符时刻和时长经过回读检查。已有谱面里非拍格的秒数和 Hold、Slide 内部时长写法保留。

## 构建与验证

在项目根目录单独发布 MaiEditor.Android/MaiEditor.Android.csproj。使用 .NET SDK 10.0.401、Android 工作负载 36.1.69、Android SDK 36 和 JDK 21。Android 工程复用 osu!framework Android 2026.1117.0、osu! 资源 2026.1112.1 和 ImageSharp 3.1.12。Windows 解决方案不要求安装 Android 工作负载。

```powershell
dotnet publish "MaiEditor.Android/MaiEditor.Android.csproj" -c Release "-p:AndroidSdkDirectory=$env:LOCALAPPDATA/Android/Sdk" "-p:JavaSdkDirectory=C:/Program Files/Java/jdk-21.0.10" -o "MaiEditor.VisualTests/android-release"
```

发布目录下使用以 -Signed.apk 结尾的文件。此包使用本机 Android 测试证书，包名 io.maieditor.studio。已通过 APK v2/v3 签名、zipalign 和素材核验。构建工具将 Android CoreCLR 标为实验性，并提示 libveldrid-spirv.so 的 ELF 段未按 16 KB 对齐。APK 压缩包对齐检查通过不代表该库在 16 KB 内存页设备上可用。当前未连接设备，启动、触控、音视频及系统文件选择器尚未实测。

SHA-256 为 `D85C0DBE71B4798453A15CDAD5B3F2A92E1CE949550241004679AD7002F24927`。
