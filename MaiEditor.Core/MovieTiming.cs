// MP4/MOV 的空编辑段表示音轨晚于画面开始。只查询第一条声音轨，不读取媒体数据。
using System.Buffers.Binary;

namespace MaiEditor;

public static class MovieTiming
{
    readonly record struct Box(long Start, long End);

    static Box Find(Stream input, Box parent, ReadOnlySpan<byte> type, long after = 0)
    {
        Span<byte> header = stackalloc byte[16];
        long at = Math.Max(parent.Start, after);
        for (int i = 0; i < 1024 && parent.End - at >= 8; i++)
        {
            input.Position = at;
            input.ReadExactly(header[..8]);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            if (size == 1)
            {
                if (parent.End - at < 16) return default;
                input.ReadExactly(header[8..]);
                size = BinaryPrimitives.ReadInt64BigEndian(header[8..]);
            }
            else if (size == 0) size = parent.End - at;
            if (size < input.Position - at || size > parent.End - at) return default;
            at += size;
            if (header[4..8].SequenceEqual(type)) return new(input.Position, at);
        }
        return default;
    }

    static bool Read(Stream input, Box box, Span<byte> data)
    {
        if (box.End - box.Start < data.Length) return false;
        input.Position = box.Start;
        input.ReadExactly(data);
        return true;
    }

    // 返回需补的秒数。解码器若已按编辑表补过空白，则不重复添加。
    public static double AudioDelay(Stream input, double decodedSeconds)
    {
        var movie = Find(input, new(0, input.Length), "moov"u8);
        Span<byte> data = stackalloc byte[48];
        if (!Read(input, Find(input, movie, "mvhd"u8), data[..24]) || data[0] > 1) return 0;
        uint scale = BinaryPrimitives.ReadUInt32BigEndian(data[(data[0] == 0 ? 12 : 20)..]);
        if (scale == 0) return 0;

        Box audio = default;
        bool video = false;
        long next = movie.Start;
        for (int i = 0; i < 128; i++)
        {
            var track = Find(input, movie, "trak"u8, next);
            if (track == default) break;
            next = track.End;
            var media = Find(input, track, "mdia"u8);
            if (!Read(input, Find(input, media, "hdlr"u8), data[..12])) continue;
            if (data[8..12].SequenceEqual("vide"u8)) video = true;
            if (audio == default && data[8..12].SequenceEqual("soun"u8)) audio = track;
            if (video && audio != default) break;
        }
        if (audio == default) return 0;
        if (!video) throw new FormatException(Ui.Tr("所选文件没有视频画面"));

        // 只处理明确的「开头留空 + 正常内容」。不从音视频总时长差猜测起点。
        var edits = Find(input, Find(input, audio, "edts"u8), "elst"u8);
        if (!Read(input, edits, data[..8]) || data[0] > 1 || BinaryPrimitives.ReadUInt32BigEndian(data[4..]) != 2) return 0;
        bool wide = data[0] == 1;
        if (!Read(input, edits, data[..(wide ? 48 : 32)])) return 0;
        var first = data[8..];
        var second = data[(wide ? 28 : 20)..];
        static long Time(ReadOnlySpan<byte> entry, bool wide) => wide
            ? BinaryPrimitives.ReadInt64BigEndian(entry) : BinaryPrimitives.ReadInt32BigEndian(entry);
        int width = wide ? 8 : 4;
        if (Time(first[width..], wide) != -1 || Time(second[width..], wide) < 0 ||
            BinaryPrimitives.ReadUInt32BigEndian(second[(2 * width)..]) != 0x10000) return 0;
        double gap = (double)Time(first, wide) / scale;
        double content = (double)Time(second, wide) / scale;
        return gap > 0 && content > 0 && decodedSeconds < content + gap / 2 ? gap : 0;
    }
}
