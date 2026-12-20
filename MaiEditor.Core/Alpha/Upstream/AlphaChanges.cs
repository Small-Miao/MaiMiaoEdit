// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// MajdataEdit/Majson.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using MajdataCore;

namespace MajdataEdit;
public sealed class SvPoint
{
    public NoteValueTransition? transition;
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public float multiplier;
    public string? noteType;
    public bool reset;
}

public sealed class SpeedChange
{
    public NoteValueTransition? transition;
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float multiplier = 1f;
    public bool reset;
}

public sealed class SpawnChange
{
    public NoteValueTransition? transition;
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float radius = 1.225f;
    public bool reset;
}

public sealed class SpawnModeChange
{
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public SpawnVisualMode mode = SpawnVisualMode.Rewind;
    public bool reset;
}


/// <summary>A timed note color override.</summary>
public sealed class ColorChange
{
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string noteType = string.Empty;
    public string color = string.Empty;
    public float duration;
    public bool live;
    public MajdataCore.NoteValueTransition? transition;
}

/// <summary>A timed note scale override.</summary>
public sealed class SizeChange
{
    public NoteValueTransition? transition;
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float scale;
    public float scaleX;
    public float scaleY;
    public bool reset;
    public bool live;
}

/// <summary>A timed note opacity override.</summary>
public sealed class AlphaChange
{
    public NoteValueTransition? transition;
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float alpha;
    public bool reset;
    public bool live;
}

public sealed class AngleChange
{
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float angle;
    public bool live;
    public bool reset;
    public NoteValueTransition? transition;
}

public sealed class DisplayChange
{
    public double time;
    public string property = "";
    public float target;
    public float duration;
    public bool resetToDefault;
}

public sealed class SubtitleChange
{
    public double time;
    public string text = "";
    public float duration = -1f;
    // Screen fractions; origin selects both the coordinate origin and text alignment.
    public float x;
    public float y;
    public float size;
    public string font = "";
    public int index;
    public string style = "Fade";
    public float transition;
    public string color = "FFFFFF";
    public string origin = "TopLeft";
}

public sealed class EffectChange
{
    public bool rotatePV = false;
    public bool flipNotesOnly = true;
    public bool movePV = false;
    public bool gradient = true;
    public double time;
    public string effect = "";
    public float duration;
    public float intensity;
    // Negative attack selects the legacy envelope.
    public float attack = -1f;
    public float holdTime;
    public float release;
    public float paramA;
    public float paramB;
    public bool hasDirection;
    public string? color;
    public bool stateful;
    public bool enabled;
    public float transition;
}

public sealed class MediaChange
{
    public double time;
    public string kind = "";
    public bool enabled;
    public string path = "";
    public float transition;
    public int track;
    public double sourceOffset;
    public double duration;
    public bool timelineClip;
    public double opacity = 1d;
    public double brightness;
}

public sealed class BounceChange
{
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float duration;
    public bool reset;
}

public sealed class DestroyChange
{
    public NoteValueTransition? transition;
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public float radius = 4.8f;
    public bool reset;
}

public sealed class FakeChange
{
    public double time;
    public int sourcePosition;
    public int streamIndex;
    public string? noteType;
    public bool enabled;
    public bool reset;
}

public enum EditorComboIndicator
{
    None,

    // List of viable indicators that won't be a static content.
    // ScoreBorder, AchievementMaxDown, ScoreDownDeluxe are static.
    Combo,
    ScoreClassic,
    AchievementClassic,
    AchievementDownClassic,
    AchievementDeluxe = 11,
    AchievementDownDeluxe,
    ScoreDeluxe,

    // Please prefix custom indicator with C
    CScoreDedeluxe = 101,
    CScoreDownDedeluxe,
    MAX
}
