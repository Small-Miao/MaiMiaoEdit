// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 由 Osu_Miao 的 BindableBeatDivisor、TimelineTickDisplay 和 OsuColour 适配。
// 许可见 MaiEditor.Resources/OSU-LICENCE.txt。
namespace MaiEditor;

public readonly record struct BeatStyle(string Colour, float Width, float Height)
{
    static readonly int[] predefined = [1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 16];

    public static int GetDivisorForBeatIndex(long index, int beatDivisor, int[]? validDivisors = null)
    {
        long beat = index % beatDivisor;
        foreach (int divisor in validDivisors ?? predefined)
            if ((beat * divisor) % beatDivisor == 0)
                return divisor;
        return 0;
    }

    public static BeatStyle At(long index, int beatDivisor, int meter) =>
        At(index, beatDivisor, index % ((long)meter * beatDivisor) == 0);

    public static BeatStyle At(long index, int beatDivisor, bool downbeat) =>
        downbeat ? new("FFFFFF", 1.3f, 1) : ForDivisor(GetDivisorForBeatIndex(index, beatDivisor));

    public static BeatStyle ForDivisor(int divisor)
    {
        string colour = divisor switch
        {
            1 => "FFFFFF",
            2 => "ED1121",
            4 => "66CCFF",
            8 => "FFCC22",
            16 => "6644CC",
            3 => "8866EE",
            6 => "EEAA00",
            12 => "CC6600",
            5 or 7 or 9 => "B3D944",
            _ => "FF0000"
        };
        return divisor switch
        {
            1 or 2 => new(colour, 1, .9f),
            3 or 4 => new(colour, .8f, .8f),
            6 or 8 => new(colour, .8f, .7f),
            _ => new(colour, .8f, .6f)
        };
    }
}
