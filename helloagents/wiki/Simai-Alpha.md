# Simai Alpha · 桌面开发版

在 **Compose** 画物件，在 **Design** 编排画面，在 **Timing** 管理整张谱面的事件。按 `F5` 可在同一播放位置查看全屏演示。

| 想做什么 | 在哪里操作 |
| --- | --- |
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

## 在圆盘上画物件

1. 进入 **Compose → 扩展物件**。点 D 区放置 D Tap，按住拖动可为 D Hold 或噪域设置长度。
2. 选择 Touch Slide、SlideCode 或绕圆工具，依次点出起点、途经点和终点。也可以从起点拖到下一点。自动模式按落点生成参数，可切换按键、D 键和触摸区。
3. 拖动上方时间轴的启动点或末端，预览等待时间和滑动时长。按 `Backspace` 撤去最后一点，`Esc` 取消草稿，`Enter` 或右键完成。点击下方「完成」也可写入。
4. 选中已有物件，从属性区重新编辑节点。想精确调整文本时可用 `Ctrl + T`。

![在圆盘上点出 Touch Slide 的起点和终点](images/alpha-points.png)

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
- **查看全曲**　下方进度条上沿的色点可跳到 Timing 事件表，重复点击可依次选中同一位置的事件。其余区域仍可拖动定位。青线表示 BPM 变化。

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
