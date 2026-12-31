# 开发历史

## 2027 年 1 月

- [202701010036_release_0_20_0](2027-01/202701010036_release_0_20_0/task.md) · [v0.20.0](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.20.0) 发布叠加流图层、无理检测参数可视化与 Simai 和 VM 实时协作，房间协议升级至 v4。

## 2026 年 12 月

- [202612312328_stream_layers_muri](2026-12/202612312328_stream_layers_muri/task.md) · 编排与演出共用叠加流图层，独显时给时间轴加半透明底色，非独显时在底部展示色带。设置新增 MiaCode 无理检测参数和范围示意。
- [202612291931_simai_vm_sync](2026-12/202612291931_simai_vm_sync/task.md) · 房间协议 v4，支持 Simai 与 VM 同难度协作、实时预览、自动同步和冲突恢复。

- [202612271331_release_0_19_3](2026-12/202612271331_release_0_19_3/task.md) · [v0.19.3](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.19.3) 同头 Slide 可分开拖动，房间协议升级到 v3，修复自动化曲线产生极短拍格导致的曲包导出失败。
- [202612271048_curve_gaps](2026-12/202612271048_curve_gaps/task.md) · 修复自动化曲线的拍格精度问题，兼容旧谱中的极短秒数格。
- [202612270106_release_0_19_2](2026-12/202612270106_release_0_19_2/task.md) · [v0.19.2](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.19.2) 桌面和网页标题统一为 MaiEditor，更新三语版本日志、使用指南和下载入口。
- [202612270036_simai_caret](2026-12/202612270036_simai_caret/task.md) · Simai 时间轴显示编辑位置，支持边缘标签跳转、文字跟随开关与横向滚动。
- [202612270013_banner_transitions](2026-12/202612270013_banner_transitions/task.md) · 按 MiaCode 布局制作动态难度卡，接入三套无声转场并处理细绿边和 BG 黑边。
- [202612270002_touch_muri](2026-12/202612270002_touch_muri/task.md) · 校正 Touch 和长按交接的多押误报，保留叠键和抢判提示。
- [202612262314_muri_difficulty_card](2026-12/202612262314_muri_difficulty_card/task.md) · 校验页新增五类无理警告与关联定位，视频导出可选三秒静音 BG 难度卡，保留原版式精简 README。
- [202612262027_ffmpeg_downloads](2026-12/202612262027_ffmpeg_downloads/task.md) · [v0.19.1](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.19.1) 导出视频增加统计框、离线渲染加速和 ETA，补全 FFmpeg 下载提示。点击左上角返回时可保存或放弃，Setup 自动复制 BG 和 PV。
- [202612261542_preview_mp4](2026-12/202612261542_preview_mp4/task.md) · [v0.19.0](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.19.0) 新增离线预览视频、Design 分流事件和曲线自动化，完善三语界面、Simai 排版和项目目录。

- [202612252137_release_0_18_1](2026-12/202612252137_release_0_18_1/task.md) · [v0.18.1](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.18.1) 发布，圆盘支持圆外起拖，八轨时间轴支持按物件头中心框选。

- [202612252011_note_box_selection](2026-12/202612252011_note_box_selection/task.md) · 圆盘允许从圆周外起拖，时间轴按物件头中心二维框选。

- [202612241744_release_0_18_0](2026-12/202612241744_release_0_18_0/task.md) · [v0.18.0](https://github.com/Small-Miao/MaiMiaoEdit/releases/tag/v0.18.0) 发布，支持从 .osz 和视频新建项目。

- [202612241649_media_project](2026-12/202612241649_media_project/task.md) · 支持从 .osz 或视频创建独立项目，复用节拍、音源与背景，保留音轨前的空档。见[操作说明](../wiki/MaiEditor-功能介绍.md#从曲包或视频新建)。

- [202612232310_main_0_17_1](2026-12/202612232310_main_0_17_1/task.md) · v0.17.1 从 main 发布，支持同时使用 BG 与 PV，明确旧工程与标准谱的交接方式。

- [202612222210_simai_scroll_motion](2026-12/202612222210_simai_scroll_motion/task.md) · 对齐双侧抽屉切页，修复 Simai 与事件列表滚动、分屏圆盘显示和零时长 Hold 正解音。起始页改为新建、打开和最近项目。另见[叠加流交互提案](../wiki/叠加流编辑与特效控制方案.md)（评审稿）。

- [202612222118_release_0_16_0](2026-12/202612222118_release_0_16_0/task.md) · v0.16.0，增加 Simai 试听跟随，补齐八轨细分线，使用 osu!lazer 编辑器的 Aquamarine 色阶。见[配色取舍与技术方案](2026-12/202612222118_release_0_16_0/how.md)。

- [202612221828_editor_ui](2026-12/202612221828_editor_ui/task.md) · 完成桌面和 Web 三阶段界面优化，统一起始页和顶栏，改进演出、校验、聊天、审阅与全屏操作。见 [Gemini 评审与复核](2026-12/202612221828_editor_ui/gemini.md)。

- [202612221506_ui_optimization_plan](2026-12/202612221506_ui_optimization_plan/task.md) · 全界面实机截图诊断，制定统一色彩令牌与三阶段 UI 优化实施方案。

- [202612212045_release_0_15_0](2026-12/202612212045_release_0_15_0/task.md) · 发布 v0.15.0，补充网页版入口、Slide Break 成套贴图、双声道波形及网页界面动画。

- [202612211943_android_alpha](2026-12/202612211943_android_alpha/task.md) · 修复 Android 共享 Alpha 编辑器编译、素材选择及 APK 资源。

- [202612211833_export_timing](2026-12/202612211833_export_timing/task.md) · 大型 Alpha 曲包导出、Web Timing 对拍、设置中的性能监视器与全曲概览优化。

- [202612211747_toy_maiz](2026-12/202612211747_toy_maiz/task.md) · Toy 上传包及配图、跨端 `.maiz` 附件交接、恢复 Debug 音量控制。

- [202612211733_web_noise_clarity](2026-12/202612211733_web_noise_clarity/task.md) · Web 噪域按画布像素叠加，保留噪域外原图。

- [202612211528_web_alpha](2026-12/202612211528_web_alpha/task.md) · 网页版补齐镜头、字幕拖动、Design 属性、滤镜与本机附加媒体，调试启动静音。

- [202612202000_readme_credits](2026-12/202612202000_readme_credits/task.md) · README 增加交流反馈群，Simai Alpha 标注语法作者 Jian04。

- [202612201951_linux_skin_bundle](2026-12/202612201951_linux_skin_bundle/task.md) · 修复 v0.14.1 的 Linux 双皮肤路径检查，v0.14.2 分开检查包内容与窗口启动。

- [202612201940_sd_dx_textures](2026-12/202612201940_sd_dx_textures/task.md) · v0.14.1 切换两套原始贴图，保留 Alpha 皮肤轮廓。

- [202612201920_overview_ticks](2026-12/202612201920_overview_ticks/task.md) · 全曲进度条分区，事件在上、叠加流起点在下，点击和拖动仅定位。

- [202612201906_note_skin_styles](2026-12/202612201906_note_skin_styles/task.md) · 经典与 maimai DX 物件皮肤、即时预览和桌面发布。

- [202612201542_alpha_parity](2026-12/202612201542_alpha_parity/task.md) · v0.14.0 的 Alpha 语法、噪域着色器、物件和演出效果检查。

- [202612201535_design_overlap_timing](2026-12/202612201535_design_overlap_timing/task.md) · 统一 Design 事件轨、重叠选择和 Timing 列表滚动。

- [202612201515_alpha_timeline_glyphs](2026-12/202612201515_alpha_timeline_glyphs/task.md) · 12 种扩展物件的八轨与工具栏图标。

- [202612201522_design_stream_performance](2026-12/202612201522_design_stream_performance/task.md) · 修复大型叠加流谱面切换 Design 卡死。

- [202612201329_minimoon_standard](2026-12/202612201329_minimoon_standard/task.md) · 0.13.1 标准桌面包随附 Minimoon 字体。

- [202612201318_release_zip](2026-12/202612201318_release_zip/task.md) · 标签构建复用与 GitHub Release 双平台 ZIP。

- [202612201305_release_0130](2026-12/202612201305_release_0130/task.md) · 0.13.0 正式版，Windows 与 Linux 双架构便携包、Simai Alpha 和叠加流。

- [202612201150_compose_streams](2026-12/202612201150_compose_streams/task.md) · 叠加流独立编辑、全部预览、紧凑选择器、时间轴节点跳转与 Minimoon 圆心读数。

- [202612200329_simai_alpha](2026-12/202612200329_simai_alpha/task.md) · Simai Alpha 可视化编辑、Design 事件轨、ViewX 预览判定与第三方致谢。

- [202612200201_linux_actions](2026-12/202612200201_linux_actions/task.md) · Linux x64、ARM64 桌面构建、打包及启动检查。

- [202612200112_framework_input](2026-12/202612200112_framework_input/task.md) · Windows 框架移除 OpenTabletDriver，保留系统输入与原版资源。

- [202612200111_touch_art](2026-12/202612200111_touch_art/task.md) · Touch 与 Touch Hold 完整拼合图标、八轨和拖动虚影。

- [202612192347_release_windows_0120](2026-12/202612192347_release_windows_0120/task.md) · 发布 Windows 0.12.0，包含局域网协作、谱面包与审阅。

- [202612192328_simai_grids](2026-12/202612192328_simai_grids/task.md) · 统一 Simai 标准拍格，修复注释拆格并同步谱面包新版。

- [202612192318_desktop_pointer](2026-12/202612192318_desktop_pointer/task.md) · Windows 鼠标沿用系统移动速度，验证窗口与无边框模式。

- [202612192312_finish_slide](2026-12/202612192312_finish_slide/task.md) · 修复协作房间绘制 Slide 重复提交和无法结束。

- [202612192308_review_ghosts](2026-12/202612192308_review_ghosts/task.md) · 审阅中删除项红色描边、半透明填充与新版重叠点选。

- [202612192256_chat_grouping](2026-12/202612192256_chat_grouping/task.md) · 聊天栏和房间面板的连续消息合并、滚动署名与秒级时间。

- [202612192105_portable_chart](2026-12/202612192105_portable_chart/task.md) · Windows 便携谱面包、拖放、可选素材和审阅记录。

- [202612191843_chart_review](2026-12/202612191843_chart_review/task.md) · Review 新版编辑、双盘对照、逐项恢复、批注线程与审阅文件。

- [202612191700_collaborative_editing](2026-12/202612191700_collaborative_editing/task.md) · 局域网协作、素材续传、光标、聊天链接、设置抽屉与回归。

- [202612190053_timeline_lane_drag](2026-12/202612190053_timeline_lane_drag/task.md) · 上方八轨长按换轨、通过音乐重开关联谱面和最近项目音轨恢复。

- [202612182302_editing](2026-12/202612182302_editing/task.md) · Windows 0.11.0，重叠物件轮选、右键菜单、Slide 分段与分支编辑、自定义快捷键和 Note 修饰符。

- [202612152237_repository](2026-12/202612152237_repository/task.md) · Git 仓库、README、GPLv3 许可与 v0.10.0 标签。

- [202612152209_android](2026-12/202612152209_android/task.md) · Android ARM64 测试包、项目导入导出与标准拍格写入，0.10.0。

- [202612151800_sensor_slide](2026-12/202612151800_sensor_slide/task.md) · 触摸区点选、自动滑轨预览和半透明状态着色，0.10.0。

- [202612142337_changelog](2026-12/202612142337_changelog/task.md) · 内置更新日志、0.9.0 Windows 完整包与增量包。

- [202612142319_majdatax_stars](2026-12/202612142319_majdatax_stars/task.md) · 画笔滑型识别、星型同押与 0.8.0 增量包。

- [202612142228_offset](2026-12/202612142228_offset/task.md) · 整谱平移、全局播放校准与 0.6.0 增量更新。

- [202612142110_video_background](2026-12/202612142110_video_background/task.md) · 轻量迭代，PV 背景、Timing 概览和 F5 自动演示统计。

- [202612142041_slide_resize](2026-12/202612142041_slide_resize/task.md) · 轻量迭代，起滑等待、拖尾时长和物件虚影。

- [202612142014_welcome](2026-12/202612142014_welcome/task.md) · 起始页、角色标志、总音量、Slide 轨迹和拍线吸附。

- [202612141828_in_editor_dialogs](2026-12/202612141828_in_editor_dialogs/task.md) · 编辑器内弹窗、Simai 多行编辑和同手线抗锯齿。

- [202612141810_eight_lanes](2026-12/202612141810_eight_lanes/task.md) · 八轨时间轴、逐拍波形、自适应节拍线和滚动边界修复。

- [202612140001_maieditor](2026-12/202612140001_maieditor/task.md) · 独立编辑器、谱面操作、圆盘、播放校准和界面审计。
