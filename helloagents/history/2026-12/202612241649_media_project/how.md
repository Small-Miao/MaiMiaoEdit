# 技术设计

## 技术方案

- 新建入口沿用 Ctrl+N 和文件菜单。空白建谱仍可填入元数据。选择来源时检查未保存编辑，默认不播放。
- 使用 ZipArchive 仅读取 .osu 描述和选中难度引用的素材。使用固定输出名 track、bg 和 pv。每个新项目拥有独立目录或浏览器记录。
- 按 osu! [文件规范](https://osu.ppy.sh/wiki/en/Client/File_formats/osu_%28file_format%29)读取 TimingPoints。首个非继承点以秒写入 first，后续按时间差写入 Simai 拍格，不能整分的间隔保留秒数，回读验证。
- 多难度按音频、BG 和有效计时点比较，完全共用时自动建谱。始终询问会增加相同难度的操作，固定取第一份会丢失选择权。
- 使用现有媒体接口和平台解码器在本地提取 PCM，保存 WAV 音轨，保留原始 PV。沿用项目播放时钟和 .maiz 封装。

## 音轨时间

桌面与 Web 读取 MP4 或 MOV 中简单的起始空编辑段。比较实际解出的 PCM 长度，避免解码器已经处理后重复补偿。WebM 由浏览器读取首个声音块的时间戳和编码延时，外部 FFmpeg 使用第一音轨时间，Android 依据解码缓冲区的时间戳写入片头静音。保留原始 PV，不额外播放视频声音。依据 [QuickTime 编辑表](https://developer.apple.com/documentation/quicktime-file-format/edit_list_atom)和 [Matroska 时间戳规则](https://www.matroska.org/technical/notes.html)。

## 安全与性能

只写入本次创建的目录。限制解包、文件名、分块、时长和 PCM 大小。拒绝越界路径、重复归档名、无效时间和无音轨文件。检查选择与完成之间的文档状态，失败清理暂存且保护原件。

## 测试与交付

覆盖普通、变速、偏移、同源和异源难度、无背景、非法文件、无声轨及导出回读。静音执行桌面和浏览器场景，构建受影响的平台。只提交此次修改并核对远端 main，保留当前正式版。
