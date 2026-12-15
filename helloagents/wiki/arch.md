# 架构和来源

Windows 由 MaiEditor.Desktop 启动 osu!framework。Android 由 MaiEditor.Android 的 AndroidGameActivity 启动，复用编辑器与谱面工程，使用 Android 图形接口与系统文档选择器。MaiEditor.Game 组合 Osu_Miao 控件与自绘时间轴、属性栏及圆盘。编辑器对话框由框架内的 OverlayContainer 绘制。文件列表在后台读取，编辑命令和界面更新由框架更新线程处理。多行谱面编辑通过 TextInputSource 接收文本和输入法结果。项目保留 Windows Desktop 引用以使用 System.Drawing。

MaiEditor.Core 提供毫秒时钟模型、音效事件、节拍和预览速度计算。MaiEditor.Simai 负责文档、时值和局部编辑。MaiEditor.Rulesets.Mai 提供分区与轨迹几何。轨迹数据在构建时嵌入程序集。

## 启动资源

MaiEditor.Resources/MaiEditor.png 根据用户提供的猫耳角色设计。浅色卷发、青绿色眼睛和蓝色蝴蝶结沿用参考图，金色星星与音符呼应 Slide 和音乐。MaiEditor.ico 包含 16 至 256 像素的七种尺寸。Windows 应用程序和框架窗口使用 ICO，欢迎页及菜单栏使用 PNG。

## 来源和边界

- 固定 Osu_Miao b7f24628dbf275bd6cec6dbf4c7f4101a690df62。移入菜单、侧栏、字体、按钮、节拍器和波形比较等组件。适配层直接使用 Simai 计时和文档。
- [MajdataView](https://github.com/LingFeng-bbben/MajdataView/tree/5786452b45647eb15229ad601dab959288c0d88a) 的 SlidePrefab 通过 tools/ReadSlideGeometry.ps1 提取为 SlideGeometry.json，保留上游 GPL v3 文本。音效事件设计参考 [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit/blob/963812b6ec3e023360993f50fbbd7f51e9de9180/SoundEffect.cs)。
- 固定 ppy.osu.Framework 2026.1117.0、ppy.osu.Game.Resources 2026.1112.1、SixLabors.ImageSharp 3.1.12。NuGet 对 ImageSharp 报出 NU1902 和 NU1903。背景转码后上传纹理。升级依赖和对外分发前需核对许可及安全公告。

## 兼容范围

当前覆盖标准多难度、BPM、时间格、秒数与等待、常用修饰符、HS、分支及连段。文本模型保留未改动的字段。不保证所有第三方扩展、音画延迟、动画和 osu! 编辑设置完全一致。拍号作为编辑器内的拍线与重拍提示，未写入 Simai。视频背景未验证逐帧同步。
