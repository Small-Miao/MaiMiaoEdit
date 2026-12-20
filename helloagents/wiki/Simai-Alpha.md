# Simai Alpha · 桌面版 0.13.1

在 **Compose** 画物件，在 **Design** 编排画面，在 **Timing** 管理整张谱面的事件。按 `F5` 可在同一播放位置查看全屏演示。

| 想做什么 | 在哪里操作 |
| --- | --- |
| 完整显示多流谱面，单独编辑或试听 | **Compose → 全部**，选择主谱或任一叠加流 |
| 放置 D 键、Touch Slide、绕圆或噪域 | **Compose → 扩展物件** |
| 修改已有轨迹的节点 | 选中扩展物件，打开 **编辑节点** |
| 设计字幕、滤镜、显示状态和媒体 | **Design** 左侧选工具，在上方时间轴编排 |
| 定位或管理变速、物件规则、拍号和片段 | **Timing → 谱面事件** |
| 更换主背景或视频 | **Setup** |
| 调整暗度、节奏线、触区、流速和判定默认值 | **设置** |
| 直接编辑选中难度的谱面文本 | `Ctrl + T` |

## 让判定按演出需要出现

**只有 Design 和 F5 显示判定。** Compose 播放、选点或拖动物件时都不显示判定文字、连击和两侧统计。Timing 可编辑指令，回到 Design 或进入 F5 即可看效果。Design 沿用左下角时钟，F5 隐藏左侧判定后仍保留时间。

在 **设置 → 预览判定** 设定本机默认值。切到 **Design → 显示**，定位到目标拍，点选以下工具。显示开关可选 `True`、`False`、`Default`。后者恢复本机设置。前三个开关可以拖动片段末端调节渐变长度。

| 工具 | 示例 | 影响范围 |
| --- | --- | --- |
| 判定信息 | `<SHOWJUDGEINFO*(False,4:1)>` | 左侧各级判定、Fast 和 Late 在一拍内淡出 |
| 连击信息 | `<SHOWCOMBOINFO*(False)>` | 隐藏右侧分类进度、总数、模式和达成率 |
| 判定文字 | `<SHOWJUDGETEXT*(True)>` | 打开按键、触摸、长按结束和 Slide 末端的判定贴图 |
| 圆心显示 | `<COMBODISPLAY*(Combo)>` | 切换圆心读数，与左右统计各自独立 |

新配置的圆心默认显示 `Combo` 连击，第一颗音符命中前留空。选择 `Score` 或 `DxScore` 查看经典或 DX 分数。`Achievement`、`AccDown`、`DxAcc`、`DxAccDown` 显示两种达成率及其倒扣形式。`CScore`、`CScoreDownDeDeluxe` 显示换算分数和倒扣分数。`None` 关闭，`Default` 恢复本机选项。圆心模式在事件起点切换。

Design 和 F5 的圆心标题与数字支持 [Minimoon](https://www.dafont.com/minimoon.font)（Blazej Gradziel，仅限个人免费使用）。圆心文字使用浅灰描边与深色投影。物件覆盖文字，星星的镂空处仍可看到下层读数。标准包已随附 `Fonts/Minimoon.ttf`，无需系统安装。缺少该文件时，编辑器会依次查找当前用户的 MaiEditor 字体目录和系统字体，找不到就沿用内置字体。Compose 隐藏判定及圆心读数。

![Design 的显示轨道、圆心选项与判定预览](images/alpha-indicators.png)

### 试一段谱

新建空白难度，按 `Ctrl + T`，用下面的片段作为难度正文。切到 Design，从头播放。起初圆心显示连击，右侧统计隐藏。第 5 拍左侧统计开始淡出，第 9 拍显示 DX 达成率，末段恢复本机设置。

```text
(120){4}
<SHOWJUDGEINFO*(True)><SHOWCOMBOINFO*(False)><SHOWJUDGETEXT*(True)><COMBODISPLAY*(Combo)>
1,2b,3d,A4,
<SHOWJUDGEINFO*(False,4:1)>5h[4:1],6,7-3[4:1],,
<SHOWCOMBOINFO*(True,4:1)><COMBODISPLAY*(DxAcc)>C,2,3b,4,
<SHOWJUDGEINFO*(Default)><SHOWCOMBOINFO*(Default)><SHOWJUDGETEXT*(Default)><COMBODISPLAY*(Default)>5,6,7,8,E
```

在 **设置 → 预览判定** 中可独立切换 **物件引导线**、**Hit 打击特效** 和 **烟花**。彩色引导线跟随音符移动，可独立于圆盘节拍线关闭。关闭判定文字后，仍可看见命中的六边形、Break 星形、触摸星圈和长按光环。烟花由带 `f` 的物件触发。命中和 Slide 末端的动画按谱面时钟播放，暂停时停在当前帧。贴图与时序来自 [re-poem/MajdataViewX](https://github.com/re-poem/MajdataViewX/tree/9c7100c32705f99f05a55cf36e1e036afb2d1844/Assets/StreamingAssets/Skin)，感谢 [minepig](https://github.com/Minepig) 与上游团队，烟花特效来自青山散人。

![F5 自动预览的普通命中、Break、Touch 与连击](images/alpha-hit.png)

按 AUTO 演示统计。普通物件按命中时刻结算，Hold 与 Touch Hold 在尾端结算。星头和滑动分开计数，一条连续轨迹仅在末段结算，多分支分别结算。假物件、噪域与纯展示轨迹不增加连击。暂停、回拖和区间循环都按当前时间重新取值。

## 单独编辑一条叠加流

打开带叠加流的谱面，点 **Compose** 左上方曲名下的 **全部**。顶部固定「全部」「主谱」「+ 新建」，底下最多显示六条流。

- **看见了流起点**　单击上方时间轴或下方进度条上的菱形，即可进入该流并定位到起点。若同一标记合并了多条流，选择器只列出这些流。普通事件用圆点表示，和流起点同拍时仍可分别点击。
- **知道位置**　将播放头移到目标段落，再打开列表。「附近」优先列出此刻正在经过的 Hold 和 Slide，以及距离最近的音符。横条表示该流首音到尾音在整首歌里的位置，白线是播放头。空流按起点排列。
- **知道流号**　直接键入数字。输入 `3` 会先列出第 3 条，再列出 30、31 等。继续输入 `1`，按 `Enter` 切到第 31 条。用 `↑` `↓` 选行，`Esc` 清除筛选，再按一次关闭。点「编号」或按 `Tab` 切换排序。
- **看见了目标物件**　在「全部」里右键物件，点 **只编辑此流**。重叠物件可按「主谱」或 `#流号` 区分。切换后选中原物件。单独编辑时可在选择器底部点 **定位到流起点**。

![用六个可见行浏览 32 条流](images/alpha-stream-menu.png)

![时间轴菱形与普通事件圆点，同拍两条流显示合并提示](images/alpha-stream-markers.png)

| 选择 | 圆盘、时间轴与打击音 | 写入位置 |
| --- | --- | --- |
| 全部 | 完整显示并试听所有流，已有物件都可以选 | 新增及粘贴写入主谱，移动已有物件保留原流 |
| 主谱 | 主谱可选、可试听 | 主谱 |
| 叠加流 1、2… | 只有当前流可选、可试听 | 当前流，按它自己的 BPM 吸附 |

在 **Design** 或 **Timing** 里点事件属性的「音符流」，也能直接输入流号选择目标。如果事件早于目标流的起点，移动时会对齐流起点。Design 可按 `Ctrl + Z` 撤销，Timing 的草稿点「应用」后写入。

点 **+ 叠加流** 或 **+ 新建**，在当前主谱拍格建立空流并直接进入编辑。也可以从 **Timing → 谱面事件** 选中叠加流，点 **编辑此流**。

- 在「全部」中选一个物件，点右侧属性中的所属流即可单独编辑，并保留选中。切换音符流不会重写谱面。
- 单流模式下点 **参照**，可以淡显或隐藏其他流。淡显物件不接受点击、拖动、框选或全选。放置、拖尾、改轨、修饰符、Slide 分段和扩展工具沿用标准操作。
- 可以拖过原有结尾，起点之前无法写入。需要更早的起点时，在 **Timing → 谱面事件** 中选中流，定位到目标拍后点 **移至当前拍**。
- **Design** 和 **F5** 始终预览完整谱面。返回 Compose 会恢复原来的流选择。`Ctrl + T` 打开当前难度的完整文本，`Ctrl + S` 保存整份谱面。

![选中一条叠加流，圆盘与时间轴淡显其他流](images/alpha-stream.png)

下面的谱例让三个 1 键音符在同一拍重叠。分别切换主谱和两条叠加流，可单独拖动其中任意一个。

```text
(120){4}8,
@*{8}(240)1,2h[4:2],4-8[4:1], *@
@{8}1,5,6h[4:2],7,
1,3b,C,4,5,6,7,8,,E
```

## 在圆盘上画物件

1. 进入 **Compose → 扩展物件**。点 D 区放置 D Tap，按住拖动可为 D Hold 或噪域设置长度。
2. 选择 Touch Slide、SlideCode 或绕圆工具，依次点出起点、途经点和终点。也可以从起点拖到下一点。自动模式按落点生成参数，可切换按键、D 键和触摸区。
3. 拖动上方时间轴的启动点或末端，预览等待时间和滑动时长。按 `Backspace` 撤去最后一点，`Esc` 取消草稿，`Enter` 或右键完成。点击下方「完成」也可写入。
4. 选中已有物件，从属性区重新编辑节点。想精确调整文本时可用 `Ctrl + T`。

八轨和左侧工具使用相同的图标。薄荷色的菱形、分槽菱形和四角星对应 D Tap、D Hold、D Slide。红色波形表示噪域，紫色链环表示轨迹继承。D 区 Touch（如 `D1`）保留花瓣，和半键 `1d` 分开。重叠时悬停可查看名称与原文。

![八轨、扩展工具与重叠分行](images/alpha-timeline-icons.png)

| 类别 | 例子 |
| --- | --- |
| D 键、长按和轨迹 | `1d`、`1dh[4:1]`、`1d-5d[4:1]` |
| Touch Slide 与自由路径 | `A1-E5[4:1]`、`1A3B5K7[4:1]` |
| 绕圆、反向环和多圈弧线 | `1P85[4:1]`、`3rq7[4:1]`、`A1>>B4[4:1]` |
| 噪域、轨迹继承与半径 | `XD1[4:1]`、`1~[5-7[8:1]]`、`A1~[2.8]` |
| 单物件贴图 | `1~[skins/head.png]` |

## 在时间轴上编排演出

- **添加**　先定位，再点击左侧工具。事件直接放到吸附拍上，右侧可改颜色、数值、状态和时长。内外侧暗度使用 0 到 1 的数值。
- **移动和调长**　拖动片段本体改变起点，拖动可调整时长的片段右端改变长度。**设置 → 编辑器 → 拖动提示** 可选拍数或时间码。
- **画面定位**　直接拖动字幕或位移十字。字幕的正 Y 向下，位移的正 Y 向上。可在右侧继续精调。
- **多选**　按住 `Shift` 点选或取消事件。拖动选中组可保留相对间距。右键菜单支持剪切、复制、粘贴到此拍、复制一份和删除。`Ctrl + D` 把副本接在所选片段之后，`Ctrl + Z` 撤销。
- **查看全曲**　下方进度条上沿的菱形切换到叠加流，圆点跳到 Timing 事件表，重复点击可依次选中同一位置的事件。其余区域仍可拖动定位。青线表示 BPM 变化。

![在 Design 的字幕和滤镜轨道上按 Shift 多选并打开右键菜单](images/alpha-timeline.png)

## 谱面事件与资源

**Timing → 谱面事件** 可按类型和关键词筛选事件，按时间和音符流查找。支持拍号 `@3/4`、区段着色 `@AB01EF`、重置 `@NULL`、`@start` 和 `@end` 片段标记。副流与主谱保留各自的拍格和变速。

| 分组 | 常用指令 |
| --- | --- |
| 物件规则与速度 | `SV`、`HS`、`SPAWN`、`SPAWNMODE`、`DESTROY`、`BOUNCE`、`FAKE` |
| 外观 | `COLOR`、`SIZE`、`ALPHA`、`ANGLE` 及其带 `V` 的实时形式 |
| 显示 | `JLINE`、`JUDGELINE`、`JUDGELINEEXPAND`、`INNERBRIGHTNESS`、`OUTERBRIGHTNESS` 和上表四条显示指令 |
| 滤镜 | `MOVE`、`ZOOM`、`ROTATE`、`FLIP`、`GLITCH`、`INVERT`、`BLOOM` 等 |
| 媒体 | `TEXT`、`AUDIO`、`PVOVERLAY` |

先保存谱面，把贴图、字体、附加音轨和叠加视频放进曲包目录或其子目录。使用相对路径，例如 `<AUDIO*(True,sound.ogg)>`、`<PVOVERLAY*(True,video/intro.mp4,8:1)>`。以 `False` 结束媒体。主 PV 的音频保持静音。超出曲包的路径、网址和符号链接不作为资源加载。

分享时请一并提供有权分发的附加文件，并保留目录结构。现有 `.maiz` 和协作房间按选定的主音乐、背景与 PV 传输，尚不自动收集 Alpha 指令引用的额外文件。旧版本编辑器可能无法解析扩展谱面。

本版以 [MajdataViewAlpha 82573f7](https://github.com/Jian04/MajdataViewAlpha/tree/82573f7d42c1f7162b7204390387b547f6be7915) 为参照。显示分组参考 [DisplayTimelineController](https://github.com/Jian04/MajdataViewAlpha/blob/82573f7d42c1f7162b7204390387b547f6be7915/Assets/Scripts/UI/DisplayTimelineController.cs#L670-L695)，计分和圆心读数参考 [ObjectCounter](https://github.com/Jian04/MajdataViewAlpha/blob/82573f7d42c1f7162b7204390387b547f6be7915/Assets/Scripts/UI/ObjectCounter.cs#L929-L969)。预览使用 osu!framework 与 MaiEditor 皮肤。滤镜、字体和视频帧的视觉效果可能与 Unity 预览有差异。
