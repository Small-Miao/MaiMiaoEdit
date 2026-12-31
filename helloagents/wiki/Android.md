# MaiEditor 安卓测试版

[下载 v0.20.0 ARM64 测试版 APK](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Android-arm64-v0.20.0.apk) · [查看源码标签](https://github.com/Small-Miao/MaiMiaoEdit/tags) · [返回项目首页](../../README.md)

发布页的 APK 使用测试签名，SHA-256 列在发布说明里。如果系统提示签名冲突，请先在旧版中导出谱面并备份素材。卸载旧版会清除应用内数据。下文的本地构建验证记录仅适用于对应的测试包。

## 使用

首次启动时可通过引导选择 VM 可视化或 Simai。打开项目后点击顶部模式按钮即可切换。Simai 左侧显示当前难度正文，右侧预览圆盘。Android 仍通过 APK 安装更新。

1. 在 ARM64 安卓设备上打开 APK 安装。清单最低要求为 Android 7.0（API 24）及 OpenGL ES 3.0。编辑器横屏运行。
2. 点「打开项目 → 选择谱面文件夹」，选择直接包含 maidata.txt 的目录。支持同目录下的 track.mp3、track.ogg、track.wav 或 track.flac，以及 bg 图片和 pv、mv 或 bg 视频。也可单独选择 TXT 谱面，在「项目 → 音乐与背景」载入音乐。BG 和 PV 分别选择图片与视频，可同时保留。关闭 PV 或视频无法显示时，若已开启 BG 预览则显示底图。
3. 编辑时使用应用内副本。绘制 Slide 可点「撤点」「取消」「完成」或「采用预览」。从菜单进入全屏预览后，轻触屏幕返回。
4. 点「保存」后可从最近项目继续。点「文件 → 导出 maidata.txt」选择写入位置。仅导出谱面文本，音乐和背景沿用原目录的素材。卸载或清除应用数据前请先导出。
5. 保存会按每段 BPM 将可精确换算的秒数间隔写为标准拍格。控制点、音符时刻和时长经过回读检查。已有谱面里非拍格的秒数和 Hold、Slide 内部时长写法保留。
6. 在「设置 → 编辑器」搜索 `FPS`，可开关框架的简洁或详细性能统计。
7. 在 Alpha 属性和物件贴图工具中选择文件。系统选择器只读取本次选中的文件，复制到当前项目的 `Alpha/` 子目录。支持 PNG、JPEG、MP4 叠加素材，MP3、WAV、OGG 附加音轨，PNG、JPEG 贴图以及 TTF、OTF、TTC 字体引用。安卓的自定义字幕字体显示仍会回退到框架字体。
8. 选择同名同内容的文件会复用副本，内容不同则提示改名。导入项目目录不会扫描附加文件夹。安卓导出仍只写 TXT，转到其他设备时请把原始附加文件放进与 `maidata.txt` 同级的 `Alpha/` 文件夹。

### 从素材新建

点「新建项目」，通过系统文件选择器选一个 .osz 或带音轨的视频。[曲包新建](MaiEditor-功能介绍.md#从曲包或视频新建)会带入音乐、可用 BG 和节拍，必要时选择难度。视频新建用设备的媒体解码器提取 WAV，视频单独作为 PV。编码支持以设备为准。给原视频和独立音轨预留内部存储空间。当前 Android 导出只包含谱面文本，跨设备使用时请单独备份素材。

## 构建与验证

在项目根目录单独发布 MaiEditor.Android/MaiEditor.Android.csproj。目标为 net10.0-android 和 ARM64。CI 使用 .NET 10、Android SDK 36 和 JDK 21。本机也验证了 .NET SDK 11.0.101 搭配 Android 构建工具包 36.1.118。Android 工程复用 osu!framework Android 2026.1117.0、osu! 资源 2026.1112.1 和 ImageSharp 3.1.12。Windows 解决方案不要求安装 Android 工作负载。

```powershell
dotnet publish "MaiEditor.Android/MaiEditor.Android.csproj" -c Release "-p:AndroidSdkDirectory=$env:LOCALAPPDATA/Android/Sdk" "-p:JavaSdkDirectory=C:/Program Files/Java/jdk-21.0.10" -o "MaiEditor.VisualTests/android-release"
```

发布目录下使用以 `-Signed.apk` 结尾的文件。此包使用本机 Android 测试证书，包名 `io.maieditor.studio`。本地逐项验证了 v2/v3 签名、ZIP 对齐、两套皮肤、MajdataViewX 补图、音效、授权说明及程序集中的 Alpha 着色器。

构建工具将 Android CoreCLR 标为实验性，并提示 `libveldrid-spirv.so` 的 ELF 段未按 16 KB 对齐。原生库在 16 KB 内存页设备上的兼容性仍需验证。启动、触控、音视频及系统文件选择器尚未在真机上实测。
