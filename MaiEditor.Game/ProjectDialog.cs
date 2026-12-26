// 空白谱面和两种素材入口共用同一个新建窗口。素材只用于初始化新项目，不改变 Setup 的换曲行为。
using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    void NewDoc()
    {
#if !WEB
        RequireOffline();
#endif
        var d = Popup(Ui.Tr("新建项目"), 704, 544);
        d.Caption(Ui.Tr("从文件新建"), 30, 110, 17, cyan, true);
        d.Button(Ui.Tr("从 .osz 新建"), 30, 135, 314, 48, () => Select(false));
        d.Button(Ui.Tr("从视频新建"), 360, 135, 314, 48, () => Select(true));
        d.Caption(Ui.Tr("读取音频、BPM、偏移和 BG"), 32, 207, 16);
        d.Caption(Ui.Tr("将视频设为 PV，提取音轨作为谱面音乐"), 362, 207, 16);
        d.Caption(Ui.Tr("空白谱面"), 30, 254, 17, cyan, true);
        d.Caption(Ui.Tr("曲名"), 30, 301, 18, bright);
        d.Caption(Ui.Tr("艺术家"), 30, 365, 18, bright);
        d.Caption(Ui.Tr("初始 BPM"), 30, 429, 18, bright);
        DialogField song = null!, artist = null!, tempo = null!;
        d.InitialFocus = song = d.Field("", 166, 279, 508, () => d.Focus(artist), Ui.Tr("未命名谱面"));
        artist = d.Field("", 166, 343, 508, () => d.Focus(tempo), Ui.Tr("选填"));
        tempo = d.Field("120", 166, 407, 508, Create);
        d.Actions(Ui.Tr("创建空白项目"), Create);

        void Select(bool video)
        {
            d.Close();
#if WEB
            Discard(() => Signal("open", video ? "video-project" : "osz"));
#else
            PickProjectSource(video);
#endif
        }

        void Create()
        {
            if (!double.TryParse(tempo.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) ||
                !double.IsFinite(bpm) || bpm is < 1 or > 1000)
                throw new FormatException(Ui.Tr("BPM 范围为 1 至 1000"));
            var text = ProjectTemplate.Create(song.Text, artist.Text);
            text = Document.Set(text, "inote_5", "\n(" + Number(bpm) + "){4},,,,E");
#if WEB
            Discard(() =>
            {
                d.Close();
                if (hasProject && UnsavedWork) Signal("switch", Snapshot(false));
                StartDocument(text, 5, 0, 0, true);
                Signal("new", "");
            });
#else
            var next = new Document();
            next.Change(text);
            if (next.Read().Errors.Count != 0) throw new FormatException(Ui.Tr("请检查初始 BPM"));
            void CreateLocal()
            {
#if !ANDROID
                next = ProjectFolder.Create(importRoot, next);
#endif
                StartDocument(next);
                Remember();
            }
            if (UnsavedWork)
                Confirm(Ui.Tr("放弃未保存的更改？"), title + Ui.Tr("  ·  当前谱面有未保存的内容。"), Ui.Tr("放弃并新建"), CreateLocal, d.Close);
            else
            {
                CreateLocal();
                d.Close();
            }
#endif
        }
    }
}
