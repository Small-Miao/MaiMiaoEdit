#if !ANDROID
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void ShowCredits()
    {
        if (welcome == null || modal) return;
        var d = Popup(Ui.Tr("第三方致谢"), 846, 692);
        int y = 83;
        void Source(string name, string contribution, string url)
        {
            d.Caption(name, 32, y + 17, 19, bright, true);
            d.Caption(contribution, 32, y + 41, 15).MaxWidth = 640;
            d.Button(Ui.Tr("复制链接"), 692, y + 8, 124, 42, () =>
            {
                roomClipboard.SetText(url);
                d.Status.Text = Ui.Tr("链接已复制");
            });
            d.Card.Add(Block(32, y + 57, 784, 1, muted, .17f));
            y += 58;
        }
        Source("re-poem/MajdataViewX  ·  9c7100c", Ui.Tr("判定与命中特效  ·  minepig 和 MajdataViewX 团队  ·  烟花  青山散人"),
            "https://github.com/re-poem/MajdataViewX");
        Source("Jian04/MajdataViewAlpha  ·  82573f7", Ui.Tr("Simai Alpha 语法、轨迹与演出时间轴"),
            "https://github.com/Jian04/MajdataViewAlpha");
        Source("Team-MiaCode/MiaCode  ·  5af1192", Ui.Tr("无理检测规则、难度卡布局与入场时序"),
            "https://github.com/Team-MiaCode/MiaCode");
        Source("CiRCLE   /   PRiSM   /   UNiVERSE", Ui.Tr("视频转场素材  ·  哔哩哔哩 UID 270027147"),
            "https://space.bilibili.com/270027147");
        Source("MajdataView", Ui.Tr("滑轨几何、物件运动和背景视频布局"), "https://github.com/LingFeng-bbben/MajdataView");
        Source("MajdataEdit", Ui.Tr("音效事件与播放时序"), "https://github.com/LingFeng-bbben/MajdataEdit");
        Source("osu!  ·  ppy Pty Ltd", Ui.Tr("编辑器交互、控件、字体与界面资源"), "https://github.com/ppy/osu");
        Source("osu!framework  ·  ppy Pty Ltd", Ui.Tr("桌面应用框架、图形、输入和音频"), "https://github.com/ppy/osu-framework");
        Source("Minimoon  ·  Blazej Gradziel", Ui.Tr("圆心字体  ·  仅限个人免费使用"), "https://www.dafont.com/minimoon.font");
        d.Button(Ui.Tr("完整声明"), 512, 617, 148, 46, ShowNotices);
        d.Button(Ui.Tr("关闭"), 672, 617, 144, 46, d.Close, true);
        d.Submit = d.Close;
    }

    void ShowNotices()
    {
        // 展示发布目录里的原文，避免另行维护一份许可文字。
        string file = Path.Combine(AssetRoot, "THIRD-PARTY-NOTICES.txt");
        var lines = File.ReadAllLines(file);
        var d = Popup(Ui.Tr("第三方来源与授权范围"), 946, 738);
        var scroll = new OsuScrollContainer { Position = new(26, 83), Size = new(898, 566) };
        var content = new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y, Direction = FillDirection.Vertical,
            Padding = new MarginPadding { Left = 6, Top = 12, Right = 28, Bottom = 28 }, Spacing = new(0, 7)
        };
        bool heading = true;
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                heading = true;
                continue;
            }
            bool title = heading && line.Length < 70;
            bool link = line.StartsWith("https://", StringComparison.Ordinal);
            var paragraph = new TextFlowContainer
            {
                RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y,
                Padding = new MarginPadding { Top = heading ? 7 : 0 }
            };
            // 链接在目录边界处换行，复制时仍取原文。
            paragraph.AddText(link ? line.Replace("/", "/\u200b") : line, s =>
            {
                s.Font = OsuFont.GetFont(size: title ? 22 : 19, weight: title ? FontWeight.Bold : FontWeight.Medium);
                s.Colour = Col(title ? cyan : link ? muted : bright);
            });
            content.Add(paragraph);
            heading = false;
        }
        scroll.Add(content);
        d.Card.Add(scroll);
        d.Shortcut = e =>
        {
            switch (e.Key)
            {
                case Key.Home: scroll.ScrollToStart(); break;
                case Key.End: scroll.ScrollToEnd(); break;
                case Key.PageDown: scroll.ScrollBy(506); break;
                case Key.PageUp: scroll.ScrollBy(-506); break;
            }
        };
        d.Button(Ui.Tr("复制全文"), 612, 669, 148, 46, () =>
        {
            roomClipboard.SetText(string.Join(Environment.NewLine, lines));
            d.Status.Text = Ui.Tr("声明已复制");
        });
        d.Button(Ui.Tr("返回"), 772, 669, 144, 46, d.Close, true);
        d.Submit = d.Close;
    }
}
#endif
