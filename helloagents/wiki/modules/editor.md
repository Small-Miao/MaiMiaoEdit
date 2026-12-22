# 编辑、预览与验证

网页版按换谱和重载更新时长，时间轴绘制不再按事件扫描全部物件。预览统计共用 PreviewStats，灰度星星和箭头按皮肤亮度绘制。噪域只复用几何、颜色和投影均未变化的遮罩，扰动按谱面时钟逐帧计算。见[同帧对照](../Web.md#同帧对照)。

## 导航、表单与校验

`EditorTheme` 定义共用色板、状态颜色和描边按钮。桌面控件与浏览器共用 osu!lazer 制谱页的 Aquamarine 色阶。起始页和编辑页顶栏使用 `EditorTheme.Menu`，常驻侧栏使用 `EditorTheme.Base`，菜单常态文字为 `EditorTheme.Secondary`。悬停与展开只提亮触发项，关闭后恢复常态。删除与恢复保留单独的警示色。皮肤、谱面指令和玩家自选颜色不受影响。

`EditorNavigation` 用工作区顺序映射原页码。中文页签在宽屏中附带英文名，紧凑视口悬停可查看英文和已绑定的快捷键。F6 只切换编排视图。未完成的拖动、绘图和弹层会拦截切页。全局难度菜单保留审阅版本限制。在 `ProjectFields` 中，左右两栏共 19 个字段沿用同一提交顺序。每次只维护一个原生输入框，按 Tab 切换、按 Esc 取消，离开字段时检查原值是否仍匹配。偏移以秒写入，清空本难度偏移后继续继承通用值。房间中仅房主能修改项目信息。

`MeasureMap` 按变速和拍号计算小节边界。`ChartHealth` 从 `AutoPreview` 的判定时间取每秒计数，长曲最多保留 320 个区间，每个区间记录最密一秒的计数和首判时刻。识别同拍同键、长按重叠、物件超过已载入音轨尾端及无等待滑轨。提示不阻止保存。正文有语法错误时保留上次可播放画面，关闭旧物件跳转。校验页可筛选、逐项定位和切换判定与物件统计。音轨外的提示可在暂停时定位，播放和拖动仍受实际时长约束。

`ChartSyntaxException` 携带难度和正文偏移，保存和导出时通过「跳转并修复」定位到 Simai 分屏，保留当前原文，按实际换行和字符选中错误位置。曲包修补只作用于副本。

## 编辑模式与引导

桌面与 Web 共用 `EditorModes.cs`。本机设置 `EditorMode` 为 0 时显示引导，1 和 2 分别代表 VM 和 Simai。分屏沿用顶部时间轴和底部播放栏，圆盘、背景与 Alpha 画面统一按右侧区域定位。正文编辑经过 `Document` 的同一套历史，拒绝引入其他字段。大谱面在桌面后台解析，切页或保存前提交待处理输入。Web 端通过 `ScriptChanged`、`ScriptHistory` 和 `ScriptLocate` 同步当前文档、难度和光标。

播放时，`SimaiPlayhead` 使用音轨时钟扣除全局偏移，在解析器生成的 `Cell` 列表中二分查找。用原文行起点换算 UTF-16 行列，同押按整格标记，空格取解析器确认的逗号。点击叠加流后先跟随该流，结束后回到主谱。首拍之前、末格之后、输入尚未完成解析或正文有错时隐藏标记。

桌面 `CodeView` 更新独立的行底、色条和当前格标记。Web 只在格变化时发送带面板编号的 `script-playhead`，在已有语法节点上用 `Range` 测量实际字宽。两端都避免改写输入位置。自动滚动只在当前格超出视口时触发，手动滚动或拖选后暂缓跟随。

桌面运行 `MaiEditor.exe --smoke --window --mode-audit`，可检查向导、分屏、输入、试听、跨模式撤销、长谱面切换及更新面板。Web 发布后运行 `node tools/web/modes.mjs`，使用全新浏览器配置验证引导、试听定位、长行滚动和重载。其余浏览器测试预置 VM 模式。

## 桌面更新

`MaiEditor.Game/Updates` 仅供桌面使用。启动器在创建图形宿主前分流更新进程。`ReleaseClient` 查询固定项目最新正式版，按三段版本、平台与架构选择 ZIP，下载到本机应用数据目录的 `MaiEditor/Updates`。先校验大小和 SHA-256，再从临时文件改名。`UpdateArchive` 兼容 Windows 平铺包和 Linux 单层目录包，限制解压大小和条目数，拒绝路径越界、重复文件和链接。

用户明确重启后，`DesktopUpdate` 从校验后的暂存区启动新版辅助进程。两端通过仅当前用户可访问的命名管道核对清单。辅助进程等原程序退出，`UpdateInstaller` 再逐文件备份和替换。新版完成初始化后写入启动标记。替换或启动失败时按相反顺序恢复，恢复不完整时保留备份。运行 `dotnet run --project MaiEditor.Tests -c Release -- --updates` 可用模拟发布信息和临时目录验证下载、解压、文件占用和回滚。

## 调试音量

桌面和 Web 调试及预览沿用用户设置。F10、总音量、分轨音量和试听在调试与发布构建中行为一致。浏览器测试进程单独关闭扬声器输出。

## 浏览器编辑

[网页版](../Web.md) 从 `StudioHost` 启动，鼠标、触摸和键盘进入同一套编辑命令。音符、撤销历史与 Simai 语法分类保留在 C#。Web 端使用 Web Audio 播放及生成波形，绘图层从原始字页、皮肤和图标生成画布。测试脚本 `tools/web/editor.mjs` 会验证示例工程、语法检查、撤销重做及触摸绘制。

网页界面使用 `Motion.cs` 记录当前交互的起止时间。渲染时通过 `SendFrame` 告知浏览器是否仍需下一帧，弹层关闭立即移除点击区域和输入框，淡出仅用绘制指令。起始页、弹窗和设置抽屉响应系统减少动态效果偏好。

桌面和 Web 共用 `InspectorLayout` 的分组与位置索引。内容与资源、空间变换、颜色与过渡曲线均可折叠。检查器支持滚动、横拖数值预览及一次撤销，精确输入沿用原始参数。时值只为以秒表示的参数显示 s，拍格表达式保持原样。演出两侧统计默认关闭，开启时圆盘为侧卡留出间距。

Web Design 由 `Design.cs` 管理分类、搜索、附近事件与多选。`DesignInspector.cs` 使用 `AlphaArgument` 拆分字段，模式切换沿用 `AlphaModes`，替换和移动通过 `AlphaEditing` 校验后提交。字幕与位移手柄共用 `DesignPosition`。拖动时预览临时谱面，松开只写入一次，取消恢复原谱。撤销或重新解析后按位置、音符流和指令重新绑定选中项。移动和删除媒体开始事件时联动已配对的结束事件。

圆盘工具与右键菜单基于 `DiscPointer` 处理镜头变换，时间轴和侧栏保留屏幕坐标。浏览器回归 `tools/web/alpha.mjs` 覆盖字幕拖动、多选、属性修改、镜头命中、本机素材和降级显示。滤镜测试卡和同谱对照的命令见[渲染测试](../Web.md#同帧对照)。

网页的 Review 与桌面共用差异计算、并排绘制、标记和讨论逻辑。浏览器通过 `Projects` 区分原文件写回、本机工作副本、审阅包和未完成的输入。恢复时使用 `Document.Recover` 保留上次保存的文本。`tools/web/storage.mjs` 在临时浏览器的私有文件系统测试写回、外部修改、另存、曲包往返、回复、恢复和配额不足。

Toy 的菜单沿用编辑器原有位置，云存档和分享使用弹窗。项目页通用谱师和七个独立谱师字段用浏览器输入层回填昵称，仅在主动点击时申请资料权限，等待期间若字段或文本已变更则忽略回填。分享图由 `RenderPreview` 单独提交到画布，生成时省略本地曲名，分享前由用户确认。云端只接收启用同步的项目已保存谱面，不会随按键上传。

## 密集谱面性能测试

在仓库根目录运行 Release 构建。将路径换成本地谱面的 `maidata.txt`，时间以毫秒计。连续播放测试从同目录加载 `track.mp3` 和背景，静音运行，依次采样 Compose 和 F5 各四秒。

```powershell
dotnet run --project MaiEditor.Tests -c Release -- --perf "D:/chart/maidata.txt"
dotnet run --project MaiEditor.Desktop -c Release -- --smoke --window --perf-audit "D:/chart/maidata.txt" 137000
dotnet run --project MaiEditor.Desktop -c Release -- --smoke --window --perf-audit "D:/chart/maidata.txt" 135000 --live
```

桌面报告写入 `MaiEditor.VisualTests/performance/result.txt`。固定时间步测试预热 24 帧，再按 17 毫秒步长采样 90 帧，统计更新线程耗时和分配量。加上 `--live` 后，报告绘制线程帧间隔、平均帧率和超过 16.67 毫秒的次数。比较两次结果时保持窗口尺寸、刷新率和播放位置一致。

`NoteWindow` 按物件出现时间与结束时间分块，切换谱面或预览流速后重建。对于可能多次进出圆盘的动画，交给 Alpha 采样器逐帧判断。时间轴保留各分支的拾取序号，`SlideRuns` 只合并连续且轨迹、时序和样式一致的大组分支。验证时同时检查反向跳转、长按尾部、重合分支选择和总判定数。

## 物件皮肤

设置抽屉的两项互斥选择写入 `Settings.DxSkin`，旧配置默认为经典。DX 使用本项目的几何绘制与现有皮肤，不附带街机原版素材。入口在 `Canvas.Skin`，位置、判定和播放时钟共用。内置贴图、Hold 三片和 Review 轮廓分别按风格缓存。谱面给出的自定义贴图直接走曲包缓存。

用 `--smoke --window --settings-audit` 测试抽屉切换、序列化和回切，再用 `--smoke --window --alpha-audit --alpha-render` 检查同一时刻的五种继承物件。

## Alpha 显示与资源

[语法、渲染与检查记录](../Alpha-audit.md) 列出了本次对照的对象、证据和范围。

`AlphaScreen` 为渐变段保存默认值权重和固定项，按时刻二分检索。判定线关闭时沿用最后一个可见样式，主线、附层和展开线分别着色。打字机为每个字幕索引缓存最近一段文字的字素边界。

`AlphaMedia` 在切片时记录前一画面的实际亮度，交叉淡入中途切换或回拖时均可重建。主背景仅在叠加层就绪后衰减。图片和视频在更新本帧半径后统一布局，默认高度为半径的 2.25 倍。普通谱面维持原有缩放。白像素在框架纹理图集中的坐标范围很小，内外暗度遮罩直接按最终屏幕坐标和半径绘制。

## Alpha 画面合成

`AlphaScene` 只对仅音符的镜像变换物件层和位移。全屏镜像在 `AlphaSurface` 完成噪域合成后对整幅画面采样，拾取点以相同的像素坐标轴反射。残影预热窗为 0.5 秒，播放推进五帧后轮换三个历史帧。换谱和回拖会重建状态。

`GlassGeometry` 使用固定种子 6173、66 个站点和共享边生成带正背面及厚边的玻璃网格。`GlassMap` 在渲染线程按需建立带深度的两张图，将坐标拆成 16 位保存，反射和透射各用 8 位。暂停时复用参数相同的结果。`sh_AlphaScreen.fs` 先处理屏幕坐标、采样、残影与折射，再处理调色、光圈、闪光和染色。

用桌面程序参数 `--smoke --window --alpha-audit --alpha-effects` 验证。检查读取最终画面，覆盖移位方向、分色、轴向模糊、叠加次序、三种碎裂阶段、噪域镜像及回拖。独立测试窗口在 Windows 的 Direct3D 11、OpenGL 和 Vulkan 上各通过 60 项，其中包括本地皮肤的双通道读取、遮罩跟随与默认纹理回退。

`AlphaShake` 在标准改进噪声的两个固定切片上预计算梯度，采用 [Ken Perlin 的算法](https://cs.nyu.edu/~perlin/noise/) 和 [Unity 的归一化取值](https://discussions.unity.com/t/mathf-perlinnoise-returns-values-outside-the-0-1-range/1640920)。对齐 `ScreenEffectController` 的采样点、相位与方向，用 1280 × 800 的 MajdataViewAlpha v0.6.2 合成录制实测判定圈中心。默认频率 18、强度 1，从 0.5 秒起按 30 fps 采样 45 帧，平均偏差约 0.19 像素，最大约 0.37 像素。断言保留坐标，不提交视频或曲包。

## 继承轨迹的动画时钟

`AlphaPlayback.AnimationBirth` 按上游 `NoteDrop` 初始速度 7、同流轨道、触摸预警或环形出生距离计算过渡起点。只有动画 HS 使用积分生成的专用曲线。缓存按物件索引，显示和位移仍从原始拍点开始。实时属性以指令时刻计时。独立 `tapline` 解析为空时回退至物件的完整透明度轨。

窗口回归同时验证引导线开关、叠加的专用透明度与恢复，数值测试以参考录制中 74 像素与 54 像素的同一个 Tap 作比例约束。

## Alpha 噪域

`NoiseField` 按 SampleScene 的 33 个感应器中心构建区域，按流过滤并合并同区连续跨度。预警按 Touch 运动进度取值，样式只读取 `blockarea` 对应轨道。选择优先最近开始的物件，预警阶段优先下一个物件。

`NoiseWarnings` 在物件图层用相加混合绘制预警网格、白闪和联合轮廓。`NoiseMask` 在输出的八分之一分辨率按像素中心投影，样式沿四邻域外推八格。渲染线程中的 `NoiseCompositor` 依次处理位移、种子、逐圈扩张与合成，结果用于后续残影和全屏滤镜。遮罩和中间帧只在使用时分配。默认纹理采用固定种子。启动时若应用目录下同时存在有效的 `Skin/NoiseZone/BlockNoise1.png` 与 `PointNoise.png`，只以 PNG 解码器读取首帧。两张图的红色通道按左下原点写入同一纹理的 R 和 G 分量。闪点图使用 2 × 2 最近邻采样。

`NoiseTests` 覆盖边界、脉冲、邻域、叠加流、样式和镜像。桌面 `--smoke --window --alpha-audit --alpha-render` 在最终帧检查预警、生效硬边、回拖、清除、移动与旋转。谱面写法见[噪域](../Simai-Alpha.md#噪域)。

## Design 轨道和 Timing 滚动

`AlphaClip.Key` 只给 Design 分行用，统一 ALPHA、ANGLE、SIZE、COLOR 及其实时变体。命令、对象、图层和流号保留在各自的词元中。每轨按起点排序，取结束时间的前缀最大值做二分，避免漏掉从左侧延伸到窗口内的长事件。靠近的起点共用一个标记和选区描边，命中测试保留各自的起止点。选择与悬停复用同一组候选，列表预览只改变描边。

装饰侧栏不参与指针输入。Timing 列表使用窗口坐标处理整块滚轮区域，手动滚动暂停控制点的自动定位，点击跟随或切换谱面时恢复。示例见 [重叠选择](../Simai-Alpha.md#在同一轨道上挑选事件)。可用 `--smoke --window --alpha-audit --design-input` 和 `--design-stress` 分别检查窗口输入与大量叠加流。

## 重叠选择与右键操作

TimelinePicking 以词元、操作类型和分支序号区分 Tap、星头、起滑时间、Hold 尾点与滑轨尾点。重叠候选按同一帧的轨道与屏幕距离排序，微小移动保留候选顺序。按下先锁定选中目标，松开时单击轮选。横向位移达到 4 个逻辑像素后不会再轮选。Alt 优先手柄，Ctrl 增减选择。悬停列表、右键切换和按下共用同一组候选。

EditorPopup 在原生控件上方处理鼠标与键盘，EditorContextMenu 根据物件、空白处或段落提供命令。拖动期间右键取消，绘制期间右键完成。变换的虚影只用于显示。Codec.MapNote 按 Simai 词元映射端点、V 折返点与方向，保留 C 区及计时括号。D、E 区在正上方起算，跨半圆旋转时校正弧线符号。Edits.InsertGroup 先合并已有拍格，再拆分非拍格，批量操作一次写入文档。

时间轴使用 `AlphaStroke.ToolFor` 按解析结果匹配扩展物件。噪域与轨迹继承优先，专用轨迹形状优先于通用 Touch Slide 和 D 键。扩展抽屉、八轨、参照与拖动预览共用 12 张按工具缓存的蒙版，Break、EX 和同押仍有状态提示。选取菜单使用工具名称，普通物件的分类及触摸图案保持原样。

## 时间轴锁时换轨

时间轴细分线统一从 `NoteTracks.Top` 画到 `NoteTracks.Bottom`，小节首拍额外延伸到标尺。颜色和线宽按 `BeatStyle` 计算。圆盘节拍环仍使用原来的亮度权重。Web 的 `motion.mjs` 同时检查白、红、蓝三种线的绘制坐标。

DragPreview 在物件头按下时记录界面时钟。直接横移 4 个逻辑像素锁定调时，短暂纵移只取消轮选。时间轴每帧及输入事件都检查 300 毫秒的长按阈值，满足后进入换轨。重叠候选行使用行内按下位置作为起点。Hold 尾点、Slide 起滑点和尾点始终走原时长逻辑。

用 NoteTracks.At 定位目标轨，以抓取物件的起始轨为基准，预览和提交共用 Edits.Transform。整组保留相对位置、时值、修饰符和轨迹。C 区按第八轨显示，单独抓取不换轨，混选时仍留在圆心。退出轨道、回原轨或取消时不新增撤销项。使用 `--smoke --window --edit-audit` 验证真实输入队列中的选取、手势和撤销。

## 已有 Slide 的草稿

SlideEditor 保存原物件、当前词元、分支、段落和每条路径的计时模式。SlideEditing 与 SlideWorkspace 负责圆盘、工具和侧栏。草稿的撤销与重做独立于 Document。确认前保持原文不动。当前段支持拖动、复制、插入、拆分、删除和更换滑型。连接无效时原草稿不变，明确选择新滑型后重试。各分支共用星头，反向操作须保证其他分支的起点合法。

共用时长在末段保留一个时间括号，按几何长度估算各段拍数。逐段模式下每段单独记录时长，插入普通段默认为一拍，复制时保留来源时间。拆分按路径长度和进入时的拍格分配，整体改长保持原有时间比例。网格不足以容纳全部段时优先保留总时间并确保各段为正。滑轨 Break、Mine 独立于星头标志。

## 操作与快捷键

Shortcuts 以命令名保存偏离默认值的绑定。空字符串表示解除绑定。ShortcutDialog 只在点击保存时写回 Settings.Shortcuts、HoverDelay 和 InvertWheel。起始页、顶栏、右键与侧栏共用命令定义。弹窗、文字编辑、绘制、拖动和 Slide 草稿优先接收各自的输入。默认 Ctrl+K 打开快捷键面板。支持按分类、命令或组合键过滤，滚动浏览，全部重置前二次确认。11 个 Note 修饰符集中在专用分类。B 与 Alt+B 分别控制星头和滑轨，普通多选跳过不支持的物件。

圆盘和右键放置通过 Codec.SupportsFlag 筛选当前物件可用的标记。PlacementModifiers 分别记录星头和滑轨，转换物件使用独立副本。编辑既有 Slide 时，滑轨修饰仅作用于当前分支。反向编辑 S/Z 形应保持原滑型，镜像操作才交换 S 与 Z。

在 Windows 运行 `MaiEditor.exe --smoke --window --edit-audit` 可在测试进程内向框架发送按键和鼠标事件，诊断与截图位于 `MaiEditor.VisualTests/editing`。测试使用合成的重叠词元，不写入本机配置或用户谱面。命令行回归程序接受外部曲包，并检验双重翻转、分支往返和整谱粘贴后的时序与内容。

## Android 与拍格导出

Android 工程链接共享编辑器，排除桌面文件选择器及其专用回归入口。MainActivity 按运行时目录解包皮肤和音效，六个 Alpha 着色器作为程序集资源加载。MobileFiles 通过系统文档选择器读取用户选择的文件，MobileAlpha 复用离线包的格式、文件头和大小校验。切换谱面、难度或面板后，先前的选材回调不会改写当前谱面。详见 [Android 使用与构建](../Android.md)。

`Codec.Parse` 记录注释外的逗号位置，`Edits.Insert` 和 `InsertGroup` 据此拆分、续写拍格。Timing 在保持绝对时间时一次拼接所有补丁，和物件插入共用 `Codec.StandardizeGaps`。每个逗号前只有最后一条拍格指令生效。转换时按当前格的 BPM 匹配标准细分，优先使用短的单一拍格，长间隔可以拆成大拍与余拍。删除 E 前无效的秒数指令。

单格换算误差上限 0.000001 毫秒，每个间隔最多展开 128 格。单难度达到 60,000 格后停止扩格。复解析后核对物件、流速、起止时间、变速点与尾部空拍。累计差异达到 0.0001 毫秒时回退原文。转换保留元数据、注释和方括号内的时长。语法未完成的难度不转换。只有文件保存成功才回写文档快照，支持撤销格式化。

## 更新日志

只有起始页的手动入口调用 ShowChangelog，升级后不会自动弹出更新日志。ChangelogView 在现有 EditorDialog 栈中打开，使用 osu! 的 `OverlayColourScheme.Aquamarine` 配色、ChangelogB 图标、Headers/changelog.jpg、OsuScrollContainer 与 OsuSpriteText。详情页显示期间保留列表实例。Esc 由当前浮层的 Back 回调处理，其他对话框沿用原来的关闭行为。

MaiEditor.Core 将 helloagents/CHANGELOG.md 编译为内置资源。每次发版在开头写入 `## 版本号 · yyyy-MM-dd`，用 `### 分类` 和 `- 条目` 记录改动。首条高亮，未发布段落不显示。同步更新 Directory.Build.props。自动测试检查最新版本与程序集一致、版本唯一、分类和空记录。桌面测试参数为 `--smoke --changelog-audit --window`，覆盖起始页入口、编辑器隐藏入口、列表滚动、版本切换、返回与未保存内容保护。

## 启动与项目导航

不带项目路径启动时，在 osu!framework 内播放约 1.55 秒的圆环扩散、标志缩放和标题淡入。起始页使用独立遮罩阻断编辑输入。Starlight 和 Orbit 分别引导标准制谱和 Alpha 演出，后者使用 Simai 项目嵌入的示例。打开、另存和保存成功后记录最近项目，最多八项，一页四项。以绝对路径忽略大小写去重，记录曲名、艺术家、时间、难度位图和可选的 72 × 72 封面缩略图。复用已加载的图片生成像素，打开起始页不会重新扫描目录。桌面版将这些信息写入本地应用数据目录下的 `MaiEditor/recent.json`。只移除历史记录，不删除原谱面。示例和界面测试不会写入项目列表。

通过文件菜单返回时暂停播放，保留编辑状态。新建项目可设置曲名、艺术家和初始 BPM。打开其他项目、新建、打开示例或恢复副本前检查当前谱面的未保存更改。

ProjectHistory.Resolve 在确认替换之前解析一次 ProjectSource。选择音乐时按同目录 maidata.txt、majdata.txt、同音轨最近记录的顺序匹配，显式音乐优先。选择谱面时先尝试 recent.json 的可选 AudioFile，再查标准 track 文件。旧版记录、无效关联或丢失的音频仍可打开谱面。每次成功打开和保存时更新关联，绝对路径只留在本地。Setup 换曲直接调用 ChangeTrack，独立于文档打开流程。

用 `--smoke --window --audio-audit "<曲包目录>/track.mp3"` 在包含 maidata.txt 和 bg.png 的测试曲包上执行。会在临时目录复制音频，验证新建、默认保存位置、重开、最近项目、别名、脏文档确认及单独换曲。测试结束后移除本次临时文件，源曲包保持只读。

音频总线通过 Audio.AddAdjustment 设置共享增益，F10 静音时保留原始总音量。Master 与 Muted 写入 studio.json，默认总音量为 100%。界面音、节拍器、音乐和打击音均受此增益控制，保持原来的分轨设置。

## 圆盘

`TouchArtwork` 按 MajdataView 的方向布置四片与中心点。Touch 从正上方开始每 90° 放一片，同押使用黄色贴图。Touch Hold 从右上角开始按橙、黄、绿、蓝顺时针排列。两个工具栏与时间轴用静态间距，圆盘按命中时间收拢，Touch Hold 的进度贴图由着色器从十二点方向顺时针填充，拖动虚影复用完整图形。

判定半径统一归一化为 1。A、B、D、E 各 8 区和中心 C 共 33 区。参考图的扇形、折线与菱形边界由 Sensor 生成，同一多边形用于命中和绘制，间隙取最近区域。普通无媒体的编排和分屏以最深灰绿为底，演出、媒体合成与全屏使用黑底。触区悬停为薄荷绿，选中为金色，触发时闪白。

BeatStyle 根据 Osu_Miao 的 BindableBeatDivisor 和 OsuColour 给时间轴与圆盘统一配色。整拍为白色，二分为红色，四分为浅蓝，八分为黄色，十六分为深紫。三分、六分与十二分分别为紫、金黄与深橙。五、七、九分使用浅绿。1/12 网格中第六格按 1/2 拍显示红色。

节拍线使用 osu!framework 的 CircularProgress，从圆心出发并于拍点到达外圈。自适应模式按一拍半计算扩散时长，限制在 620 至 1150 ms。自动选用当前细分的约数，并按相邻圆环的半径间隔抑制密集线条。经过 BPM 变化时，按区间累加位移。跟随流速模式按物件流速计算扩散时间。整拍和首拍均为白色，黄色对应 1/8 细分。亮度为 0 至 100%，线宽为 0.5 至 6 个逻辑像素。设置存入本地应用数据目录 MaiEditor/studio.json。

SlideDraft 独立保存正在绘制的起点时间、各段和 V 拐点，确认后一次写入。新建或转换 Slide 时，右键、回车和完成按钮共用 `FinishSlide`。房间操作入队后立即结束本次绘制，释放手势对回执的阻塞。校验或发送未成功时保留草稿，追加已有分段仍然暂存在 `SlideEditor`。节点修改仅更新目标词元，保持并行分支和时值。曲线通过标准 Simai 形状表达。预览根据预制体采样点插值。Hold 将端帽和中段分别绘制，Touch Hold 的外框按时长填充。

EACH 连线使用独立的 CircularProgress 控件池，根据起点和终点选择最短圆弧，位于传感器上方和物件下方。相同键位不画线，跨第八轨与第一轨时按圆周取短弧。线宽 2 个逻辑像素，保持原来的透明度和速度。

## 编辑器内弹窗

EditorDialog 管理舞台上的模态层。输入、文件、覆盖、放弃修改和退出确认均使用同一套遮罩和操作按钮。文件夹浏览支持切换驱动器、新建目录、完整路径输入、格式过滤和连续滚动。Ctrl+L 定位路径，Ctrl+F 筛选文件名。默认隐藏点文件和隐藏属性项，可切换显示。侧栏列最近曲包目录，列表复用可见行并显示大小与修改日期。目录加载结果按请求版本更新，防止快速切换后被旧请求覆盖。

SimaiSyntax 按视口范围扫描并复用未修改的前缀，使用 AlphaCommandGrammar、AlphaCommandBoundary 和 EditorDirectiveScanner 区分指令、字幕、注释、流和方向符。SimaiCompletion 的命令模板来自 AlphaCommandExamples。超过 32768 个字符时，空闲 180 毫秒后在后台解析不可变文本，窗口只接收最新修订。撤销、定位、保存和本地关闭前同步未完成的修改。桌面测试可运行 `--smoke --window --alpha-audit --alpha-text`，可另附一份含 Alpha 指令的大谱面路径。

SimaiDialog 可直接编辑当前难度。SimaiBuffer 维护换行、光标、选区、查找和替换。文本点击按字符位置定位物件，输入后同步文档，语法有误时保留上一次可预览的物件并提示错误。保存时检查语法。关闭文本弹窗保留当前修改，撤销通过文档历史完成。

CodeView 在鼠标按下时定位光标，在松开时接收左键 Click，让框架将焦点保留在正文。输入事件只在取得焦点时订阅，失焦时解除。窗口测试 `--alpha-text` 检查单击后输入、连续定位、拖选删除和撤销。从查找框切回正文后，测试用框架的模拟输入法确认候选，确保只插入一次文字且不多插换行。

## 触摸区点选 Slide

TouchRoute 读取 SlideBrush 的合法路径模板，按 33 区的命中规则生成途经序列。起点和终点使用 A 区。可跳过一个途经区，按越过的区数和长度给候选排序。直连优先直线或短弧。扇形需按顺序通过中心和左右两翼，不能与其他段连用。相同的候选表控制点击、颜色和预览。浅绿与浅红的填色不透明度分别约为 11% 和 9%，已选区域与悬停的可选区域约为 14%。文字和边界单独绘制。模式只在 Compose 的 Slide 工具中显示，播放或进入 F5 时隐藏，不改动原有触摸区及编号设置。

TouchDrawing 记录未确认的途经点和已完成段，Backspace 可恢复上一段结束前的途经点。Enter 或右键采用当前推荐并通过 SlideDraft 一次提交。仅悬停的淡色预览不写入谱面。测试使用 `--smoke --zone-audit --window` 检查命中、连段、预览、撤销及用户设置。

## 画笔识别与同押星型

画笔在起笔时锁定拍点。SlideBrush 把圆盘坐标换算到单位圆，按弧长取 49 点，与 Geometry 生成的同起终点路径计算均方根误差并计入长度差。短弧与等价方向去重。扇形需经过盘心并覆盖两翼。松笔只改变 SlideDraft，候选切换只替换最后一段，确认后经 Codec 验证再一次提交。自由形状需分段拟合。

同拍按 [cimai 的同押计数](https://github.com/re-poem/cimai/blob/74893a8dd649b2ca0b707579f0e244370da96782/src/chart_parser.c#L688-L720) 分别计算可打头和非地雷分支。星头按 [MajdataViewX 加载逻辑](https://github.com/re-poem/MajdataViewX/blob/64f515d57ebeed535a277612a87d62344f5f58a2/Assets/Scripts/Managers/NoteManager.Loader.cs#L254-L278) 汇集同键轨迹，按总长度和总时长计算旋转。滑轨与引导星遵循 [SlideData 配色](https://github.com/re-poem/MajdataViewX/blob/64f515d57ebeed535a277612a87d62344f5f58a2/Assets/Scripts/Notes/NoteDatas/SlideData.cs#L146-L191)。沿用原编辑器 ! 和 ? 隐藏头的语义。地雷 m 在现有皮肤上以紫色标识，自动演示不计分、不触发自动打击音。此次仅覆盖星型相关扩展。

桌面验收使用 `--smoke --star-audit --window`，检查黄星引导、画笔续画、切换候选、撤销和星型预设。标准回归包含各起点扇形、变速笔迹、滑轨时长编辑和同押判断。

## Slide 与圆盘吸附

除扇形外，箭头方向按相邻采样点的切线与贴图朝左的基准方向计算。轨迹先于引导星绘制。SlideFrame 按滑过时间淡出尾迹和终点星星，设置存入 StarTrail 和 StarLinger。视觉延长不改变谱面时间、轨道尾端和打击音。

按节拍编辑时，一格等于当前 BPM 的一拍除以时间轴细分。四分之一拍细分时，六格写作 16:6。常规一拍等待使用隐式等待，随 BPM 变化。非一拍的起滑等待按当前拍格换算为秒，使用 Simai 的双井号写法，之后修改 BPM 时该显式等待保持绝对时间。毫秒方式保留输入值。SlideTiming 只更改指定分支和对应时值。Hold 的跨变速点跨度无法整格表示时保留实际秒数。

圆环绘制和命中共用同一组可见半径及时间。仅在 Compose 的 Tap、Hold 工具中吸附，选择容差内最近的显示圆环。横向拖动仍可改变 Hold 长度。专项验证可使用 --smoke --slide-audit --screen。

## 谱面整体 Offset 与本机校准

Setup 和 Timing 页面均有「谱面整体 Offset」。平移量默认按毫秒解析，也可输入带 s 或「秒」后缀的秒数，正值延后，负值提前。全部难度模式同时平移 first 和已有的 first_1 到 first_7，各难度相对时间差不变。未显式设置偏移的难度继续继承 first。仅当前难度模式只设置该难度的覆盖值。操作在内存中一次提交，Ctrl + Z 可一次撤销，Ctrl + S 才写入谱面。首拍对齐播放线以当前难度起始时间为基准计算平移量。

全局播放 Offset 以整数毫秒保存到本机设置，范围为 −1000 至 1000。以音轨时间减去此值驱动打击音、节拍器、圆盘及自动演示计数。旧版的画面微调继续单独生效，正值只提前画面。波形、音轨、PV、输入时间和循环区间使用原始音乐时间。可用 --smoke --offset-audit --window 加真实谱面路径验证平移、撤销和本机偏移。

## 背景视频

谱面目录优先查找 pv.mp4、mv.mp4 和 bg.mp4。文件选择器还接受 m4v、webm、mkv、mov、avi，实际播放取决于内置解码器。视频和图片分别保留显示开关，视频默认启用。Setup 可切换同目录封面与视频，铺满模式、背景开关和暗度位于设置。不复制媒体，不在 maidata.txt 中嵌入外部路径。

ChartVideo 使用 osu!framework 的 VideoDecoder 解码画面，沿用 Video 着色器并传入视频色彩转换矩阵。以音轨时钟取帧，暂停时保持画面，反向微调或跨区定位时清空待显示帧并从目标前少量时间取帧。解码失败时尝试背景图片。触摸区在视频上用半透明黑底。

参考本地 MajdataView 的 Assets/Scripts/UI/BGManager.cs 和 Assets/Scenes/SampleScene.unity。背景精灵宽度为 10.8，横向缩放 1.1626，判定半径 4.8。默认 PV 宽度为判定圈直径的 1.307925 倍，高度按源宽高比计算。保留文件本身的黑边。可用 --smoke --video-audit --window 加谱面路径验证同步，另加 --pv-frame 会在 21.6992 秒抓取等比例画面和无界面的原尺寸画面。

## 第三方致谢

桌面起始页底部可打开「第三方致谢」。复制链接只向本机剪贴板写入选中的项目地址。完整声明读取程序目录中的 `THIRD-PARTY-NOTICES.txt`，按 Esc 先返回来源列表，再回到起始页。窗口用例验证显示、滚动与返回。

## Simai Alpha 与预览判定

`Geometry` 的触区路径使用直线模板中的箭头间距，并在转折点读取入射切线。默认 Mine 箭头按 `TouchSlideSensorRoute` 分区消退。普通借轨走 `AlphaPlayback.CarrierAt`，移动进度使用所属流的 Slide SV，Hold 长度另按 Hold 速度曲线积分。触摸瓣、中心和时间圈由 `TouchParts` 统一绘制。星形和描边读取所选皮肤的原图，保留谱面指定的自定义图片轮廓。可用 `--smoke --window --alpha-audit --alpha-render` 检查，附加 `--at=80` 和本地 maidata.txt 路径可只读校验指定秒数。

[操作指南](../Simai-Alpha.md)包含可直接粘贴的谱例。普通谱面使用原来的 Simai 读写路径。AlphaReader 记录流、原始命令区间、物件和指令。Compose 的扩展工具由点选和拖动生成文本，Design 时间轴只排列演出片段。Timing 管理物件规则、变速、拍号与区段。对话、拖动和多选操作使用编辑器的撤销栈。

`PreviewIndicatorsVisible` 在 Design、Simai 分屏和 F5 中启用，审阅时始终关闭。编排的可视化视图隐藏判定与命中动画。按设置创建默认显示状态，再按谱面覆盖判定面板、进度面板、判定文字和圆心读数。选择 Default 恢复本机设置。关闭文字不影响 Hit、烟花、物件引导线的独立开关。

`ComposeStreams` 在多流谱面默认使用「全部」。`chart` 始终持有整份解析结果，`EditMap` 在单流模式复用对应物件及源位置，`GridFor` 让全部模式下的拖动和时长操作使用原流 BPM。主谱或叠加流单独试听时，参照先绘制，不占用命中、轨道行高或音效。Design、审阅和 F5 使用整谱。解析器记录每个流的续写位置，避免空流、尾注或省略末尾逗号时写出边界。协作按流校验回读后的物件编号。

Design 从主谱或叠加流的变速记录直接查找事件 BPM。AlphaReader 按流号连续写入副流拍格与变速点，每个流内时间递增。同拍多次变速沿用最后一条，副流没有独立 BPM 时按流起点的原文位置向主谱继承。仅在需要编辑网格时提取该流的拍格。附近事件跟随播放头二分定位，滚动和返回复用已排好的轨道。

桌面窗口检查使用 `--smoke --window --alpha-audit --design-stress`，默认生成 6,393 条流。追加本地 `maidata.txt` 路径可以只读检查多流、多轨谱面。报告在 `MaiEditor.VisualTests/design-stress/result.txt`，检查实际切页、全量事件、滚动和返回，计时包含窗口调度。

`StreamBrowser` 打开时按音符起止区间到播放头的距离排序，同距按流编号，空流使用流起点。列表最多复用六行，数字筛选优先完全匹配，其次前缀匹配。滚动、查找和排序只改变列表，显式选择后才进入目标流。事件属性也使用这套列表，写入目标仅允许主谱或一条具体流。普通弹出菜单只在首次打开时淡入。长列表滚动时重新绑定可见行，属性面板只在页码实际变化时替换字段区，Design 的附近事件随播放头更新文字与动作。

### Alpha 伴随工程与多流合并引擎

`MaiEditor.Simai/Alpha/Project/` 实现伴随工程（`maidata.mme`）与标准 Simai Alpha 编译管线，桌面与 Web 共享同一核心并通过源生成 `AlphaProjectJsonContext` 支持 AOT / 裁剪发布：

- `AlphaProject` 与 `CompanionStore` 按难度保存具名图层、单音内联覆盖（`AlphaNoteOverrides`）、配对状态区间（`AlphaSpanClip`）、自动化曲线（`AlphaAutomationCurve`）、图案生成器（`AlphaPatternBlock`）和工程演出宏（`AlphaMacroPreset`）。保存时原子写入 `maidata.txt` 与 `maidata.mme`，重开时比对 `compiledSha256` 并在外部改动时弹出三向同步提示。
- `AlphaStreamMerger` 提供 L1 手动合流（跨 BPM 时长重写 + 状态与流内同押 `isEachInStream` 冲突检测）、L2 四级自动打包（纯全局流回收 + 安全 `Type-Lift` + 同态并发合并 + 含飞行窗口 `[Birth, End]` 与 `SPAWNMODE*Once` 防护的区间图着色打包 + 脏通道最小复位屏障 + 紧凑跳格防逗号爆炸）与逆向 `ExtractToStream`。
- `AlphaCompiler`、`AlphaDecompiler`、`AlphaPlusSyntax` 与 `EquivalenceVerifier` 构成完整编译/反编译与语义等价校验门禁；任何编译或合并输出均需通过 `AlphaPlayback` 逐物件采样核对。
- UI 侧由 `AlphaCompanion`、`AlphaInspectorExtras`（24 种缓动实时曲线矩阵 / 定向目标芯片 / 实时态与过渡切换）、`AlphaGizmos`（旋转/缩放/对称轴/出生终点环/抖动矢量手柄）、`AlphaAutomationLane`（可展开折线轨）、`AlphaClip`（`PairedSpan` 起止配对）及 `ExtensionPlacement`（噪域笔刷与扫圈预设）共同提供。回归测试见 `MaiEditor.Tests/AlphaProjectTests.cs`。

`ComboFont` 通过框架的 `ITexturedGlyphLookupStore` 和 `TextBuilder` 为两行读数复用单张图集。数字等宽，标题和标点保留自然间距。透明边距防止缩小时采样相邻字形。圆心标题与数值的浅灰描边和黑色投影共用字形，整体位于物件、滑轨和命中特效下方。Windows 使用 GDI+，Linux 使用 SkiaSharp。按程序目录、用户数据目录的 `Fonts/Minimoon.ttf` 和系统同名字体顺序加载。找不到时保持 osu! 内置字库。仓库跟踪原始 `Fonts/Minimoon.ttf`，Windows 和 Linux 桌面构建均复制至同一相对路径，构建时可通过 `MinimoonFile` 指定源路径。字体随程序发布，保持独立署名，不写入曲包。

`Judgement` 和 `HitAnimation` 按 [re-poem/MajdataViewX 9c7100c](https://github.com/re-poem/MajdataViewX/tree/9c7100c32705f99f05a55cf36e1e036afb2d1844/Assets/StreamingAssets/Skin) 的关键帧和预制体计算判定锚点、缩放、闪烁与透明度。感谢 [minepig](https://github.com/Minepig) 和 MajdataViewX 团队，烟花来自青山散人。普通命中用六边形，Break 用星形并按 0.9 倍速播放。Touch 与 Touch Hold 使用触摸光圈，长按粒子每 100 毫秒一轮。Slide 仅在末段按直线、圆弧、扇形及方向显示。每个触区和按键仅保留最近一次命中，分支末端独立。触区位置跟随编辑器几何，以便对齐 Alpha 轨迹与自定义半径。

桌面程序使用 `Skin/sd`（经典）与 `Skin/dx`（maimai DX）两套皮肤，各 126 张。两套中的六张 Slide 末端判定底图均沿用 MajdataViewX 原图。直线和圆弧为 410×140，扇形为 668×200，与各自的闪光帧同尺寸。普通 Slide 与 Slide Break 共用底图，Break 仅按原时序切换闪光图。谱面指定的贴图优先。内置资源由 `SkinPath` 按套装和名称查找，DX 缺图时沿用 sd。两套均缺失的 Mine、引导线和命中特效从 `Skin/MajdataViewX` 补齐，最后兼容旧版平铺目录。Break Touch 中心点与 Break 判定文字分别映射到 `touch_point_break.png` 与 `judge_text_break.png`。原图、Hold 切片与审阅轮廓按实际文件路径缓存，切换不会混用。Alpha 的着色器保留原图轮廓，只按谱面处理物件颜色、灰度和进度等效果。

`tools/ImportViewXSkin.ps1 -Source <本地检出目录> -VerifyOnly` 对比 203 张 Skin 和 8 张 Hit 贴图。同名且内容相同的 79 张沿用 Skin/sd 原图，其余 132 张位于 Skin/MajdataViewX。Guide_ 前缀用于区分指引线与普通滑轨文件名。上游没有普通 Mine Touch Hold 独立边框，默认复用普通边框。运行 `--smoke --window --alpha-audit` 可检查页面隔离、开关、回拖、判定贴图、特效和变体。

## 底部概览和 F5

上方标尺的 `GroupMarkers` 二分定位可见窗口的第一个事件，再按缩放合并过近的节点。普通事件圆点和流起点菱形各自保留命中区。单流直接调用 `ChooseStream`，同组多条流交给流选择器。Timing 的事件列表可逐条选择同拍事件。

桌面和 Web 共用 `PaintSummaryTicks`，将 `AlphaTimeline.Tokens` 的原始时间分别投影到两行纹理。普通事件画在横线上方，叠加流起点在下方。同像素的线可以自然重叠，两个区域互不覆盖。仅在标记来源、音轨时长或实际像素宽度变化时重新上传。概览没有事件命中区，点击和拖动只按指针位置定位。白色播放头最后绘制，A/B 循环行为不变。Web 通过 `summaryTexture` 以最近邻方式绘制上下两行，`tools/web/alpha.mjs` 核对同拍投影、复用与时长、宽度和换曲后的刷新。

`NoteTracks.TimingChanges` 在同一时刻取最后一条 BPM 声明，仅在 BPM 发生变化时在横线上方绘制较长的青线。首个基准、重复 BPM、普通物件及循环区间均不画标记。

AutoPreview 按谱面建立累计判定表，按当前时间二分查询。Hold 和 Touch Hold 在结束时计数，Slide 星头计一次，隐藏头跳过，每条分支独立在终点结算。Break 单独统计，假物件、噪域、地雷和纯展示轨迹不计入。F5 左下显示自动 Critical Perfect、其余判定与 Fast/Late，以及当前曲名、难度和 BPM。时码放在底部控制条。`PreviewBar` 使用界面时钟，移动或轻触唤醒，静止两秒淡出，拖动进度时常显。除对拍固定原速外，可循环切换四档速度。右下显示物件进度和 AUTO 模式。FiNALE 和 DELUXE 参照 MajdataView 的 ObjectCounter.cs，基本权重依次为 Tap 1、Hold 2、Slide 3、Touch 1、Break 5，FiNALE 的 Break 额外加 100 分，DELUXE 的 Break 全部完成额外加 1 个百分点。此处为自动演示的累计数据，不记录玩家成绩。

## 拖动预览与星星两端

拖动物件头时按选区最早时间吸附，组内相对时间不变。跨 BPM 预览按新时点重新解析拍值。拖 Hold 尾端时以吸附后的结束时刻计算长度。时间轴原位置保留，青色虚影和提示显示预期结果。圆盘在物件可见时叠加位置、轨迹或引导星。拖动时暂停播放并固定缩放，普通单击仍支持自动定位。预览不修改文档，鼠标松开时提交一次，Esc 或右键丢弃预览。

Slide 按分支分行绘制虚线。左端竖线调整从星头到起滑的等待，最短零拍，终点同步平移。保留原滑动时间、独立 BPM 和其他分支。右端圆点按物件起始 BPM 和当前节拍细分调整时长，最短一格。独立计时只改末段，共用时值改整条。手柄与物件头重叠可按 Alt 优先选手柄，包括零等待。选择或 Slide 工具可按 Shift 横拖圆盘引导星修改所属分支的时长。只有星形外观的 Tap 没有轨迹手柄。

运行 --smoke --slide-audit --screen 可验证起滑、末段时长、Hold、分支取消、组移动、圆盘拖动、跨 BPM 及撤销。生成 slide-delay、slide-resize、hold-ghost、move-ghost 等截图。

## 八轨时间轴

NoteTracks 统一标尺、轨高、编号和鼠标坐标。Tap、Hold、星星和 Slide 对应起始键，A、B、D、E 取编号，C 对应第 8 轨。同轨同拍时纵向分开，拖尾命中限制在所在轨。不同音轨不改变谱面文本。参考 MajdataEdit/MainWindowCore.cs 的 DrawWave 和 SimaiProcess.cs 的 startPosition。

谱面重载时由 NoteTracks.Layout 排序并计算同拍同轨物件的纵坐标和行高。连续播放时，时间轴、波形和命中换算共用该帧的时钟快照。可用 --smoke --boundary --window 加谱面路径测试。该模式只在内存中用 17021.73913043482 ms 的第六轨 Tap 检查从画面外滚入后能否命中，结果写到 MaiEditor.VisualTests/boundary.txt。

## 音频和校准

音轨时钟驱动预览。SoundSchedule 按 1 毫秒内同类事件合并，分别处理判定音、EX、Break、长按尾音、烟花和轨迹音。暂停、定位和换曲时清除活动通道。Music 和 SFX 独立调整。Timing 使用 Osu_Miao 的 WaveformComparisonDisplay 和框架 WaveformGraph，每行显示 300 ms 波形，视觉偏移量为 20 ms。原版悬停、点击锁定与控制点偏移时的过渡动画沿用音轨时钟，节拍器在拍点过中线，支持重拍音与暂停归位。

### 音频 BPM 分析

Timing 页面打开 BpmDialog。后台读取当前 Waveform，按音轨时长与波形点数的比例截取整曲或有效 A/B 区间，生成 5 ms 帧。BpmAnalyzer 提取双声道峰值、低频与高频的上升沿，在 60–240 BPM 内比较一至四拍自相关，再用多拍峰值细化周期。短于 4 秒、起音过少或周期不明显时不提供应用操作。

分析开始时记录目标控制点，关闭弹窗会取消任务。确认时检查音轨与谱面仍一致，沿用 SetTempo、调整已有物件设置与文档撤销。运行桌面入口并传入 `--smoke --window --bpm-audit` 可用内置示例验证取消、区间分析、控制点定位和撤销，结果位于 `MaiEditor.VisualTests/bpm`。

Web 使用 `waveform.js` 读取解码后的左右声道。参考桌面的 WaveformGraph，按约 1 ms 记录峰值，每 1024 帧计算低、中、高频能量，再按整轨像素位置和缩放应用高斯平滑。主时间轴在 `NoteTracks.Top` 下方的八轨范围绘制，滚动时复用当前窗口及两侧的图像。主时间轴和对拍窗口都保留 20 ms 显示偏移。浏览器解码采样率、谱窗和抗锯齿可能使颜色和边缘与桌面略有差异。

Web 的 `Timing.cs` 以选中控制点为波形基准，每拍推进一行，缓存不超过 16 行。横移浏览可锁定相对偏移。`TickAudio` 使用播放时间、拍号、细分和全局校准计算跨拍，避开谱面已有的时钟音。估算速度复用 `BpmAnalyzer` 的 5 ms 输入帧，按用户选中的整曲或循环区间处理。`tools/web/timing.mjs` 验证整拍边界、锁定、变速、按键、短区间、冲突拒绝与撤销。

## 设置与光标

`Settings.PerformanceMonitor` 按 0、1、2 保存关闭、简洁、详细三档。桌面绑定框架 `FrameStatistics`，Web 的 `FrameMonitor` 使用真实 `requestAnimationFrame` 和绘制过程计时，不单独请求刷新。详细模式绘制最近 120 帧，同时记录动画回调的最长间隔与 .NET 托管堆。关闭时释放图表及历史缓冲，切换档位不重建音效队列。此项保留在本机，Toy 不上传。

`SettingsDrawer` 覆盖整个窗口并压暗未占用区域。左侧目录通过滚动容器的实际布局定位，等待首帧测量完成再处理跳转。目录和内容均接收滚轮。右侧 `SpeedPreview` 根据流速设置独立预演。Timing 仅在该页面启用节拍器，退出、切换或进入 F5 时停止。Windows 可以从设置切回系统指针。[桌面框架](../arch.md#windows-框架与输入) 保留系统鼠标、触摸和 SDL3 笔输入，应用不再启动 OpenTabletDriver 或直接访问其设备。桌面初始化时关闭 [MouseHandler.UseRelativeMode](https://github.com/ppy/osu-framework/blob/932a5529e34eb8a0f993d51f3c3d501faf921055/osu.Framework/Input/Handlers/Mouse/MouseHandler.cs#L168-L192)，使系统指针和自绘光标都使用窗口绝对坐标。指针位置只做一次舞台坐标转换，光标大小和点击动画仅缩放图像。`EditorCursor` 和协作者位置各自渲染，均不参与命中检测。

## 协作与聊天

`RoomEditing` 将现有物件操作转换为事务，`RoomSession` 把房主回执和远端更新送回框架更新线程。手势期间保存目标编号和版本，同一条 Slide 按整个物件占用。成员可独立切换难度与播放位置。`RoomChatDrawer` 由 F8 呼出，支持拖动高度、保留输入、显示未读和跳转到物件。分享链接包含难度、物件编号和原时间，找不到物件时只跳转到当初的时间。

底部抽屉、右侧停靠和房间面板共用 `ConversationView`。`DockChat` 保存停靠偏好。停靠面板可切换属性、聊天和链接，底栏保留播放与未读入口。跨难度物件链接用难度色点和文字标明跳转目标，切换难度时只重建受影响的链接行。它从可见消息中按本地日期、自然分钟和成员编号判断分组。聊天记录保持每条消息的序号，物件与审阅链接各自处理点击，未读仍逐条统计。滚动时补全顶部可见消息的时间与作者，历史裁剪后按保留消息的位置恢复阅读进度。

## Review

`ChartComparison` 按难度匹配原稿和正在编辑的文档。`ReviewOutline` 按贴图可见轮廓绘制新增、变更和已删除物件。`NoteHighlight` 将轮廓和填充分开，删除项的贴图沿用原淡入淡出并乘以 0.3。单盘在新版下先绘制删除提示，再清空该层的命中和引导星。双盘仅原稿保留删除项的定位与批注。`ReviewList` 仅创建可见行。并排视图标注原稿只读与新版权限。还原按钮与试听分开，本地还原后可在 5 秒内点击快捷撤销，文档、谱面、审阅对象或权限变化立即失效。房间内沿用协作事务。按住 Tab 查看原稿，切换并排时两盘共用音频和播放时钟。Ctrl+Alt+M 从当前物件或时间发起讨论。`ReviewStorage` 单独保存批注及两版内容，房间内通过聊天分享经过明确确认的静态版本。

## 导入与导出

文件菜单或 Ctrl+Shift+E 打开 `PackageExport`。导出快照保留所有难度，不清除当前修改状态。`ChartPackage` 先核对原始审阅与正文，交由 `PackageChart` 校验各难度。仅按解析记录的分格位置规范逗号，主谱以完整分格结束且唯一错误为缺 E 时只在副本中补齐。秒数分拍沿用 `Document.ExportText`，审阅新版跟随包内正文，原稿逐字保留。若展开后超出谱面包容量，使用已通过校验的原文。`PackageImport` 将窗口单文件拖放、打开菜单和命令行参数统一交给后台导入，询问是否加载素材。导入时恢复交接难度和时间，异步音轨准备好后应用最后一次定位。重开导入目录内的 `maidata.txt` 时，使用磁盘正文和同目录的审阅原稿、批注。其他文件不会自动附加该审阅。操作步骤见[协作与审阅](../协作与审阅.md)。

`AlphaPackage.References` 从当前正文中解析各难度的有效资源引用，不按目录枚举。桌面通过 `AlphaAssets.Resolve` 查找本地文件，Web 从已选择的附件中匹配。两端默认勾选可用附件，桌面在协作房间内默认不勾选。版本 2 按受限相对路径、数量、类型、大小、文件头和摘要校验附件，与主素材目标冲突时拒绝覆盖。Toy 入口统一限制文件选择、拖放、审阅及另存操作为 `.maiz`。

`ParseLimits` 分别限制离线包的主格、叠加格、音符和事件。`Sheet.GuardSource` 与 `ReviewTransfer` 保留房间原有限制。导入检查和解包只在全文相同的前提下复用解析结果，媒体仍逐个校验。Web 在媒体解码期间暂存一个当前难度，最长 60 秒，打开时同时核对全文和难度。原文无需规范化时可复用本次导入的附件引用，切换工程即释放。

## 验证范围

Windows 桌面回放使用 `--smoke --window` 加一项参数。`--settings-audit` 检查性能档位、跳转、滚动与光标，`--room-audit` 检查协作和聊天，`--review-audit` 检查审阅，`--package-audit` 检查谱面包交接、分格修复与错误定位。谱面包测试可追加 `--package-video 路径` 和 `--package-demo 路径`。`MaiEditor.Tests` 可用 `--rooms`、`--review`、`--package` 分别执行回归，`--room-load 1800` 运行本机四人半小时模拟。

真实曲目《系ぎて》的五个难度分别解析出 336、535、652、1127、1323 个谱面词元，每个难度有 18 个 BPM 控制点。测试包含临时文件保存回读、其余难度文本比对和原文件 SHA-256 复核。界面审计覆盖 2560×1440 无边框与 1280×800 窗口。音效测试验证调度和采样加载，不能代替实际声卡延迟测量。
