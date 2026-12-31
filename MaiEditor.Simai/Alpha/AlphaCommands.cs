using MaiEditor;
using MajdataCore;

namespace MajdataEdit;

internal static partial class SimaiProcess
{
    // 上游播放器的编辑器解析函数保留秒制，入口处统一换算。验证和执行共用指令描述符。
    internal static AlphaToken ReadCommand(AlphaTimeline a, string raw, int position, int stream, double ms, float bpm)
    {
        string token = raw[1..^1].Trim();
        if (!AlphaCommandGrammar.TryValidate(token, bpm, out var descriptor, out string error) || descriptor == null)
            throw new FormatException(error);
        string body = token[(token.IndexOf('*') + 1)..].Trim();
        token = descriptor.name + "*" + body;
        double time = ms / 1000;
        int before = Count(a);
        float currentHs = 1;
        if (descriptor.category != AlphaCommandCategory.Note || descriptor.kind == AlphaCommandKind.JudgeLine)
        {
            int displays = a.Displays.Count, captions = a.Captions.Count, effects = a.Effects.Count, media = a.Media.Count, colors = a.Colors.Count;
            TryParseGlobalTimelineChange(token, time, bpm, a.Displays, a.Captions, a.Effects, a.Media, a.Colors);
            if (stream > 0)
            {
                for (int i = colors; i < a.Colors.Count; i++) a.Colors[i].streamIndex = stream;
                for (int i = displays; i < a.Displays.Count; i++) a.SceneStreams[a.Displays[i]] = stream;
                for (int i = captions; i < a.Captions.Count; i++) a.SceneStreams[a.Captions[i]] = stream;
                for (int i = effects; i < a.Effects.Count; i++) a.SceneStreams[a.Effects[i]] = stream;
                for (int i = media; i < a.Media.Count; i++) a.SceneStreams[a.Media[i]] = stream;
            }
        }
        else if (!TryParseNoteTransition(token, time, bpm, stream, position, ref currentHs, a.Scroll, a.Speeds,
                     a.Spawns, a.Bounces, a.Destinations, a.Sizes, a.Opacities, a.Angles))
        {
            switch (descriptor.kind)
            {
                case AlphaCommandKind.Sv:
                    if (!TryParseTypedSvChange(token, time, a.Scroll, position) && TryParseFinite(body, out float sv))
                        a.Scroll.Add(new() { time = time, sourcePosition = position, multiplier = sv });
                    break;
                case AlphaCommandKind.Hs:
                    if (!TryParseTypedSpeedChange(token, time, a.Speeds, position) && TryParseFinite(body, out float hs))
                        a.Speeds.Add(new() { time = time, sourcePosition = position, multiplier = hs });
                    break;
                case AlphaCommandKind.Spawn:
                    TryParseSpawnChange(token, time, a.Spawns, position);
                    break;
                case AlphaCommandKind.SpawnMode:
                    TryParseSpawnModeChange(token, time, a.SpawnModes, position);
                    break;
                case AlphaCommandKind.Bounce:
                    TryParseBounceChange(token, time, bpm, a.Bounces, position);
                    break;
                case AlphaCommandKind.Destroy:
                    TryParseDestroyChange(token, time, a.Destinations, position);
                    break;
                case AlphaCommandKind.Fake:
                    TryParseFakeChange(token, time, a.Fakes, position);
                    break;
                case AlphaCommandKind.Color:
                    TryParseColorChange(token, time, bpm, a.Colors, position);
                    break;
                case AlphaCommandKind.Size:
                    TryParseSizeChange(token, time, a.Sizes, position);
                    break;
                case AlphaCommandKind.Alpha:
                    TryParseAlphaChange(token, time, a.Opacities, position);
                    break;
            }
            // 类型指令一次可能展开成多条轨道记录，按源位置只归属本次新增的一组。
            if (stream != 0)
            {
                for (int i = a.Scroll.Count - 1; i >= 0 && a.Scroll[i].sourcePosition == position; --i)
                    a.Scroll[i].streamIndex = stream;
                for (int i = a.Speeds.Count - 1; i >= 0 && a.Speeds[i].sourcePosition == position; --i)
                    a.Speeds[i].streamIndex = stream;
                for (int i = a.Spawns.Count - 1; i >= 0 && a.Spawns[i].sourcePosition == position; --i)
                    a.Spawns[i].streamIndex = stream;
                for (int i = a.SpawnModes.Count - 1; i >= 0 && a.SpawnModes[i].sourcePosition == position; --i)
                    a.SpawnModes[i].streamIndex = stream;
                for (int i = a.Bounces.Count - 1; i >= 0 && a.Bounces[i].sourcePosition == position; --i)
                    a.Bounces[i].streamIndex = stream;
                for (int i = a.Destinations.Count - 1; i >= 0 && a.Destinations[i].sourcePosition == position; --i)
                    a.Destinations[i].streamIndex = stream;
                for (int i = a.Fakes.Count - 1; i >= 0 && a.Fakes[i].sourcePosition == position; --i)
                    a.Fakes[i].streamIndex = stream;
                for (int i = a.Colors.Count - 1; i >= 0 && a.Colors[i].sourcePosition == position; --i)
                    a.Colors[i].streamIndex = stream;
                for (int i = a.Sizes.Count - 1; i >= 0 && a.Sizes[i].sourcePosition == position; --i)
                    a.Sizes[i].streamIndex = stream;
                for (int i = a.Opacities.Count - 1; i >= 0 && a.Opacities[i].sourcePosition == position; --i)
                    a.Opacities[i].streamIndex = stream;
            }
        }
        if (before == Count(a))
            throw new FormatException(Ui.Tr("指令未产生可用参数 ") + raw);
        return new(position, raw, ms, stream, descriptor.name, descriptor);
    }

    static int Count(AlphaTimeline a) =>
        a.Scroll.Count + a.Speeds.Count + a.Spawns.Count + a.SpawnModes.Count + a.Bounces.Count +
        a.Destinations.Count + a.Fakes.Count + a.Colors.Count + a.Sizes.Count + a.Opacities.Count +
        a.Angles.Count + a.Displays.Count + a.Captions.Count + a.Effects.Count + a.Media.Count;
}
