// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// MajdataEdit/SimaiProcess.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using MajdataCore;

namespace MajdataEdit;

public enum SimaiNoteType
{
    Tap,
    Slide,
    Hold,
    Touch,
    TouchHold,
    NoiseZone
}

public sealed class SimaiNote
{
    // MaiEditor 只在相同解析上下文中复用词元，FAKE、同头属性和可变路径不能串到其它物件。
    public SimaiNote Copy()
    {
        var copy = (SimaiNote)MemberwiseClone();
        copy.slidePath = new(slidePath.Count);
        foreach (var part in slidePath)
            copy.slidePath.Add(part.Copy());
        return copy;
    }

    public double holdTime;
    public bool isBreak;
    public bool isEx;
    public bool isFakeRotate;
    public bool isForceStar;
    public bool isHanabi;
    public bool isMineHead;
    public bool isMineSlide;
    public bool isSlideBreak;
    public bool isSlideNoHead;
    public bool suppressSlideGuideStarFade;
    public bool isTouchSlide;
    public bool isDZone;
    public bool isDZoneEnd;
    public bool isFake;
    public bool isFakeHead;
    public bool isFakeSlide;
    // "1~[5-7[8:1]]": this note is only borrowing the star trajectory. It draws no
    // arc, drops no head and is never judged; the carrier note itself travels it.
    public bool isTrajectoryOnly;
    // Visual note carried along a borrowed path. noteType remains Slide because
    // the path controller builds and moves it.
    public SimaiNoteType trajectoryCarrierType = SimaiNoteType.Tap;
    public int trajectoryCarrierPosition = 1;
    public bool trajectoryCarrierIsDZone;

    public string? noteContent; //used for star explain
    public string? pathExpression;
    public List<SlidePathSegmentData> slidePath = new();
    public SimaiNoteType noteType;

    public double slideStartTime;
    public double slideTime;

    public int startPosition = 1;
    public char touchArea = ' ';
    public int touchEndPosition = 1;
    public char touchEndArea = ' ';
    public char touchSlideShape = '-';
    // 0 keeps the Touch area's authored distance; a positive value draws the Note at
    // that distance along the same direction (see SlidePositionData.radius).
    public float touchRadius;
    // An image file, relative to the chart's folder, that replaces this one Note's
    // skin (see SlidePositionData.skin). Empty means the default skin.
    public string noteSkin = string.Empty;
}
