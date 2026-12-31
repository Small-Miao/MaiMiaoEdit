# MaiEditor

Simai 谱面编辑器，版本见 [Directory.Build.props](../Directory.Build.props)。Windows 和 Linux 桌面项目使用 MaiEditor.sln 与 .NET 10 SDK。框架依赖版需要 .NET 和 ASP.NET Core 运行时，Windows 另需桌面运行时。自包含版本随附运行时。发布目录须连同 Skin、SFX、字体资源和运行库一起保留。Android ARM64 测试包由 Actions 单独构建，详见 [Android 使用与构建](wiki/Android.md)。

## 源码管理

仓库托管在 [Small-Miao/MaiMiaoEdit](https://github.com/Small-Miao/MaiMiaoEdit)，默认分支为 main。项目采用 GPL-3.0-only，第三方代码及素材的具体说明见 [README](../README.md)。每次更新完成后执行验证、提交、推送，并核查远端引用。遵守 [AGENTS.md](../AGENTS.md) 中的协作约定。仓库不提交本机曲包、签名文件和发布产物。

## 使用

- [在线网页版](https://www.bilibili.com/toy/vCgtYgiklDCI0vv1/index.html) 通过 Bilibili Toy 运行，只用 `.maiz` 交换外部谱面。打开谱面后可以在「演出」页预览和编辑 Design 事件。附加素材随本机副本恢复。需要打开项目目录时，可[在本机运行网页版](wiki/Web.md#构建)。
- 在项目、对拍、编排、演出、校验和审阅之间切换时，顶栏保留曲名、难度和未保存标记。项目页用 Tab 逐项填入歌曲信息、定数和独立谱师。编排右栏显示当前小节和物量。校验页可点判定密度曲线试听，按分类查看提示并定位到物件或原文。
- 在 Simai 分屏按 Ctrl+Enter 从光标试听。行号色条和金色下划线跟随谱面格，编辑选区保持不动。桌面和 Web 共用 osu!lazer 制谱页的 Aquamarine 色阶。
- 桌面版支持 [Simai Alpha](wiki/Simai-Alpha.md)。Compose 编辑物件，Design 编排字幕、滤镜与显示状态，Timing 管理谱面事件。按 Shift 多选事件，拖动片段或右键操作。拖动提示可在设置中选择拍数或时间码。
- Windows 和 Web 版可用 Ctrl+Shift+E 导出 .maiz，拖入窗口打开。可携带自选 BGM、背景、PV、Alpha 素材与审阅。桌面和独立网页版的 Review 提供逐项对照、单处还原、侧栏讨论与 .maireview 交接。
- 从协作面板创建 Windows 局域网房间，起始页可申请加入。F8 打开聊天，可停靠在右侧。Simai 正文聚焦时 F8 定位错误。参见[协作与审阅](wiki/协作与审阅.md)。
- 全高设置抽屉支持搜索、分类定位、滚动和右侧流速预览。「操作与快捷键」可以调整默认启用的 osu! 光标或切回系统光标。

- 悬停可选重叠物件，右键可对物件、分段或空白位置操作。双击 Slide 进入独立草稿，确认后一次写入。起始页或设置中的「快捷键」可配置按键及鼠标操作，默认 Ctrl+K。

- 仅在起始页手动选择「更新日志」查看内置版本历史，点击版本号打开详情，Esc 逐级返回。

- Compose → Slide 默认进入「触摸区」。点外圈 A 区起笔，按绿色提示选择途经点，点 A 区定终点。按 Enter 可直接采用推荐轨迹。
- Compose → Slide → 画笔识别，从外圈拖到外圈。盘内滚轮切换候选，从末键续画，Enter 完成。切回逐点可用原有控制点。
- 左侧修饰符区的「黄星 / 双星」可插入一组可编辑的同拍物件。

- Timing → 谱面整体 Offset 可平移所有难度或仅当前难度。输入 1270、1.27s 或 1.27 秒均表示延后 1.27 秒。负值提前。校准本机音画请用设置 → 全局播放 Offset。
- 从 0.9.0 免安装版升级时，退出程序后将相同 Windows 架构的增量包直接解压至 MaiEditor.exe 所在目录，替换同名文件。增量包不能独立启动。
- 启动 publish/MaiEditor.exe 后按任意键或点击跳过动画。起始页可新建或打开项目，最多保留 8 个最近项目，一次显示 5 项，超出后可滚动。已有记录可显示曲封和难度色点，点击 × 只移除记录。点击左上角图标或 **MaiEditor** 返回起始页。有未保存的修改时，可选「保存」「不保存」或「取消」。选「不保存」会关闭当前项目并放弃本次修改，从最近项目重开时读取上次保存的版本。未修改或保存成功时，可点「继续编辑」或按 Esc。
- Ctrl + N 可创建空谱，也可[从 .osz 或视频新建](wiki/MaiEditor-功能介绍.md#从曲包或视频新建)。桌面空谱、素材建谱和导入 .maiz 默认写入程序目录的 `Map/曲名/`，重名自动加序号。文件新建会准备独立项目副本，曲包复用节拍和素材，视频保留 PV 并提取音轨。命令行可直接传入本地文件路径。
- 起始页右上角可拖动总音量或点击扬声器静音。F10 静音或恢复音量。编辑器设置内可分别控制总音量、音乐、音效与分轨。
- 按 Ctrl + O 打开谱面时，优先使用本机最近记录中的可用音乐，缺失时依次查找同目录的 track.mp3、track.ogg、track.wav、track.flac。
- 选择音乐打开项目时，优先读取同目录的 maidata.txt，其次是 majdata.txt，再查找最近项目中与该音乐关联的已有谱面。保留明确选中的音轨。没有匹配时，从起始页创建项目，已有项目内仅更换音乐。独立音频新建时保留原音轨路径。
- 上方时间轴按起始键从上到下分为 1–8 轨。Touch 使用区域编号，中心 C 按 MajdataEdit 规则显示在第 8 轨。实线表示 Hold，彩色长条表示 Touch Hold，虚线表示 Slide 等待结束后的滑动时间。
- 时间轴上拖动物件头移动时间，拖 Hold 尾点改时长。Slide 虚线左端的竖线调起滑等待，滑动时长保持不变。右端空心圆调滑动时长，保留等待。手柄与物件头重叠时按 Alt 优先拖手柄。选中后也可在圆盘按 Shift 横拖引导星调时长。
- 上方时间轴按住物件头 300 毫秒可锁定时间，上下拖动换轨。支持重叠候选和多选，C 区保留在圆心。拖动时青色虚影表示结果，松开提交，Esc 或右键取消。Ctrl + Z 撤销一次完整拖动。
- 自动优先读取同目录的 `pv.*`，兼容 `mv.*` 和 `bg.*` 视频。Setup 选择视频或图片并切换背景，设置中的「圆盘与背景」负责显示、暗度和「PV 铺满画面」。视频默认居中跟随圆盘缩放。主 PV 静音，Alpha 可另外触发音轨。Setup 选择 BG 和 PV 后自动复制并规范命名。桌面和 Android 使用项目目录，网页和 Toy 使用本机项目副本。手选音乐在保存谱面后记入最近项目。
- 底部进度条的青色细线标记 BPM 实际变化，色点可定位 Alpha 事件，白线为当前时间。Design 和 F5 显示判定、连击、命中特效、达成率与分类进度，按 AUTO 演示统计。Compose 隐藏这些内容。
- 无视频时编辑区默认黑底。在「设置 → 圆盘与背景」中可以启用背景。点击「圆盘节奏线」可循环切换自适应、跟随流速、关闭，并可分别调整亮度和粗细。自适应对物件流速独立，保留时间轴原始细分。
- 数字 1 至 6 对应选择、Tap、Hold、Slide、Touch、Touch Hold。左键点选，Shift 拖动时间轴框选，滚轮定位，Ctrl + 滚轮缩放。
- 选择 Slide 后点外圈起点，点圆盘内带形状标记的控制点，再点外圈终点。直线可直接点两个键位。可以继续添加路径段。右键或 Enter 完成，Backspace 撤点，Esc 取消。
- 选中已绘制的 Slide 后，拖动金色控制点改形状，拖动首尾点或 V 的拐点改键位。在右侧「节拍与时长」选择节拍格或毫秒，分别编辑起滑等待、滑动时长及轨迹 Break。分支与独立分段可用上一段和下一段切换。共用一个时值的连段按整条路径计时。
- 开启节拍线后，用 Tap 工具在可见圆环附近单击，按方向决定键位，按圆环确定时间。Hold 工具在两条圆环间拖动确定首尾，单击按预设时长放置。关闭节拍线或亮度为零时不吸附到圆环。
- 选中 Slide 或进入设置，打开「星星后置」分别设置滑过后箭头保留时间与星星终点停留时间。两项范围均为 0 至 3000 毫秒，默认 0。
- 打开、另存、选择音乐和背景均使用编辑器内文件浏览器。点击文件夹进入，选择文件后点打开，也可粘贴完整路径并按 Enter。Esc 关闭最上层弹窗，取消覆盖时保留文件名和路径。
- Ctrl + T 打开内置多行文本编辑器，Ctrl + F 查找替换，Shift + 滚轮横向滚动。文本实时同步，Esc 或完成返回圆盘，Ctrl + Z 撤销修改。Ctrl + S 保存，Ctrl + Shift + S 另存。覆盖前自动创建备份，Ctrl + R 读取恢复副本。
- Timing 播放时自动启用节拍器，与八行逐拍波形并排显示。将光标移入波形区可浏览不同拍点，点击锁定和解锁，白色竖线标示拍点。波形采用 osu! 编辑器 20 ms 视觉偏移，不改变事件时间。
- 空格播放或暂停，F5 自动预览，移动鼠标调出播放、进度、倍速与退出按钮，静止两秒后自动隐藏，Esc 退出预览，F11 切换无边框全屏。Timing 可使用 T 键打拍并设置循环。Timing 固定原速，其他编辑页支持 25%、50%、75%、100%。
- 设置内的音乐、音效总音量和 15 个分轨支持滑动及输入数值。流速使用 Majdata 的数值范围约定，默认 7.5，Hold 默认跟随 Tap。

## 构建与测试

桌面导出按程序目录、系统 PATH 的顺序查找 FFmpeg，检查 libx264 以及有音轨时的 AAC，缺失时显示下载地址。可运行 `MaiEditor --smoke --window --movie-audit`，静音验证普通谱和 Alpha 的 MP4、混音、统计框、ETA、取消及错误恢复。追加 `--movie-effects` 可测试完整镜头、滤镜和字幕。Linux 构建在两个目标架构分别用 FFmpeg 和 ffprobe 验证成片。

[正式版下载](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.20.0) 提供 Windows 和 Linux 的 ZIP、Linux tar.gz 和 SHA-256 校验文件，各有 x64 与 ARM64 版本。四种桌面标准包均内置 `Fonts/Minimoon.ttf`，程序直接读取字体文件，无需安装。

[GitHub Actions 工作流](../.github/workflows/build.yml) 在推送、拉取请求和手动触发时构建 Windows 和 Linux 的 x64、ARM64 版。两种系统的 x64 任务均运行回归测试。Linux 两个架构在对应的 Ubuntu 主机打包，解压后使用 Xvfb 验证启动与触摸区操作。推送提交带有 `[skip android]` 时跳过 Android 任务，其余构建仍可按原流程生成测试 APK。参见[下载说明](../README.md#下载桌面版)。

向 origin 推送 `v主版本.次版本.修订号` 附注标签后，桌面构建完成会调用[发布工作流](../.github/workflows/release.yml)。同一次构建产出 Windows 和 Linux 的四份 ZIP、两份 Linux tar.gz 与一份校验文件。需要补发时，在 Actions 选择 Publish desktop release，填写标签构建网址中 `runs/` 后的编号。工作流只向草稿写入，保留现有说明，遇到同名不同内容的附件会停止。

Android ARM64 测试包从同一标签构建的 `MaiEditor-android-arm64` 产物取得。核对工作流提交、产物摘要、APK 版本与签名后，单独附加到发布页并注明 APK 的 SHA-256。桌面更新器使用的 `SHA256SUMS.txt` 仅列桌面包。

桌面版使用 [MaiEditor.Framework](wiki/arch.md#windows-框架与输入) 中的固定源码。构建不需要额外安装数位板驱动，也不修改本机已安装的设备驱动。

在工程根目录执行以下命令，测试参数可传入真实谱面目录或文本路径。

```powershell
dotnet publish "MaiEditor.Desktop" -c Release -o "publish"
dotnet run --project "MaiEditor.Tests" -c Release -- --collab-chart --package-chart "谱面目录"
```

开发验证可在命令行向发布版传入 --smoke --audit --screen 或 --smoke --audit --window 以及 maidata.txt 路径。截图和诊断记录写入 MaiEditor.VisualTests。该模式不写入用户谱面。用于该流程的实谱包含 45 秒之后的 Slide 和 Touch Hold。

版本、许可及素材信息见 MaiEditor.Resources/THIRD-PARTY-NOTICES.txt。参考仓库不参与构建。
