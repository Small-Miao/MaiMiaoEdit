<div align="center">

<img src="MaiEditor.Resources/MaiEditor.png" width="112" alt="MaiEditor 猫耳星星图标">

# MaiEditor

**用圆盘和八轨时间轴编写 maimai 谱面，也可以边写 Simai 边预览。**

[![版本 v0.20.0](https://img.shields.io/badge/tag-v0.20.0-66ffcc?style=flat-square)](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.20.0)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)](Directory.Build.props)
[![osu!framework](https://img.shields.io/badge/osu!framework-2026.1117.0-ff66aa?style=flat-square)](https://github.com/ppy/osu-framework)
[![Windows x64 / ARM64](https://img.shields.io/badge/Windows-x64%20%7C%20ARM64-2275d7?style=flat-square)](#windows)
[![Linux x64 / ARM64](https://img.shields.io/badge/Linux-x64%20%7C%20ARM64-e8af35?style=flat-square)](#linux)
[![Android ARM64 测试版](https://img.shields.io/badge/Android-ARM64%20Beta-23875b?style=flat-square)](helloagents/wiki/Android.md)
[![GPL v3](https://img.shields.io/badge/license-GPL--3.0--only-585d70?style=flat-square)](LICENSE)

**[打开网页版](https://www.bilibili.com/toy/vCgtYgiklDCI0vv1/index.html)** · [下载桌面版](#下载桌面版) · [使用指南](helloagents/wiki/MaiEditor-功能介绍.md) · [更新日志](helloagents/CHANGELOG.md) · [反馈问题](https://github.com/Small-Miao/MaiMiaoEdit/issues)

**交流反馈群**　`1140435813`

</div>

![在 Compose 中依次点选 A1、B2、C，预览通往 A5 的 Z 形 Slide](helloagents/wiki/images/slide-preview.png)

在 **编排 → Slide → 触摸区** 依次点 `A1 → B2 → C`，即可预览图中的 `1z5`。按 `Enter` 确认，按 `Backspace` 退一步。

## 选择编辑模式

按 `F6` 切换编辑方式。两种模式共用谱面和撤销记录。

- **可视化**　在圆盘上画 Slide，在时间轴上拖动物件。按 `Ctrl+T` 打开独立文本窗口。
- **Simai 分屏**　左侧写谱，右侧实时预览。紫线标出编辑位置，点击边缘标签可跳转。按 `Ctrl+Enter` 试听。按 `F8` 跳到语法错误。

点击顶栏的难度切换谱面，按 `F5` 全屏预览。点击左上角的 **MaiEditor** 返回起始页。选择「不保存」会放弃本次修改。

<details>
<summary>查看 Simai 分屏、播放定位和圆盘预览</summary>

![Web 端 Simai 模式，左侧编辑 Starlight，右侧同步显示圆盘、判定和连击](helloagents/wiki/images/simai-split.png)

![Simai 试听时，金色下划线标记当前 Hold，蓝色选区保留在上一行](helloagents/wiki/images/simai-playhead.png)

</details>

## 网页版

**[在 B 站 Toy 打开 MaiEditor](https://www.bilibili.com/toy/vCgtYgiklDCI0vv1/index.html)**，无需安装。可以直接新建项目，或拖入桌面版导出的 `.maiz`。

Toy 只用 `.maiz` 交换谱面。`Ctrl+S` 保存本机副本，`Ctrl+Shift+E` 导出曲包。云草稿仅同步谱面和编辑位置，换设备前请把音乐、BG、PV 和 [Alpha 素材](helloagents/wiki/Web.md#本机-alpha-素材)打进曲包。

[网页功能与限制](helloagents/wiki/Web.md) · [Toy 设置与云草稿](helloagents/wiki/Web.md#bilibili-toy) · [性能监视器](helloagents/wiki/Web.md#性能监视器)

### 在本机运行网页版

在仓库根目录执行 `dotnet publish MaiEditor.Web -c Release`，再运行 `node tools/web/serve.mjs`，打开[本机预览](http://127.0.0.1:56383/)。

独立网页版还可以打开项目目录、`maidata.txt` 和 `.maireview`。[构建、测试与 Toy 打包](helloagents/wiki/Web.md#构建)

## Simai Alpha 与叠加流

[Jian04](https://github.com/Jian04) 设计的 Simai Alpha 可以控制字幕、镜头、滤镜和物件效果。在 **演出（Design）** 拖动字幕调整位置，拖动上方片段调整时间。

![Orbit 演出示例中选中 STARLIGHT 字幕，右侧显示分组属性](helloagents/wiki/images/design-orbit.png)

- **[时间轴图层](helloagents/wiki/Simai-Alpha.md#时间轴图层)**　默认显示主谱和所有叠加流。点层名切换写入目标，点眼睛控制显隐，平时可在底部进度条下半段查看叠加流范围。点「独显」后，上方时间轴用半透明底色标识当前叠加流，再点一次恢复。
- **编排**　放置 D 键、Touch Slide、噪域等物件。
- **演出 → 轨道**　添加 SV、HS 和假物件。新事件写入当前图层，初始目标为主谱。
- **演出 → 事件列表**　筛选指令，按对象设置参数。用预设或贝塞尔曲线做[自动化](helloagents/wiki/Simai-Alpha.md#自动化曲线与到时关闭)，拖动片段右端调整时长。

[Alpha 操作与谱例](helloagents/wiki/Simai-Alpha.md) · [支持范围](helloagents/wiki/Alpha-audit.md)

## 谱面包、协作与审阅

**交谱**　按 `Ctrl+Shift+E` 导出 `.maiz`，可附带音乐、BG、PV、Alpha 素材和审阅记录。对方拖入曲包即可打开独立副本。[查看曲包内容与限制](helloagents/wiki/协作与审阅.md#用一个文件交接整个项目)

<details>
<summary><b>查看谱面包导出与接收界面</b></summary>

![可选择音乐、背景、视频和审阅记录](helloagents/wiki/images/package-export.png)

![打开时可以只导入谱面和讨论](helloagents/wiki/images/package-import.png)

</details>

**联机协作**　房主在 **协作** 菜单选择分享范围，发送一次性邀请。搭档从起始页加入，获准后即可共同编辑。

桌面版支持同一难度的 Simai 与 VM 同时编辑。有效的 Simai 输入先在本机圆盘预览，停笔约 350 毫秒后自动同步。遇到重叠修改时，先保留草稿再核对差异。[查看同步和冲突恢复方法](helloagents/wiki/协作与审阅.md#同时编辑-simai-和-vm)

**审阅**　在 **审阅** 页选择原稿，按住 `Tab` 对照修改，按 `Ctrl+Alt+M` 写批注。保存 `.maireview` 可一并交付两个版本和讨论。

![并排检查同一拍的 Slide 和 Hold，右侧查看变动与讨论](helloagents/wiki/images/review-compare.png)

<details>
<summary><b>查看聊天、批注与光标设置</b></summary>

![聊天停靠在圆盘右侧，Slide 和 Hold 卡片显示目标难度](helloagents/wiki/images/room-chat.png)

![在右侧回复批注，左侧新版可以继续编辑](helloagents/wiki/images/review-thread.png)

在 **设置 → 操作与快捷键** 切换光标样式和大小。

![操作与快捷键分组内的 osu! 光标开关和大小滑杆](helloagents/wiki/images/cursor-settings.png)

</details>

[协作连接、素材共享与审阅指南](helloagents/wiki/协作与审阅.md) · 请只分享有权分发的素材。

## 常用编辑操作

| 想做什么 | 操作 |
| --- | --- |
| 调整分拍 | 拖动时间轴右上方的刻度，点分数预览或自定义分拍。 |
| 框选物件 | 按 `1` 切换选择工具，在圆盘区域拉框。在时间轴按住 `Shift` 拖动，只选头部中心落入框内的物件。 |
| 选择重叠物件 | 在同一位置反复点击，或悬停后从列表选择。 |
| 延长 Slide | 双击 Slide，点尾端的 **＋** 续画，按 `Enter` 确认。 |
| 切换修饰符 | `B` 切换 Break，`Alt+B` 切换轨迹 Break，`X` 切换 EX。 |
| 格式化 Simai | `Ctrl+Shift+F` 按小节换行。 |
| 自定义快捷键 | 按 `Ctrl+K` 搜索并修改。 |
| 切换语言 | 在 **设置 → 编辑器 → 语言** 选择简体中文、English 或日本語。 |

[查看完整快捷键和编辑示例](helloagents/wiki/MaiEditor-功能介绍.md#常用快捷键)

<details>
<summary><b>查看 Slide 编辑与 Note 修饰符设置</b></summary>

![Slide 草稿，圆盘突出当前段，右栏列出分支、时长和 Simai](helloagents/wiki/images/slide-editor.png)

![按分类查找并自定义物件修饰符按键](helloagents/wiki/images/note-shortcuts.png)

</details>

## 从一首歌开始

按 `Ctrl+N` 新建项目，或直接打开已有的 `maidata.txt`。[从素材新建](helloagents/wiki/MaiEditor-功能介绍.md#从曲包或视频新建)有两种快捷方式。

- **从 .osz 新建**　导入音乐、BG、BPM 列表、拍号和首拍偏移。各难度有差异时可选择来源，音符从空谱开始。
- **从视频新建**　用原视频作 PV，提取音频为 `track.wav`。

桌面版新建和导入的项目默认放在程序旁的 `Map/曲名/`，已有谱面仍在原位置编辑。

1. **项目**　添加音乐，填写曲名、谱师和难度。BG 和 PV 可同时添加，编辑器会复制素材。预览优先显示 PV，视频不可用时显示 BG。
2. **对拍**　分析 BPM，结合波形和节拍器校准偏移。变速曲可分段设置控制点。
3. **编排**　在圆盘或时间轴上放置 Tap、Hold、Slide 和 Touch。同一流里，同拍同起点且头部修饰一致的 Slide 共用星星头，可在时间轴上分别拖动。
4. **校验**　点密度曲线试听，点警告定位物件。在 [设置 → 无理检测](helloagents/wiki/MaiEditor-功能介绍.md#无理检测参数) 调节手部半径和撞尾阈值，右侧实时演示触区和时间窗。警告不影响保存或导出。
5. **保存**　按 `Ctrl+S` 保存。保存和导出曲包会自动按小节换行。

## 导出预览视频

在 Windows 或 Linux 桌面版选择难度，打开 **文件 → 导出预览视频**，按需勾选曲目原声、打击音和 Alpha 音轨。全部关闭即可导出无声视频。

v0.19.2 起可勾选 **显示难度卡**，用 BG 展示 3 秒曲目信息，再播放完整的 CiRCLE、PRiSM 或 UNiVERSE 转场。片头静音，结束后曲目和谱面同步开始。默认关闭。

成片为 1080p、60 FPS 的 MP4，保留判定、统计框、BG、PV 和 Alpha 特效。导出时请勿最小化窗口，按 `Esc` 可取消。

需使用支持 `libx264` 的 [FFmpeg](https://ffmpeg.org/download.html)，混入音频还需 `aac`。将 FFmpeg 放在程序目录或加入 `PATH`。[音量、偏移与导出说明](helloagents/wiki/MaiEditor-功能介绍.md#导出预览视频)

## 下载桌面版

**从 v0.17.0 升级**　请先备份 Alpha+ 工程。用 [v0.17.0](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.17.0) 导出 `.maiz` 时取消「附带工程源 .mme」，再用新版导入。编辑 `.mme` 仍需保留旧版。

> **图片安全提醒**　当前桌面版使用的 [ImageSharp 3.1.12](https://www.nuget.org/packages/SixLabors.ImageSharp/3.1.12) 有[已知风险](https://github.com/advisories/GHSA-j3p4-wp97-rph4)。请只加载可信图片和曲包，导入时可跳过素材。

**联机前请一起更新。** v0.20.0 使用房间协议 v4，无法与旧版 v3 客户端联机。仍可读取 v2 和 v3 的恢复记录。

[MaiEditor v0.20.0 发布页](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.20.0) · [SHA-256 校验文件](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/SHA256SUMS.txt) · [更新日志](helloagents/CHANGELOG.md)

| 系统 | x64 · Intel / AMD | ARM64 |
| --- | --- | --- |
| Windows | [下载 ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Windows-x64-v0.20.0.zip) | [下载 ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Windows-arm64-v0.20.0.zip) |
| Linux | [ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Linux-x64-v0.20.0.zip) · [tar.gz](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Linux-x64-v0.20.0.tar.gz) | [ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Linux-arm64-v0.20.0.zip) · [tar.gz](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Linux-arm64-v0.20.0.tar.gz) |

- **Windows**　解压到可写目录，双击 `MaiEditor.exe`。请保留压缩包中的所有文件。
- **Linux**　`uname -m` 显示 x86_64 时选 x64，aarch64 时选 ARM64。解压后运行 `./MaiEditor`。
- **Android**　[下载 ARM64 测试版 APK](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.20.0/MaiEditor-Android-arm64-v0.20.0.apk) · [安装与限制](helloagents/wiki/Android.md)。测试签名可能变化，请在卸载旧版前导出谱面并备份素材。

开发版可从 [Actions](https://github.com/Small-Miao/MaiMiaoEdit/actions/workflows/build.yml) 成功构建的 **Artifacts** 下载。

### 检查桌面更新

在起始页或 **文件 → 检查更新** 获取正式版。保存工作后点击「重启并更新」。没有更新器的旧版请手动下载并解压到新目录。[更新与故障处理](helloagents/wiki/MaiEditor-功能介绍.md#检查桌面更新)

## 从源码运行

### Windows

安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，在 PowerShell 中运行以下命令。

```powershell
git clone https://github.com/Small-Miao/MaiMiaoEdit.git
Set-Location -Path "MaiMiaoEdit"
dotnet build "MaiEditor.sln" -c Release
dotnet run --project "MaiEditor.Desktop" -c Release --no-build
```

<details>
<summary><b>生成 Windows 免安装版或运行回归测试</b></summary>

```powershell
dotnet publish "MaiEditor.Desktop" -c Release -r win-x64 --self-contained true -o "publish/win-x64"
dotnet run --project "MaiEditor.Tests" -c Release
```

构建 ARM64 版时将 `win-x64` 换为 `win-arm64`。分发时保留完整输出目录。

</details>

### Linux

便携版适用于有图形桌面的 glibc 系统，需要 OpenGL、Fontconfig、字体和可用的音频设备。将压缩包和校验文件放在同一目录，按架构选择 `x64` 或 `arm64`。

```bash
arch=x64
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf "MaiEditor-Linux-$arch-v0.20.0.tar.gz"
"./MaiEditor-linux-$arch/MaiEditor"
```

从源码构建请安装 .NET 10 SDK，按架构选择 `linux-x64` 或 `linux-arm64`。

```bash
dotnet publish MaiEditor.Desktop -c Release -r linux-x64 --self-contained true -o publish/linux-x64
./publish/linux-x64/MaiEditor
```

### Android

准备 .NET 10 Android 工作负载、Android SDK 36 和 JDK 21。

```powershell
dotnet publish "MaiEditor.Android/MaiEditor.Android.csproj" -c Release -o "publish/android"
```

测试版会把导入文件复制到应用内。请用 **文件 → 导出 maidata.txt** 备份谱面。[Android 说明](helloagents/wiki/Android.md)

## 框架与工程

MaiEditor 使用 C#、.NET 10 和 osu!framework。各端共用谱面模型与编辑逻辑。

| 工程 | 职责 |
| --- | --- |
| [Desktop](MaiEditor.Desktop) · [Android](MaiEditor.Android) · [Web](MaiEditor.Web) | 桌面、移动和网页入口 |
| [Framework](MaiEditor.Framework) | 桌面框架与输入处理 · [来源](helloagents/wiki/arch.md#windows-框架与输入) · [MIT 许可](MaiEditor.Resources/OSU-FRAMEWORK-LICENCE.txt) |
| [Game](MaiEditor.Game) | 编辑界面、圆盘预览与视频导出 |
| [Collaboration](MaiEditor.Collaboration) | 协作、曲包与审阅 |
| [Core](MaiEditor.Core) | 物件模型、节拍与播放事件 |
| [Simai](MaiEditor.Simai) | 谱面读写、解析与编辑 |
| [Rulesets.Mai](MaiEditor.Rulesets.Mai) | 触区、滑轨几何与无理检测 |
| [Tests](MaiEditor.Tests) | 自动化回归测试 |

进一步阅读 [架构与来源](helloagents/wiki/arch.md) · [编辑与验证](helloagents/wiki/modules/editor.md) · [项目约定](AGENTS.md)

## 许可与致谢

原创代码采用 [GNU GPL v3.0 only](LICENSE)。第三方许可和来源见 **起始页 → 第三方致谢**。

- [osu!](https://github.com/ppy/osu) 与 [osu!framework](https://github.com/ppy/osu-framework) 提供界面和框架基础。[MIT 声明](MaiEditor.Resources/OSU-LICENCE.txt)
- 滑轨几何来自 [MajdataView](https://github.com/LingFeng-bbben/MajdataView)（[提取脚本](tools/ReadSlideGeometry.ps1) · [许可](MaiEditor.Resources/MajdataView-LICENSE.txt)），音效时序参考 [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit)。
- Simai Alpha 由 [Jian04](https://github.com/Jian04) 设计，解析、时间曲线与路径计算移植自 [MajdataViewAlpha](https://github.com/Jian04/MajdataViewAlpha/tree/82573f7d42c1f7162b7204390387b547f6be7915)。
- 无理检测与难度卡布局参考 [Team-MiaCode/MiaCode](https://github.com/Team-MiaCode/MiaCode/tree/5af1192c49b4db2b51239516a131e06e45023850)。[转场素材来源 · 哔哩哔哩 UID 270027147](https://space.bilibili.com/270027147)。
- 圆心读数使用 Blazej Gradziel 的 [Minimoon](https://www.dafont.com/minimoon.font)，作者标注仅限个人免费使用。
- 判定贴图与特效移植自 [MajdataViewX](https://github.com/re-poem/MajdataViewX/tree/9c7100c32705f99f05a55cf36e1e036afb2d1844/Assets/StreamingAssets/Skin)。感谢 [minepig](https://github.com/Minepig)、MajdataViewX 团队和烟花特效原作者青山散人。
- 贴图、音效、图标和字体等素材的权利归各自权利人，代码许可不授予这些素材的使用权。[第三方说明](MaiEditor.Resources/THIRD-PARTY-NOTICES.txt)

本项目为独立的社区谱面编辑工具，与 SEGA 无隶属关系。
