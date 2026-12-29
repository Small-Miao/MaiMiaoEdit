# 架构和来源

Web 发布使用源生成的 JSON 元数据保留浏览器通信和曲包字段。噪域与桌面共用 NoiseField、NoiseMask、NoisePattern、预警三角网格及两份着色器。浏览器按需为噪域和屏幕滤镜初始化 WebGL 2，缺少支持时以 Canvas 降级绘制。

Windows 和 Linux 由 MaiEditor.Desktop 启动 osu!framework。Android 由 MaiEditor.Android 的 AndroidGameActivity 启动，复用编辑器与谱面工程，使用 Android 图形接口与系统文档选择器。MaiEditor.Game 组合 Osu_Miao 控件与自绘时间轴、属性栏及圆盘。编辑器对话框由框架内的 OverlayContainer 绘制。文件列表在后台读取，编辑命令和界面更新由框架更新线程处理。多行谱面编辑通过 TextInputSource 接收文本和输入法结果。仅 Windows 目标引用 Windows Desktop 并使用 GDI+。

MaiEditor.Core 提供毫秒时钟模型、音效事件、节拍和预览速度计算。MaiEditor.Simai 负责文档、时值和局部编辑。MaiEditor.Rulesets.Mai 提供分区、轨迹几何与无理检测。检测结果交给校验页，仅作警告。轨迹数据在构建时嵌入程序集。

## 浏览器

[`MaiEditor.Web`](Web.md) 由 .NET WebAssembly 加载 Core、Simai 与 Rulesets。静态入口、脚本、字体、皮肤和音效均使用相对路径，支持站点根目录和 Toy 子目录。浏览器测试用独立资料目录和只监听回环地址的临时静态服务器。

Web 目标用 `WEB` 条件编译共享 `MaiEditor.Game` 的命令、面板、时间轴和圆盘。宿主将图元按绘制顺序分批发送给 Canvas，按桌面逻辑坐标进行反向命中测试。Web Audio 时钟驱动播放与预览。文本输入和设置使用浏览器原生输入控件，便于接收中文输入法和触摸键盘。

两个宿主共用 `AlphaScene`、`AlphaCaptions` 和 `AlphaFilters`。物件与背景独立变换，命中表投影到屏幕，圆盘工具通过逆矩阵读取指针。Web 在独立画布内依次绘制背景、明暗遮罩、物件和噪域。屏幕合成使用桌面的九组参数、片元着色器和碎裂网格，字幕、选框与统计在合成后绘制。残影保留三帧，反向定位、长跳转、换谱或视口尺寸改变时重置。分享截图单独绘制，保留编辑状态。

浏览器本机存储按站点与入口目录隔离。IndexedDB 中 `projects` 保存工作副本与可持久化的文件句柄，`media` 保存用户选择的素材，`drafts` 单独记录未保存的谱面和输入，`sync` 保存云同步关联和设置版本。文件和审阅操作回传时检查当前项目与内容，避免较早完成的保存清除后来编辑的修改标记。

`AlphaAssetNames` 按各难度解析结果收集引用。`alpha-files.js` 在已选文件或目录句柄内解析相对路径，`media.alpha` 只保留相对路径和文件副本。画布使用内部贴图编号和字体族名。附加音轨按播放时间同步，两层画面按视觉时间从 `AlphaMediaFrame` 读取局部时间和过渡透明度。换项目时停止播放、释放视频地址、移除字体并清空自定义贴图缓存。`AlphaPackage` 与桌面共用引用提取及路径规则。Web 按编号注册临时槽位，按 1 MiB 分块写入，导入后用清单恢复 `media.alpha`。

仅 Toy 入口加载 `toy/index.js`。该模块适配 SDK 能力、容器状态、用户主动署名和分享。`toy/cloud.js` 仅在本机保存之后检查项目关联，`toy/preferences.js` 按白名单合并设置。`toy/vault.js` 用存档内随机标记识别账号空间切换，无需用户资料。每个云稿有独立索引，批量提交新版本分段并回读，更新索引后核对摘要，再清理旧分段。SDK 没有条件写，最终检查到写入之间仍存在竞争。

## 桌面谱面预览

- [当前窗口导出 MP4](../history/2026-12/202612261542_preview_mp4/how.md#adr-1-当前窗口) 使用独立帧缓冲，合成场景、物件和全屏统计层。更新线程按帧定位，绘制线程在提交后读取纹理，后台线程混音并按序向本机 FFmpeg 发送像素数据。最多预备两帧，不缓存整段视频。选择保存位置前，后台查询编码器列表，按标识匹配 `libx264` 和所选音轨需要的 `aac`。导出与从视频新建共用依赖缺失弹窗，下载地址使用固定的 HTTPS 链接，由用户选择打开或复制。
- [MajdataViewAlpha 82573f7](https://github.com/Jian04/MajdataViewAlpha/tree/82573f7d42c1f7162b7204390387b547f6be7915) 提供解析、轨迹、速度和过渡曲线代码。Core 与 Simai 的 `Alpha/Upstream` 文件保留来源与移植说明。扩展指令与音符流关联，按原始位置局部回写。
- Design 与 F5 共用谱面时钟。物件几何交给 Rulesets，滤镜、字幕、音视频和判定交给 Game。特效以固定时间窗口回查并按位置合并，暂停、跳转或改变播放速度时与音符同步。
- 判定、命中动画与纹理来自 [re-poem/MajdataViewX](https://github.com/re-poem/MajdataViewX/tree/9c7100c32705f99f05a55cf36e1e036afb2d1844/Assets/StreamingAssets/Skin)。感谢 [minepig](https://github.com/Minepig)、MajdataViewX 团队与烟花作者青山散人。版本、许可与来源见[第三方说明](../../MaiEditor.Resources/THIRD-PARTY-NOTICES.txt)。
- 桌面查找 Alpha 文件时限定在谱面目录。房间素材保持主音乐、背景和 PV 三类。`.maiz` 可勾选跨难度的 Alpha 素材，见 [Simai Alpha](Simai-Alpha.md)。

## Windows 协作与交接

- 网络协议 v4 增加 `EditKind.Script`。正文差异采用当前难度内的 UTF-16 坐标，房主核验难度最后修改版本、权限、结构、容量和物件占用。按流、时刻和分支原文匹配未变物件，再匹配同拍替换。普通物件使用版本化逆操作，布局和结构修改要求版本仍匹配。客户端通过 `ChangeSet` 接收已确认结果。恢复记录格式仍为 v3。
- `CursorSurface.Script` 的 X 表示编辑时刻，Y 表示已确认正文按 LF 统一换行后的光标偏移。位置分享沿用房间开关，光标消息不携带草稿文本。

- `MaiEditor.Simai` 在本机提供局部文本替换、难度间隔离及两版物件匹配。`MaiEditor.Collaboration` 维护房间权威版本、占用、恢复日志、素材和两种文件格式。`MaiEditor.Game` 负责输入、绘制、编辑手势及权限提示。单机项目无需监听端口。
- 房主开房才启动内置 ASP.NET Core Kestrel。`/sync` 使用 WSS 交换一次性邀请、快照、变更、位置和聊天。`/rooms/{room}/assets/{id}/{block}` 由同一端口的 HTTPS 按权限读取固定资源块。成员按邀请地址和本次房间证书指纹连接。客户端不启用自动重定向或主机代理。
- 房主按顺序处理命令，核对修订号、身份和占用，先写恢复文件再发送回执。每 100 次变更、距上次快照超过 60 秒或日志超过 16 MiB 时随下一次提交写完整快照。Windows 预留 128 KiB 增量空间，按末个完整换行读取，检查点与旧的无预留格式兼容。恢复后重新发邀请。房间背景转为受限像素数据，缓存与用户原文件隔离。
- `ReviewData` 记录两版原文、讨论和定位。`.maireview` 可单独携带音乐。`.maiz` 另存当前完整 `maidata.txt` 并按需附带审阅和素材，嵌套审阅只含文本。有独立 Alpha 附件时用版本 2 的 `RelativePath` 恢复相对路径，ZIP 内仍是自动生成的平面名称。无额外附件时保留版本 1。两种格式均检查 ZIP 目录和条目大小。导入使用独立临时目录，校验通过后整体改名。见[协作与审阅](协作与审阅.md)。
- Windows 运行时继续使用包内的 [ImageSharp 3.1.12](https://www.nuget.org/packages/SixLabors.ImageSharp/3.1.12)。NuGet 安全审计仍报告 NU1902 和 NU1903，媒体文件需要可信来源。房间素材默认关闭分发，导入谱面包可跳过全部素材。

## 启动资源

MaiEditor.Resources/MaiEditor.png 根据用户提供的猫耳角色设计。浅色卷发、青绿色眼睛和蓝色蝴蝶结沿用参考图，金色星星与音符呼应 Slide 和音乐。MaiEditor.ico 包含 16 至 256 像素的七种尺寸。Windows 应用程序和框架窗口使用 ICO，欢迎页及菜单栏使用 PNG。

## Windows 框架与输入

桌面项目通过 MaiEditor.Game 引用 MaiEditor.Framework，编译为 osu.Framework.dll。核心库固定在 [2026.1117.0 对应提交](https://github.com/ppy/osu-framework/tree/932a5529e34eb8a0f993d51f3c3d501faf921055)，MIT 声明在 [OSU-FRAMEWORK-LICENCE.txt](../../MaiEditor.Resources/OSU-FRAMEWORK-LICENCE.txt)。保留 SDL、音频、图形和视频相关依赖的版本，ImageSharp 沿用桌面项目已选用的 3.1.12。Android 项目保持原状。

- [SDLGameHost.cs](../../MaiEditor.Framework/Platform/SDLGameHost.cs) 单独跟踪，删除上游的数位板设备注册。核心库未引入 OpenTabletDriver、其专用处理器和 HidSharpCore。键盘、Windows 鼠标、触摸、SDL3 笔、手柄和 MIDI 仍由框架管理。旧输入配置中已不存在的类型由框架跳过。
- [源码包](../../MaiEditor.Framework/osu.Framework-2026.1117.0.sources.zip) 包含 1002 份上游 C# 文件和 64 份资源。构建时 MSBuild 校验 SHA-256 并展开到中间目录，不下载上游仓库。资源文本沿用原 Windows 发行库的 CRLF，二进制资源逐字节复制。
- 复核来源时，将[固定提交压缩包](https://codeload.github.com/ppy/osu-framework/zip/932a5529e34eb8a0f993d51f3c3d501faf921055)保存为本地文件，使用 PowerShell 7 运行 `./tools/Import-FrameworkSources.ps1 -Archive "原始文件.zip" -Output "待核对.zip"`。脚本验证原始包且拒绝覆盖已有文件。用项目文件中的 FrameworkHash 复核输出，再单独比较 SDL 宿主和上游。升级时同步调整版本、依赖、许可证、预期文件数和校验值。
- 验证桌面发布目录及 MaiEditor.deps.json 不含驱动，运行 `--smoke --window --settings-audit` 检查输入处理器和绝对指针。旧版安装目录可能残留旧 DLL，推荐把便携包解压到空目录。

## Linux 构建与渲染

- 桌面入口和编辑器按构建主机选择 DesktopTarget。Linux 使用 net10.0，Windows 使用 net10.0-windows。从 Windows 交叉发布时额外传 `-p:DesktopTarget=net10.0`，并为每个架构指定不同的 `--artifacts-path`。运行时标识选择 linux-x64 或 linux-arm64。
- LinuxRaster 使用 [SkiaSharp 4.159.0](https://www.nuget.org/packages/SkiaSharp/4.159.0) 和同版本 [Linux 原生库](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/4.159.0) 绘制圆盘遮罩、触摸区与物件图标。上传前转换为未预乘的 RGBA。背景图解码前检查宽高和总像素，最长边缩至 4096 像素以内。协作仍发送相同的 RGBA 格式。
- GitHub Actions 使用 Ubuntu 24.04 x64、ARM64 原生运行器。对自包含目录打包并解压，检查哈希、执行权限、资源和动态库。`Skin/sd` 与 `Skin/dx` 均需包含 `tap.png` 和 `judge_text_cPerfect.png`，两套 PNG 逐张与仓库同名原图比较，区分大小写。独立的启动步骤通过 Xvfb 与 Mesa 软件渲染执行 `--smoke --window --zone-audit` 和 `--smoke --window --alpha-audit`，要求 33 个触摸区和 Alpha 交互检查全部通过。操作方法见 [Linux 下载与运行](../../README.md#linux)。

## 来源和边界

- 固定 Osu_Miao b7f24628dbf275bd6cec6dbf4c7f4101a690df62。移入菜单、侧栏、字体、按钮、开关、滑杆、节拍器和波形比较等组件。适配层直接使用 Simai 计时和文档。
- [MajdataView](https://github.com/LingFeng-bbben/MajdataView/tree/5786452b45647eb15229ad601dab959288c0d88a) 的 SlidePrefab 通过 tools/ReadSlideGeometry.ps1 提取为 SlideGeometry.json，保留上游 GPL v3 文本。音效事件设计参考 [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit/blob/963812b6ec3e023360993f50fbbd7f51e9de9180/SoundEffect.cs)。
- 固定 osu!framework 2026.1117.0、ppy.osu.Game.Resources 2026.1112.1、SixLabors.ImageSharp 3.1.12。NuGet 对 ImageSharp 报出 NU1902 和 NU1903。程序光标使用 osu! 资源包自带的菜单光标纹理。升级依赖和对外分发前需核对许可及安全公告。

## 兼容范围

当前覆盖标准多难度、BPM、时间格、秒数与等待、常用修饰符、HS、分支及连段。文本模型保留未改动的字段。不保证所有第三方扩展、音画延迟、动画和 osu! 编辑设置完全一致。Timing 的本机拍号只影响编辑器，Alpha 谱面事件可写入并读取 `@3/4` 等拍号。视频背景未验证逐帧同步。
