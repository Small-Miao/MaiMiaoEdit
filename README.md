<div align="center">

<img src="MaiEditor.Resources/MaiEditor.png" width="112" alt="MaiEditor 猫耳星星图标">

# MaiEditor

**在圆盘上画出 Slide，在八轨时间轴上对拍，用 Simai 保存你的谱面。**

[![版本 v0.19.1](https://img.shields.io/badge/tag-v0.19.1-66ffcc?style=flat-square)](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.19.1)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)](Directory.Build.props)
[![osu!framework](https://img.shields.io/badge/osu!framework-2026.1117.0-ff66aa?style=flat-square)](https://github.com/ppy/osu-framework)
[![Windows x64 / ARM64](https://img.shields.io/badge/Windows-x64%20%7C%20ARM64-2275d7?style=flat-square)](#windows)
[![Linux x64 / ARM64](https://img.shields.io/badge/Linux-x64%20%7C%20ARM64-e8af35?style=flat-square)](#linux)
[![Android ARM64 测试版](https://img.shields.io/badge/Android-ARM64%20Beta-23875b?style=flat-square)](helloagents/wiki/Android.md)
[![GPL v3](https://img.shields.io/badge/license-GPL--3.0--only-585d70?style=flat-square)](LICENSE)

**[打开网页版](https://www.bilibili.com/toy/vCgtYgiklDCI0vv1/index.html)** · [下载桌面版](#下载桌面版) · [功能介绍](helloagents/wiki/MaiEditor-功能介绍.md) · [Simai Alpha](helloagents/wiki/Simai-Alpha.md) · [协作与审阅](helloagents/wiki/协作与审阅.md) · [更新日志](helloagents/CHANGELOG.md) · [所有标签](https://github.com/Small-Miao/MaiMiaoEdit/tags) · [反馈问题](https://github.com/Small-Miao/MaiMiaoEdit/issues)

**交流反馈群**　`1140435813`

</div>

![在 Compose 中依次点选 A1、B2、C，预览通往 A5 的 Z 形 Slide](helloagents/wiki/images/slide-preview.png)

**试试图里的轨迹。** 打开 **Compose → Slide → 触摸区**，依次点选 `A1 → B2 → C`。圆盘会预览通往 A5 的 `1z5`。浅绿色表示可选，浅红色表示不可选，黄色标记已选区域。按 <kbd>Enter</kbd> 采用预览，按 <kbd>Backspace</kbd> 回退一步。

## 选择编辑模式

首次启动时可选择编辑方式。在起始页新建、打开或继续最近的项目。点击左上角图标或 **MaiEditor** 返回起始页。有未保存的修改时，可选「保存」「不保存」或「取消」。选「不保存」会关闭当前项目并放弃本次修改，从最近项目重开时读取上次保存的版本。

进入编辑器后，从顶栏切换项目、对拍、编排、演出、校验和审阅，点击曲名旁的难度即可换谱。窄窗口把英文页名收进悬停提示。

点击 **可视化** 或 **Simai 分屏**，也可以按 `F6` 切换。两种方式共用谱面和撤销记录，应用会记住上次选择。

- **VM 可视化**　在圆盘和八轨时间轴上放置、拖动和调整物件。彩色节拍线从第一轨贯穿到第八轨。按 `Ctrl + T` 仍可打开原有的文本窗口。
- **Simai**　在左侧输入当前难度的正文，右侧实时预览。单击正文定位，按 `Ctrl + Enter` 从光标试听或暂停。播放时行号旁的色条跟随当前行，金色下划线标记正在播放的音符或空拍。拖动右侧滚动条可临时查看其他位置，光标和选区保持原位。圆盘按设置显示触摸区域和按键编号。按 `F8` 跳转到错误。用 `F5` 全屏预览，按 `Esc` 返回。

<details>
<summary>查看 Simai 分屏、播放定位和圆盘预览</summary>

![Web 端 Simai 模式，左侧编辑 Starlight，右侧同步显示圆盘、判定和连击](helloagents/wiki/images/simai-split.png)

![Simai 试听时，金色下划线标记当前 Hold，蓝色选区保留在上一行](helloagents/wiki/images/simai-playhead.png)

</details>

## 网页版

**[打开 MaiEditor 网页版（B 站 Toy）](https://www.bilibili.com/toy/vCgtYgiklDCI0vv1/index.html)**　无需安装。从首页新建项目或打开桌面导出的 `.maiz` 谱面包。

**带上自己的谱面。** 在桌面按 `Ctrl+Shift+E` 导出 `.maiz`，再拖入网页版。Toy 版只用 `.maiz` 打开和导出外部谱面。按 `Ctrl+S` 保存本机副本，按 `Ctrl+Shift+E` 或 `Ctrl+Shift+S` 导出曲包。

**试着移动一条字幕。** 在 Design 拖动上方的 STARLIGHT，再从右侧调整字号、动画和颜色。选中位移事件后，拖动圆盘上的十字手柄调整镜头。按空格播放，按 F5 查看演出。WebGL 2 用于噪域和屏幕滤镜，缺少支持时使用简化的 Canvas 效果。见[同帧对照](helloagents/wiki/Web.md#同帧对照)。

在 [Timing](helloagents/wiki/Web.md#timing-对拍) 逐拍检查波形。上方是左声道，下方是右声道。启动动画可以点击或按键跳过，网页界面跟随系统的[减少动态效果设置](helloagents/wiki/Web.md#界面动画)。

[Toy 版](helloagents/wiki/Web.md#bilibili-toy)支持 B 站昵称署名、设置同步和分享预览图。云草稿按项目开启，只同步谱面和编辑位置。换设备时请用曲包携带音乐、图片和其他素材。

桌面、Web 和 Toy 都可以在 **设置 → 编辑器 → 性能监视器** 选择「简洁」或「详细」，也可以直接搜索 `FPS`。要排查预览卡顿，先播放同一段谱面，再对照[实际帧率和耗时图](helloagents/wiki/Web.md#性能监视器)。

使用附加音轨、叠加图片或视频、字体和物件贴图时，选择[项目目录或相应的本机文件](helloagents/wiki/Web.md#本机-alpha-素材)。按 Ctrl+Shift+E 导出 `.maiz`，勾选「Alpha 素材」并展开清单，检查各难度引用的文件。接收方在桌面选择「导入并打开」，在 Web 选择「包含素材」，即可恢复相对路径。

### 在本机运行网页版

在仓库根目录执行 `dotnet publish MaiEditor.Web -c Release`，再运行 `node tools/web/serve.mjs`，打开[本机预览](http://127.0.0.1:56383/)。[构建与测试说明](helloagents/wiki/Web.md#构建)列出了环境要求和验证命令。

在独立网页版打开 `maidata.txt` 时可以同时选择音轨与背景，也可以拖入项目目录、`.maiz` 或 `.maireview`。按 Ctrl+S 优先写回已授权的谱面文件。浏览器不支持写回时会保存本机副本。Review 内按 Ctrl+S 单独保存审阅包。

本机预览、Debug 和 Release 构建沿用个人音量设置，按 F10 切换静音。自动化浏览器单独禁用扬声器输出。 需要生成 Toy 上传包时，在仓库根目录执行 `pwsh -File tools/web/publish-toy.ps1`。

## Simai Alpha 与叠加流

**Simai Alpha 语法作者**　[Jian04](https://github.com/Jian04)

**按拍编排字幕、镜头和判定显示。** 在 Design 左侧点选事件，拖动上方片段调时间，拖动画面里的字幕改位置。右侧属性按组折叠，横向拖动数值即可调整字号等参数，松手后可一次撤销。按住 <kbd>Shift</kbd> 可多选，右键可复制、剪切、粘贴和删除。

![Orbit 演出示例中选中 STARLIGHT 字幕，右侧显示分组属性](helloagents/wiki/images/design-orbit.png)

- **Compose → 全部**　整谱显示、单流编辑。单击上方时间轴的菱形跳到流起点，按播放头附近的物件或流号查找，右键物件可选「只编辑此流」。
- **Compose → 扩展物件**　在圆盘点出 D 键、Touch Slide、SlideCode、噪域和轨迹继承，拖动手柄改时长。
- **Ctrl + T**　打开 Simai 文本。单击正文定位光标并继续输入，拖动可选中文字。按 Ctrl + 空格补全 Alpha 参数，按 Ctrl + Shift + F 按小节换行，用 F8 在语法问题之间跳转。
- **Design → 轨道**　从这里添加 SV、HS、出生位置、往返和假物件。左上角选「全部」时新事件写入主谱。选择具体流后，右侧只列出当前流，顶部仍能看到其他流的灰色片段。
- **Design → 事件列表**　下拉筛选类别或指令。点一条事件，按用途查看属性和数值。颜色、透明度等支持为多个对象分别设置。
- **[时长与自动化](helloagents/wiki/Simai-Alpha.md#自动化曲线与到时关闭)**　填写起止值并选预设曲线，或拖动贝塞尔控制点。默认自动分段，也可手动指定。整条曲线在列表中占一行，拖动上方片段的右端可调整时长，展开可逐点编辑。支持到时关闭、替换前确认和整组撤销。
- **Timing → 谱面事件**　只管理标记。BPM 和偏移仍在对拍的控制点中调整。
- **设置 → 预览判定**　关闭「编排中显示渲染特效（含 SV）」可专心放物件。Design、F5 和导出视频仍呈现完整效果。
- **下方进度条**　分界线上方显示事件和 BPM 变化，下方显示叠加流起点。点击或拖动只移动播放头。
- **设置 → 物件与流速 → 物件皮肤**　选择「经典」或「maimai DX」。桌面版分别使用 [Skin/sd](Skin/sd) 和 [Skin/dx](Skin/dx) 中的原图，右侧圆盘即时预览，选择保存在本机。
- **Design 和 F5**　预览判定贴图、Hit 特效、连击和达成率。四组显示可通过 Alpha 分别控制，物件编辑区始终隐藏判定。
- **密集谱面**　时间轴和圆盘按可见范围绘制，重合的 Slide 分支仍可分别点选。可用[性能测试](helloagents/wiki/modules/editor.md#密集谱面性能测试)复测指定片段的编辑和预览帧耗时。

[打开操作指南与可粘贴谱例](helloagents/wiki/Simai-Alpha.md) · [查看 Alpha 支持范围](helloagents/wiki/Alpha-audit.md) · [查看参考版本](https://github.com/Jian04/MajdataViewAlpha/tree/82573f7d42c1f7162b7204390387b547f6be7915)

## 谱面包、协作与审阅

**背景图和视频**　在「项目 → 音乐与背景」分别添加 BG 和 PV。编辑器会保留原件，自动把副本存到当前项目，如 `bg.png`、`pv.mp4`。网页和 Toy 保存到浏览器的项目副本。视频有画面时优先显示 PV。关闭 PV、等待视频加载或解码失败时显示已开启的 BG。两个预览开关都不影响曲包导出。

**用一个文件交谱**　按 <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>E</kbd> 导出 `.maiz`。按需带上音乐、背景、PV、Alpha 素材和审阅记录。对方把文件拖入 MaiEditor 即可导入独立副本，继续编辑同一难度、查看原稿和回复批注。

大型 Alpha 谱面请使用新版交接。离线包每份谱面最多 8 MiB，叠加流的空拍单独计数。导出会在副本中修复全角分格逗号和完整拍格后缺失的 `E`，其他语法错误会标出位置。详见[包内文件与限制](helloagents/wiki/协作与审阅.md#用一个文件交接整个项目)。

<details>
<summary><b>查看谱面包导出与接收界面</b></summary>

![可选择音乐、背景、视频和审阅记录](helloagents/wiki/images/package-export.png)

![打开时可以只导入谱面和讨论](helloagents/wiki/images/package-import.png)

</details>

**两人一起改谱**　房主打开谱面，在 **协作** 中选择网卡和分享范围，再复制一次性邀请。对方从起始页点 **加入协作**。房主批准后，两人可以在同一难度编辑不同物件。用 <kbd>F8</kbd> 打开聊天，可选择「停靠到右侧」继续看圆盘和播放栏。Simai 正文聚焦时，F8 用于跳转错误。同一分钟内的连续发言共用署名，悬停可查看秒数。选中一个 Note 即可附带位置发送，点击卡片跳到对应物件。

**独立审阅一段**　在 **Review** 中选择原稿，在新版直接修改。按住 <kbd>Tab</kbd> 临时对照，或选 **并排** 同步播放。按 <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>M</kbd> 写批注。保存为 `.maireview` 就能把两个版本和讨论一起交给对方。

![并排检查同一拍的 Slide 和 Hold，右侧查看变动与讨论](helloagents/wiki/images/review-compare.png)

<details>
<summary><b>查看聊天、批注与光标设置</b></summary>

![聊天停靠在圆盘右侧，Slide 和 Hold 卡片显示目标难度](helloagents/wiki/images/room-chat.png)

![在右侧回复批注，左侧新版可以继续编辑](helloagents/wiki/images/review-thread.png)

在 **设置 → 操作与快捷键** 中切换 osu! 菜单光标与系统光标。两种光标都跟随 Windows 指针，大小只影响外观。默认大小 80%，按下时显示粉色反馈。左侧分类可点击，左右栏均支持滚轮。在 **物件与流速** 中可以边调边看预览。

![操作与快捷键分组内的 osu! 光标开关和大小滑杆](helloagents/wiki/images/cursor-settings.png)

</details>

局域网连接、用户自配 TCP 转发、素材授权、审阅交接和恢复方式见 [协作与审阅](helloagents/wiki/协作与审阅.md)。只与信任的成员分享你有权分发的内容。

## 常用编辑操作

| 想做什么 | 操作 |
| --- | --- |
| 调整分拍 | 时间轴右上方拖动彩色刻度，或用两排箭头分别切换细分值与分组。点分数可预览分拍或自定义 1 至 192。 |
| 切换语言 | 到 **设置 → 编辑器 → 语言** 选择简体中文、English 或日本語。 |
| 选中 Slide 下面的 Tap | 在同一位置反复单击，或悬停 300 毫秒，从候选列表点选或拖动 Tap。按住 Alt 优先拖动控制点。 |
| 延长一条 Slide | 双击已有 Slide，点尾端的 **＋**，用触摸区、逐点或画笔续画。按 Enter 采用新段，再按 Enter 确认整条修改。 |
| 编辑复杂滑轨 | 右键段落可插入、拆分、改形、复制和删除。可切换共用总时长与逐段计时，并增删并行分支。 |
| 批量调整物件 | 右键物件或选区可剪切、复制、粘贴、删除、旋转或翻转。悬停变换项可在圆盘查看虚影。 |
| 切换修饰符 | **B** 切换物件或星头 Break，**Alt+B** 切换滑轨 Break，**X** 切换 EX，**S** 切换 Star，**F** 切换 Firework。 |
| 改成自己的操作习惯 | 起始页或设置中选择 **快捷键**，也可按 **Ctrl+K**。可按分类、名称或组合键搜索，修改按键、滚轮方向和悬停延时。全部重置前会再次确认，点保存生效。 |

[查看完整快捷键和编辑示例](helloagents/wiki/MaiEditor-功能介绍.md#常用快捷键)

<details>
<summary><b>查看 Slide 编辑与 Note 修饰符设置</b></summary>

![Slide 草稿，圆盘突出当前段，右栏列出分支、时长和 Simai](helloagents/wiki/images/slide-editor.png)

![按分类查找并自定义物件修饰符按键](helloagents/wiki/images/note-shortcuts.png)

</details>

## 从一首歌开始

**从已有素材新建**　按 `Ctrl+N`，或在起始页点「新建项目」。[操作与格式说明](helloagents/wiki/MaiEditor-功能介绍.md#从曲包或视频新建)

- **从 .osz 新建** 会带入音乐、背景图、BPM 列表、拍号和首拍偏移，留一张空谱供你编排。多个难度共用素材和节拍时直接创建，有差异时可选难度。
- **从视频新建** 保留原视频作 PV，把音轨提取为独立的 `track.wav`。到「对拍」校准 BPM 和偏移。桌面端遇到系统无法解码的音轨时，可将 FFmpeg 放在程序目录或加入 PATH。

**桌面项目位置**　新建空谱、从素材建谱或导入 `.maiz` 时，编辑器会在程序旁的 `Map/曲名/` 创建独立项目，重名自动加序号。请将软件解压到可写目录。已有谱面继续在原位置编辑。

1. **准备项目**　打开已有的 `maidata.txt`，或从起始页新建项目，在 **项目** 载入音乐。曲名、谱师和七个难度的定数都可以直接填，`Tab` 移到下一项，`Esc` 取消本次输入。把 `track.mp3`、`bg.png` 或 `pv.mp4` 放在谱面同一目录，重新打开时会自动查找这些素材。
2. **校准节拍**　在 **对拍** 页点击 **分析 BPM** 估算整曲速度。变速曲可先用 **播放** 菜单设置至少 4 秒的循环区间，分段分析。核对估算值、半速和倍速后，点击「应用 BPM」更新目标控制点，再用逐拍波形和节拍器检查。整首谱面需要延后 1.27 秒时，在「谱面整体 Offset」输入 `1.27s`。只想补偿设备延迟时，用「全局播放 Offset」。
3. **放置物件**　在圆盘的 33 个触摸区和八轨时间轴之间切换。支持 Tap、Hold、Slide、Touch、Touch Hold，以及 Break、EX、星星和烟花等修饰。Slide 还可以逐点搭建或用画笔拖出轨迹。按 `1` 切到选择工具，可从圆盘外的空白处拉框。在时间轴按住 `Shift` 拖动，只选中头部中心落在框内的物件。
4. **试听与修正**　拖动 Hold 尾端、Slide 启动点和结束点，观察虚影预览。打开 **校验**，点密度曲线试听高峰，点问题说明回到编排选中物件。按 <kbd>F5</kbd> 全屏演示，移动鼠标显示进度、倍速和退出按钮。
5. **保存 Simai**　按 <kbd>Ctrl</kbd> + <kbd>T</kbd> 查看或编辑文本。保存和导出曲包时自动按小节换行，优先使用标准拍格，例如 140 BPM 下会将 `{#0.107142857142}` 写为 `{16}`。精度不足时保留秒数。保存或打包遇到语法错误时，点「跳转并修复」进入相应难度的正文。

**重开项目与换轨**　从起始页打开 MP3 时，会优先读取同目录的 `maidata.txt`，也兼容 `majdata.txt`。在上方时间轴按住物件头约 0.3 秒，看到目标轨高亮后上下拖动即可换轨，原拍点不变。详见[功能介绍](helloagents/wiki/MaiEditor-功能介绍.md)。

## 导出预览视频

在 Windows 或 Linux 桌面版打开谱面，选择 **文件 → 导出预览视频**。确认弹窗右上方的难度。带有 Alpha 事件时，难度旁会标明 Alpha。选择需要的曲目、打击音和 Alpha 附加音轨，再选择保存位置。全部关闭可导出无声视频。

成片为 1920 × 1080、60 帧的 MP4（H.264，有声时使用 AAC）。画面保留圆盘、判定、连击、全屏统计框、BG、PV 和 Alpha 特效。进度条与编辑工具不会录入。

离线导出可以快于实时播放，成片始终按原速播放。进度条显示渲染 FPS、倍速和预计剩余时间（ETA）。可以切到其他应用，导出期间请勿最小化编辑器。按 `Esc` 可取消。

导出视频需要支持 `libx264` 的 FFmpeg，混入音频还需要 `aac`。缺少 FFmpeg、依赖库或所需编码器时，弹窗提供可打开和复制的[官方下载地址](https://ffmpeg.org/download.html)和适用的完整构建（[Windows](https://www.gyan.dev/ffmpeg/builds/) · [Linux](https://github.com/BtbN/FFmpeg-Builds/releases/latest)）。可将 `ffmpeg.exe`（Linux 为 `ffmpeg`）放在程序目录，或加入系统 `PATH` 后重启编辑器。[查看音量、偏移与导出说明](helloagents/wiki/MaiEditor-功能介绍.md#导出预览视频)

## 下载桌面版

**从 v0.17.0 升级**　v0.19.1 沿用主线的标准 Alpha 和 BG、PV 双素材。若你使用过 Alpha+，请先备份工程目录。在 [v0.17.0](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.17.0) 中导出 `.maiz` 时取消「附带工程源 .mme」，勾选所需素材，再用本版打开玩家包。继续编辑工程源时，请单独保留 v0.17.0。

> **图片安全提醒**　桌面版沿用 [ImageSharp 3.1.12](https://www.nuget.org/packages/SixLabors.ImageSharp/3.1.12)，该版本存在[已知图片解码风险](https://github.com/advisories/GHSA-j3p4-wp97-rph4)。请只加载可信来源的图片和曲包，导入陌生谱面包时可跳过素材。

[MaiEditor v0.19.1 发布页](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.19.1) · [SHA-256 校验文件](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/SHA256SUMS.txt) · [更新日志](helloagents/CHANGELOG.md)

| 系统 | x64 · Intel / AMD | ARM64 |
| --- | --- | --- |
| Windows | [下载 ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/MaiEditor-Windows-x64-v0.19.1.zip) | [下载 ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/MaiEditor-Windows-arm64-v0.19.1.zip) |
| Linux | [ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/MaiEditor-Linux-x64-v0.19.1.zip) · [tar.gz](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/MaiEditor-Linux-x64-v0.19.1.tar.gz) | [ZIP](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/MaiEditor-Linux-arm64-v0.19.1.zip) · [tar.gz](https://github.com/Small-Miao/MaiMiaoEdit/releases/download/v0.19.1/MaiEditor-Linux-arm64-v0.19.1.tar.gz) |

- **Windows**　完整解压到新目录，双击 `MaiEditor.exe`。免安装包已包含运行时，保留同目录的 `Skin`、`SFX` 和运行库。
- **Linux**　运行 `uname -m` 查看架构。x86_64 选择 x64，aarch64 选择 ARM64。ZIP 解压后进入程序目录运行 `./MaiEditor`，也可按[下方步骤](#linux)使用 tar.gz。
- **字体**　标准包已内置 [Minimoon](https://www.dafont.com/minimoon.font)。完整解压后，Design 与 F5 的连击、分数和达成率即可使用这款字体，无需安装。
- **Android**　ARM64 测试签名 APK 由 [Actions](https://github.com/Small-Miao/MaiMiaoEdit/actions/workflows/build.yml) 单独生成。导入、备份、导出和兼容性限制见 [Android 说明](helloagents/wiki/Android.md)。

需要体验开发中的功能时，可登录 GitHub，从 [Actions](https://github.com/Small-Miao/MaiMiaoEdit/actions/workflows/build.yml) 的成功构建中下载 **Artifacts**。Linux 构建的外层 ZIP 包含 tar.gz 和单独的校验文件。

### 检查桌面更新

包含更新器的 Windows 和 Linux 免安装版可在起始页或 **文件 → 检查更新** 查看 GitHub 正式版。首次引导和更新面板都可关闭启动时的自动检查与下载。下载后请先保存工作，再点击「重启并更新」。更新器会核对包大小与 SHA-256，替换前备份原文件，安装或启动失败时尝试恢复。详见[更新与故障处理](helloagents/wiki/MaiEditor-功能介绍.md#检查桌面更新)。

从不含更新器的旧版本升级时，请先下载本页的对应平台压缩包，完整解压到新目录。

## 从源码运行

### Windows

需要 Windows 和 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。首次构建会还原 NuGet 依赖。仓库已包含 Windows 框架核心源码、贴图、音效和滑轨数据，无需另行克隆上游项目。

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

桌面构建会将仓库中的 `Fonts/Minimoon.ttf` 复制到输出和发布目录。若要从其他位置读取同一字体，可在构建时指定 `-p:MinimoonFile="字体文件路径"`。

ARM64 发布时将运行时标识和输出目录中的 `win-x64` 替换为 `win-arm64`。分发时保留输出目录的所有文件。测试程序也接受一个或多个本地谱面目录作为参数，曲包不随仓库分发。

</details>

### Linux

面向有图形桌面的 glibc 系统，使用 Ubuntu 24.04 构建。运行便携版无需安装 .NET。请保留整个目录，确保系统提供 OpenGL、Fontconfig、字体、X11 或 Wayland，以及可用的音频设备。

将发布页的压缩包和 `SHA256SUMS.txt` 下载到同一目录。按架构选择 `x64` 或 `arm64`，核对文件显示 `OK` 后启动。

```bash
arch=x64
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf "MaiEditor-Linux-$arch-v0.19.1.tar.gz"
"./MaiEditor-linux-$arch/MaiEditor"
```

从源码在 Linux 上发布需要 .NET 10 SDK。指定本机对应的 `linux-x64` 或 `linux-arm64`。

```bash
dotnet publish MaiEditor.Desktop -c Release -r linux-x64 --self-contained true -o publish/linux-x64
./publish/linux-x64/MaiEditor
```

### Android

ARM64 横屏测试版单独构建。准备 .NET 10 Android 工作负载、Android SDK 36 与 JDK 21 后执行以下命令。

```powershell
dotnet publish "MaiEditor.Android/MaiEditor.Android.csproj" -c Release -o "publish/android"
```

「打开项目」会把选中的谱面和素材复制到应用内。要带回电脑，请用「文件 → 导出 maidata.txt」。测试签名、真机验证范围和 16 KB 内存页兼容性见 [Android 说明](helloagents/wiki/Android.md)。

## 框架与工程

编辑器基于 **C# / .NET 10** 与 **osu!framework**。Windows、Linux 与 Android 共用谱面模型、编辑操作与圆盘渲染逻辑。桌面端与 Android 分别处理窗口、图形资源和文件访问。

| 工程 | 职责 |
| --- | --- |
| [MaiEditor.Desktop](MaiEditor.Desktop) · [MaiEditor.Android](MaiEditor.Android) | Windows 与 Linux 桌面宿主、Android 横屏入口与系统文档选择器 |
| [MaiEditor.Framework](MaiEditor.Framework) | 基于固定版本的 osu!framework 构建 Windows 和 Linux 桌面框架，使用系统鼠标与 SDL 输入，无需 OpenTabletDriver。详见[构建与来源](helloagents/wiki/arch.md#windows-框架与输入)和 [MIT 许可](MaiEditor.Resources/OSU-FRAMEWORK-LICENCE.txt) |
| [MaiEditor.Game](MaiEditor.Game) | 菜单与面板、八轨时间轴、圆盘交互、波形、音视频和实时预览 |
| [MaiEditor.Collaboration](MaiEditor.Collaboration) | Windows 按需启动的 Kestrel 房间、WebSocket 同步、素材传输、谱面包、审阅文件和恢复记录 |
| [MaiEditor.Core](MaiEditor.Core) | 音频 BPM 估算、节拍网格、物件模型、播放事件、历史项目与更新日志 |
| [MaiEditor.Simai](MaiEditor.Simai) | 多难度读写、语法解析、局部编辑、撤销重做和拍格导出 |
| [MaiEditor.Rulesets.Mai](MaiEditor.Rulesets.Mai) | 触摸区几何、滑轨采样与轨迹识别 |
| [MaiEditor.Tests](MaiEditor.Tests) | 解析、编辑、计时、轨迹、审阅、回环房间与实谱往返测试 |

进一步阅读 [架构与来源](helloagents/wiki/arch.md) · [编辑与验证](helloagents/wiki/modules/editor.md) · [项目约定](AGENTS.md)

## 许可与致谢

MaiEditor 的原创代码采用 [GNU GPL v3.0 only](LICENSE)。仓库保留各上游项目的版权与许可声明。桌面版可在 **起始页 → 第三方致谢** 查看来源、复制仓库链接与阅读完整声明。

- [osu!](https://github.com/ppy/osu) 和 [osu!framework](https://github.com/ppy/osu-framework) 提供界面、交互和框架基础。移植的 osu! 编辑器代码保留 [MIT 声明](MaiEditor.Resources/OSU-LICENCE.txt)。
- [MajdataView](https://github.com/LingFeng-bbben/MajdataView) 提供滑轨几何数据的来源。仓库保留了[提取脚本](tools/ReadSlideGeometry.ps1)与[原始许可](MaiEditor.Resources/MajdataView-LICENSE.txt)。音效时序参考 [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit)。
- 感谢 [Jian04](https://github.com/Jian04) 设计 Simai Alpha 语法。MaiEditor 从 [MajdataViewAlpha 82573f7](https://github.com/Jian04/MajdataViewAlpha/tree/82573f7d42c1f7162b7204390387b547f6be7915) 移植了语法解析、时间曲线与路径计算代码。移植说明见[第三方来源](MaiEditor.Resources/THIRD-PARTY-NOTICES.txt)。
- 圆心读数使用 Blazej Gradziel 设计的 [Minimoon](https://www.dafont.com/minimoon.font)。作者标注仅限个人免费使用。字体版权归作者所有，独立于项目的 GPL 许可。
- 判定贴图、Hit 动画和烟花移植自 [re-poem/MajdataViewX](https://github.com/re-poem/MajdataViewX) 的[固定版本 Skin](https://github.com/re-poem/MajdataViewX/tree/9c7100c32705f99f05a55cf36e1e036afb2d1844/Assets/StreamingAssets/Skin)与特效实现。感谢 [minepig](https://github.com/Minepig) 和 MajdataViewX 团队，烟花特效原作者为青山散人。
- 贴图、音效、角色图标、字体和第三方资源的权利归各自权利人。代码许可不另行授予这些素材的使用权，详见[第三方说明](MaiEditor.Resources/THIRD-PARTY-NOTICES.txt)。

本项目为独立的社区谱面编辑工具，与 SEGA 无隶属关系。
