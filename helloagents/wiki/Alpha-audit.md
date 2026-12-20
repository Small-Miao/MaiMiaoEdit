# Alpha 兼容性检查 · v0.14.0

[使用指南](Simai-Alpha.md) · [上游源码 82573f7](https://github.com/Jian04/MajdataViewAlpha/tree/82573f7d42c1f7162b7204390387b547f6be7915) · [实机取样版本 v0.6.2](https://github.com/Jian04/MajdataViewAlpha/releases/tag/v0.6.2)

## 范围

桌面编辑器识别 56 类指令。检查使用 [语法表](../../MaiEditor.Core/Alpha/Upstream/AlphaCommandGrammar.cs) 和 [173 条示例](../../MaiEditor.Tests/AlphaTests.cs)，逐条解析、定位到属性面板并验证原值回填。对可拖动的片段另检查调时。像素验证选取有代表性的场景，未逐一录制每个参数组合。

| 分类 | 谱面指令 | 核对内容 |
| --- | --- | --- |
| 时序与出生 | `SV`、`HS`、`SPAWN`、`SPAWNMODE`、`BOUNCE`、`DESTROY`、`FAKE` | 流内拍点与运动、出生位置、反弹、终点和假物件计分 |
| 外观 | `COLOR`、`COLORV`、`SIZE`、`SIZEV`、`ALPHA`、`ALPHAV`、`ANGLE`、`ANGLEV` | 按出生时间与按播放时间的两类过渡，目标优先级与 NULL 恢复 |
| 判定线与背景 | `JLINE`、`JUDGELINE`、`JUDGELINEEXPAND`、`OUTERBRIGHTNESS`、`INNERBRIGHTNESS` | 主线颜色、样式淡出、展开线、内外暗度和移动遮罩 |
| 判定与字幕 | `TEXT`、`SHOWJUDGEINFO`、`SHOWCOMBOINFO`、`SHOWJUDGETEXT`、`COMBODISPLAY` | 字幕索引、打字机、判定文字、左右信息与圆心读数 |
| 媒体 | `AUDIO`、`PVOVERLAY` | 双音轨定位、切换、画面比例、淡入中断与关闭 |
| 镜头 | `MOVE`、`ROTATE`、`ZOOM`、`FLIP`、`SHAKE` | 物件层、背景层与全屏变换，镜像触区和相机偏移 |
| 几何与时间 | `GAUSSIAN`、`RADIALBLUR`、`RIPPLE`、`PIXELATE`、`LENSDISTORT`、`KALEIDOSCOPE`、`SHATTER`、`TRAIL` | 采样坐标、厚度折射、三个历史帧和回拖复原 |
| 调色与合成 | `NEON`、`FLASH`、`BRIGHTNESS`、`SATURATION`、`CONTRAST`、`RAINBOW`、`VIGNETTE`、`GLITCH`、`TVNOISE`、`HUE`、`SPLIT`、`BLOOM`、`INVERT`、`POSTERIZE`、`FADE`、`TINT` | 着色器的处理顺序及叠加，横带位移、分色、霓虹和明暗等实帧采样 |

扩展物件另行检查。D 键、Touch Slide、绕圆、跨触区路径、轨迹继承与噪域使用独立语法。编辑入口和示例见[圆盘工具](Simai-Alpha.md#在圆盘上画物件)。

## 复核记录

- 《ÅMARA》样本含 6,393 条叠加流。Ctrl + T 和解析器对 43,259 条指令的分类相同，Design 按事件类型合并轨道。约 01:20 的 Mine Slide 用于检查导星、灰度、转角与箭头间距。原谱保留中文逗号和结尾诊断。
- 噪域先绘制暖色预警与联合轮廓，再对画面做位移、遮罩膨胀、硬边和柔光合成。合成谱在 0.78 秒和 1.22 秒取样，预警区红绿通道中位数与参考录制相同，生效区相差约一个灰阶。镜像测试覆盖目标触区中心 25 × 25 个像素，原位置无残留。
- 相机抖动按默认频率 18 和强度 1 取样。在 1280 × 800 的 45 个录制帧中，判定圈中心与上游的平均偏差约 0.19 像素，最大约 0.37 像素。
- Windows 本机分别以 Direct3D 11、OpenGL 和 Vulkan 运行画面检查，覆盖 60 项滤镜与遮罩检查和 33 项物件与实谱检查。两种皮肤的切换与回切另增加 2 项。桌面交互检查 237 项，设置抽屉检查 64 项。平台构建与真机图形检查分开记录。

## 如何复测

1. 在仓库根目录运行 `dotnet run --project MaiEditor.Tests -c Release -- --alpha` 检查指令、叠加流、属性、时序和轨迹。
2. 用 Windows 桌面程序参数 `--smoke --window --alpha-audit --alpha-effects` 回读最终画面，检查滤镜、碎裂、局部镜像与内外遮罩。
3. 改用 `--smoke --window --alpha-audit --alpha-render` 检查物件和噪域，也可追加 `--at=80` 和本地谱面路径。窗口结果写入 `MaiEditor.VisualTests`。实谱检查只读文本，复核真实 PV 时需在编辑器里打开曲包。
4. 不追加子模式即可执行整套编辑交互。媒体检查会读取本地 `artifacts/qa-local/TestPV` 的图片、视频和音频。用户曲包、上游检出和录制帧均未随仓库分发。

## 已知差异

- 本项目使用 osu!framework。参考录制与对照源码来自不同版本，字体栅格化、视频解码取帧和皮肤轮廓可能不同。样式 2 和 3 的附加判定图案由编辑器绘制。
- 默认噪点来自程序生成的位移和闪点纹理。可按[噪域说明](Simai-Alpha.md#噪域)使用自己的两张贴图。双盘 Review 保留可选轮廓，完整效果在 Compose、Design 和 F5 生效。
- 审阅包与协作房间仍需另行提供指令引用的附加媒体。导入曲包时请确认图片来源，详见[依赖与风险](arch.md)。
