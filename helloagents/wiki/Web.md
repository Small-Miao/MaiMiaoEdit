# MaiEditor 网页版

**[在 B 站 Toy 打开网页版](https://www.bilibili.com/toy/vCgtYgiklDCI0vv1/index.html)** · [导入与导出曲包](#曲包与离线审阅) · [云草稿与设置同步](#bilibili-toy)

第一次使用可选择「打开示例谱面」或「Alpha 示例」。要继续编辑桌面项目，请先在桌面版按 `Ctrl+Shift+E` 导出 `.maiz`。下面的构建步骤用于本机运行和开发。

## 构建

使用 .NET 10 SDK，在仓库根目录执行以下命令。

```sh
dotnet publish MaiEditor.Web -c Release
node tools/web/smoke.mjs
node tools/web/modes.mjs
node tools/web/editor.mjs
node tools/web/waveform.mjs
node tools/web/motion.mjs
node tools/web/timing.mjs
node tools/web/monitor.mjs
node tools/web/alpha.mjs
node tools/web/filters.mjs
node tools/web/storage.mjs
node --test tools/web/cloud.test.mjs
node tools/web/toy.mjs
node tools/web/serve.mjs
```

## 界面动画

启动时点击或按任意键即可跳过标志动画。进入起始页后，最近项目从右侧滑入。页签、按钮、列表、菜单、弹窗和设置抽屉都有反馈。按 Esc 关闭弹窗后可立即继续操作。界面动画独立于播放速度。启用系统的「减少动态效果」后，界面直接切到目标状态，圆盘仍按谱面时间播放。

## 音量

Debug、Release 和本机预览沿用用户的静音和分轨音量设置。F10 切换静音，浏览器可能需要先点击页面才能播放。自动化浏览器使用 `--mute-audio` 避免测试声音传到扬声器，应用内的音效调度、试听与音量控制照常工作。

## 性能监视器

在 **设置 → 编辑器 → 性能监视器** 选择「简洁」或「详细」，也可以搜索 `FPS`。默认关闭，选项保存在本机。简洁模式显示每秒实际绘制的帧数和每帧主线程平均耗时。详细模式每半秒更新一次读数，另列浏览器动画回调频率（rAF）及最长回调间隔、更新与画布耗时、这段时间的单帧峰值和 .NET 托管堆大小。托管堆只统计托管对象，不含浏览器解码媒体、显存等。

柱图保留最近 120 个绘制帧，绿色表示更新，紫色表示画布绘制。虚线为 60 FPS 对应的 16.7 ms，橙色标记超过此耗时的帧。暂停无操作时编辑器主动减少重绘，FPS 会低于 rAF。排查卡顿时请在相同播放位置和窗口大小比较。最长 rAF 间隔很高而单帧峰值较低时，停顿可能发生在两次回调之间。切回标签页会重新计时。画布数值统计主线程提交绘制的时间，GPU 实际完成时间由浏览器决定。关闭后停止采样并释放图表。

底部概览与桌面共用事件投影。事件和叠加流分别占一行，只有标记来源、音轨时长或显示宽度改变时才重建。播放、暂停或拖动播放头会复用已经画好的两行。

## Timing 对拍

八轨时间轴的中线位于第 4 轨与第 5 轨之间。上半部显示左声道，下半部显示右声道。单声道音轨会在上下两侧显示相同轮廓。波形按频段着色，放大时显示更多细节。可在设置中调整波形透明度。

控制点和谱面事件两页均显示八行波形。每行覆盖 300 ms，白线对应拍点，第五行跟随当前拍。横移光标浏览整曲，点击锁定，再点解锁。变速区间外的拍降低亮度。进入 Timing 自动恢复原速，播放时按住 Ctrl 可按细分加密节拍。Web 用已有时钟音升调提示强拍，音色与桌面有差异。

用鼠标或 `T` 连续打拍，忽略最初四次，从第八次起估算 BPM，松开一秒后重置。分析 BPM 默认使用整曲，也可设置至少 4 秒的循环区间。核对半速、估算或倍速及目标控制点，确认后可用 `Ctrl+Z` 撤销。若已有物件会跨越下一控制点，修改会被拒绝。

## 同帧对照

### Alpha 示例和滤镜

在仓库根目录发布 Web 后运行以下 PowerShell 命令。桌面端和浏览器都读取内置的 `AlphaDemo.txt`，使用同一组毫秒时间点和 1280 × 800 视口，不需要本机曲包。第二组测试使用与桌面 `AlphaFilterSmoke` 相同的固定色块，检查镜像、抖动、模糊、颜色叠加、残影与碎裂。

```powershell
$site = "MaiEditor.Web/bin/Release/net10.0/publish/wwwroot"
$chart = (Resolve-Path -LiteralPath "MaiEditor.Web/AlphaDemo.txt").Path
$times = "400,1120,2020,2750,3880,5340,6710,7650,7900,8520"
dotnet run --project "MaiEditor.Desktop" -c Release -- --smoke --window --noise-frames "--times=$times" "$chart"
node "tools/web/noise.mjs" "$site" "alpha" "$chart" "$times"
node "tools/web/compare.mjs" "artifacts/alpha" "MaiEditor.VisualTests/noise-chart" "-" "alpha-comparison" "full"
dotnet run --project "MaiEditor.Desktop" -c Release --no-build -- --smoke --window --alpha-audit --alpha-effects
node "tools/web/filters.mjs" "$site"
node "tools/web/compare.mjs" "artifacts/alpha-effects" "MaiEditor.VisualTests/alpha-effects" "-" "filters-comparison" "full"
```

打开 `artifacts/alpha-comparison/index.html` 或 `artifacts/filters-comparison/index.html` 拖动分隔线对照。两组均统计整幅图像，`metrics.json` 记录 RGB 平均绝对误差和差异像素占比。差异像素指任一通道偏差超过 24 的像素。桌面滤镜卡额外包含左下角的时间标识。WebGL 2 测试需要浏览器可创建相应上下文，`alpha.mjs` 另有主动禁用 WebGL 的回归和浏览器生成的 MP4 短片测试。

### 噪域

WebGL 2 用原有低分辨率网格计算噪域的填充、描边和光晕。最后一步根据目标画布的实际像素和当前缩放计算可见范围，逐像素叠加。没有噪域效果的位置保持透明，直接显示原来的圆盘、音符和背景。预警与生效区共用同一可见范围，双指平移时仍按完整预览定位。

在完成 Release 发布后，使用不含用户素材的测试谱检查预警、扩张、合并和收回。

```sh
dotnet run --project MaiEditor.Desktop -c Release -- --smoke --window --noise-frames
node tools/web/noise.mjs
node tools/web/compare.mjs artifacts/noise MaiEditor.VisualTests/noise - comparison
```

打开本机 `artifacts/comparison/index.html` 查看原图和滑动对照。默认比较中央正方形区域，差异率统计任一 RGB 通道偏差超过 24 的像素。桌面可传入 `--times=31000,50800` 和本机谱面路径，截图写入 `MaiEditor.VisualTests/noise-chart`。网页脚本依次接受发布目录、截图目录名、谱面路径、毫秒列表和模式。模式 `bench` 计时连续定位的同步调用，`media` 使用同目录音视频测播放帧间隔，`software` 检查无 WebGL 时的降级显示。测试截图和谱面均留在本机。

将 `MaiEditor.Web/bin/Release/net10.0/publish/wwwroot/` 作为静态目录提供。使用 HTTP 本机开发地址或 HTTPS 站点，服务端为 `.wasm` 指定 `application/wasm`，为 `.js` 指定 JavaScript 类型。网页使用相对路径，部署在子目录时入口 URL 以斜杠结束。

测试使用 Node.js 22 或更高版本及 Chrome 或 Edge，浏览器不在标准位置时设置 `CHROME_PATH`。测试分别挂载在 `/` 与 `/toy/test/`，检查运行时、示例谱面、原版字体和音频。子目录测试用于验证资源路径，B 站网页和 App 的实际容器需要另外验证。

## 编辑与试听

首次启动先选择 VM 可视化或 Simai，之后可从顶部按钮或 `F6` 切换，通过 **编辑 → 编辑模式向导** 重看引导。浏览器在本机保存模式偏好。Simai 模式左侧输入当前难度正文，右侧实时预览，点击正文定位后按 `Ctrl + Enter` 试听或暂停。两个模式共用撤销历史。当前输入有语法错误时保留上一次有效预览，可用 `F8` 和 `Shift + F8` 定位。

服务默认仅监听 [127.0.0.1:56383](http://127.0.0.1:56383/)，可以通过环境变量 `PORT` 更改。首页选择「打开示例谱面」。按空格播放或暂停，F5 切换预览。点击右侧 Simai 的「编辑」可以高亮、查找替换、撤销重做、按 Ctrl+空格补全，按 F8 定位错误。部分系统会优先处理 Ctrl+T 等快捷键，可从菜单或面板进入对应功能。

桌面与手机使用相同的工作区。两指缩放或移动画面，长按呼出右键操作。选中 Slide 的「触摸区」后依次轻点 A1、B2、C，按「采用预览」可写入 `1z5`。编辑测试在临时浏览器中检查该流程，界面截图写入本地 `artifacts/web/`。

### Alpha 预览与 Design

1. 起始页选「Alpha 示例」，在 1.120 秒的 Design 画面开始。按空格播放或暂停，按 F5 查看完整预览，Esc 返回编辑。
2. 拖动画面上的字幕修改位置。选中位移事件后拖动十字手柄移动镜头。拖动中按 Esc 或右键取消，松开后 Ctrl+Z 撤销、Ctrl+Y 重做。字幕位置相对可见画面计算，独立于物件和背景的镜头。
3. 左侧可按分类或搜索添加事件。选中时间轴片段后，右侧显示模板、指令原文和参数。点参数名可展开滑杆、颜色或时值预设，点数值可精确输入。字段较多时用翻页键或滚轮。错误输入会保留原谱。
4. 按住 Shift 可多选片段或字幕。通过右侧列表复制、移动或删除选中事件。移动或删除带结束点的附加媒体时，结束点也会一起处理。

WebGL 2 可绘制噪域、屏幕滤镜和玻璃碎裂。浏览器缺少 WebGL 2 或图形上下文丢失时，Canvas 保留编辑、镜头、字幕、噪域简化图形、镜像、抖动、闪光、染色和暗角。基础调色与模糊依赖浏览器的 Canvas 滤镜支持，残影、碎裂等效果需要 WebGL 2。

### 本机 Alpha 素材

打开含子目录的谱面时，选择「项目目录」或拖入整个曲目文件夹，确保 `maidata.txt` 或 `majdata.txt` 位于所选目录下。素材与谱面同级时也可一起多选。编辑单个事件时，点资源路径或字体旁的「…」选择文件。单物件贴图在 Compose 的「扩展物件」中选择。单独选择会把文件名写入谱面，在其他设备使用时需要把同名文件放到曲目目录。

| 用途 | 可选格式 | 单文件上限 |
| --- | --- | --- |
| 附加音轨 `AUDIO` | WAV、MP3、OGG | 128 MiB |
| 叠加视频 `PVOVERLAY` | MP4 | 512 MiB |
| 叠加图片和物件贴图 | PNG、JPG、JPEG | 32 MiB，最长边 4096 像素 |
| 字幕字体 | TTF、OTF、TTC | 64 MiB |

同一项目最多 256 个附加文件，合计最多 768 MiB，图片合计不超过 48 × 1024 × 1024 像素。音视频和字体能否解码取决于浏览器。视频静音，附加音轨随音乐音量和播放速度变化。叠加媒体缺失、解码失败或结束时保留仍可用的画面。主背景的显示开关由设置控制。

只在已选文件或目录中按各难度的实际引用查找，忽略外部网址、绝对路径和越界引用。路径最多 32 段、1024 个字符。附加文件随本机副本保存。导出 `.maiz` 时可勾选「Alpha 素材」，展开清单核对实际引用和缺失项。审阅包和 Toy 云草稿不附带 Alpha 素材。预览图会显示当前可见的背景和字幕，分享前请核对画面。

## 打开与保存

在独立网页版用文件菜单选择 `maidata.txt` 或 `majdata.txt`，可以多选音轨、图片和视频。浏览器允许时也可以拖入文件、选择项目目录。单独选择音乐会新建配套谱面。能否播放视频或音频取决于浏览器支持的编码。

- **独立版保存**。Ctrl+S 先核对已授权原文件的长度、修改时间和原文。检测到外部改动时可取消、另存或保存独立的本机副本。写入后重新读取并核对。取消授权、写入失败或空间不足时请保留页面并另存。
- **本机副本**。不支持文件写回的浏览器和导入的曲包使用 IndexedDB。独立版 Ctrl+Shift+S 可另存文件。浏览器或 App 可能限制下载，发起下载后请核对下载结果。独立版也可以复制谱面文本。
- **恢复**。首页与文件菜单可打开最近的工作副本。Ctrl+R 或「恢复编辑副本」可以找回未保存的谱面和正在输入的 Simai 文本，包括有语法错误的内容。恢复后会保留上次保存的比较基准，撤销历史从这次打开开始。清除站点数据会删除本机副本，请定期导出曲包。

## 曲包与离线审阅

网页版与桌面版共用 `ChartPackage`、`ReviewFile` 和 `PackageArchive`。浏览器将文件按 1 MiB 分块传入独立的临时目录。导入曲包时先读清单，可选择包含或跳过素材。再核对清单摘要、文件内容、媒体头和审阅记录。导入失败或取消会清理临时目录。导出前需为曲包和所选媒体留出足够的浏览器内存。

打开 `.maiz` 时，清单预检与导入仅在谱面全文一致时复用解析结果。当前难度的解析结果只交接一次。未修改的原文可复用已核对的附件引用，改谱后重新校验。素材文件头、路径与内容摘要仍按本次实际文件检查。

`.maiz` 保留多难度谱面、播放位置、可选素材和审阅记录。文件版本与限额见[谱面交接](协作与审阅.md)。独立版 `.maireview` 保留原稿、新版、批注、回复以及可选音轨。进入 Review 后可选择对比原稿，按 Tab 快速对照或并排查看。选中时间或物件写批注，回复并标记解决。更换原稿会保留批注的时间和轨道，请核对位置。独立版 Review 中 Ctrl+S 保存审阅包，不覆盖原谱面。文件流程不连接房间服务。

## Bilibili Toy

用 PowerShell 7.2+、Node.js 和 .NET 10 SDK 在仓库根目录执行 `pwsh -File tools/web/publish-toy.ps1`。从输出路径选择 `MaiEditor-Toy.zip` 直接提交到 [Toy 发布平台](https://www.bilibili.com/toy/publish/)。压缩包根目录有 `index.html`，无需再包一层目录。脚本只收集新的 Release 输出，按 [Toy 资源要求](https://www.bilibili.com/opus/1241171666570051585) 使用相对路径和支持的后缀。位图字库及语言数据在 ZIP 中使用 `.data`，许可文本使用 `.md`，内容原样保留。

投稿时分别选择[图标 PNG](images/toy-icon.png)和[封面 JPG](images/toy-poster.jpg)。图标为 512 × 512，封面为 1200 × 900。两张图均以项目的 MaiEditor 头像为参考生成，未替换应用内图标。见 [Toy 投稿清单](https://github.com/bilibili/toy/blob/main/skills/toy/references/content-checklist.md)。

Toy 的打开、拖放、原稿选择只接收单个 `.maiz`。可以新建工程，从 Setup 和 Design 为当前谱面添加媒体，也可以恢复本机或云端副本。Ctrl+S 保存本机谱面、媒体和审阅，Ctrl+Shift+E 或 Ctrl+Shift+S 导出 `.maiz`。生成后点击「保存 .maiz」，再检查设备上是否已有文件。浏览器和 App 对文件下载的支持可能不同。

独立网页无需登录。Toy 包在页面头部引入官方 `//s1.hdslb.com/bfs/seed/toy/app/sdk/toy-sdk.js`。依据项目方提供的 2026 年 12 月 18 日《Toy JS SDK 能力清单》逐项调用 `isSupport`。未登录、SDK 不可用或拒绝资料授权不影响本机编辑。

- **署名**。Setup 点 `&des` 或当前难度的 `&des_n`，再点「使用 B 站昵称」。授权后只回填昵称，点确定才改谱。拒绝后可继续手动输入。应用不获取登录令牌，不保存头像或用户标识。
- **换设备**。同一账号在同一 Toy 打开后会读取设置。语言、快捷键、皮肤、音量与物件显示可同步。全局播放校准和画面提前量按设备保留。两端设置分歧时可在「云存档与项目同步」选择版本。
- **开启草稿同步**。打开工程，选择「Toy → 云存档与项目同步 → 开启项目同步」。下次保存谱面时先写本机，再上传全部难度文本、当前难度和播放位置。新建及导入的其他工程默认仅保存在本机。关闭同步会保留已有云稿。音乐、图片、视频、讨论记录及尚未应用的输入不会上传。
- **打开草稿**。从起始页「云存档」或 Toy 菜单进入。选择「接续编辑」会用新的本机副本关联云端版本，「打开本机副本」只在本机编辑。需要音轨时在 Setup 重新选择。发现两端都已修改，可分别打开或使用「另存新云稿」，保留两份版本。
- **分享**。二维码和分享链接只指向 `index.html`。B 站 App 支持分享图片时，可先生成预览，检查背景和字幕，确认后再发送。图片不会包含文件菜单、谱面源文本或讨论面板。发作品文件请另行导出曲包。
- **手机**。收到手机容器状态后请求横屏和沉浸显示，按真实回调更新方向、可用空间和安全区。若客户端未切换，可尝试手动旋转设备。

### 云存档限制

平台上限为 128 个键，每个值最多 1,024 个 UTF-8 字节。设置、版本记录与新旧分段都会占用空间。保存时先检查版本与余量，分批写入新内容，核对分段后切换索引，回读成功才显示已同步。空间不足或断网时本机副本仍可使用。请先导出备份，再考虑删除不需要的云稿。网页首版保留离线审阅，不接入实时房间。

SDK 不支持有条件的原子写入。两台设备在最后一次检查与索引更新之间同时保存时仍可能发生覆盖。请避免在两端同时修改同一份云稿。检测到账号变化会暂停同步，保存本机副本后重新打开 Toy。自动恢复以编辑过程中的本机记录为主，页面关闭通知只做补充。

### 验证范围

`cloud.test.mjs` 用本机模拟服务验证分段、限频、断网、配额、校验和冲突。`toy.mjs` 只在临时测试页面用模拟 SDK 代替远程加载，在隔离浏览器中模拟 App 和 Web，验证单个谱面包的拖放、保存与 Alpha 文件回读。可用 `node tools/web/toy.mjs <解压后的目录>` 复核上传 ZIP。测试只用示例谱和模拟昵称，不连接 B 站。真实 B 站 Web、iOS 和 Android 的加载、授权、分享面板、文件交接、方向与跨设备账号存档仍需在实际 Toy 容器验收。

## 素材

静态资源来自仓库的 `Skin`、`SFX`、`Fonts` 和 `MaiEditor.Resources`。保留 [GPL v3](../../LICENSE)、[来源说明与各组件许可](../../MaiEditor.Resources/THIRD-PARTY-NOTICES.txt)。不打包用户曲谱、音乐或本机配置。

经典和 DX 两套皮肤共用 MajdataViewX 的六张 Slide 判定底图。普通 Slide 只显示底图，Slide Break 按原时序在同尺寸的底图和闪光图之间切换。
