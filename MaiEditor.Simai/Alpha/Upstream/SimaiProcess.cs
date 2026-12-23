// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// MajdataEdit/SimaiProcess.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;

namespace MajdataEdit;

internal static partial class SimaiProcess
{
    private static bool TryParseGlobalTimelineChange(
        string token,
        double time,
        float bpm,
        List<DisplayChange> displayChanges,
        List<SubtitleChange> subtitleChanges,
        List<EffectChange> effectChanges,
        List<MediaChange> mediaChanges,
        List<ColorChange> colorChanges)
    {
        if (TryParseMediaChange(token, time, bpm, out var mediaChange))
        {
            if (!string.IsNullOrEmpty(mediaChange.kind))
                mediaChanges.Add(mediaChange);
            return true;
        }

        if (TryParseScreenEffect(token, time, bpm, out var effectChange))
        {
            if (!string.IsNullOrEmpty(effectChange.effect))
                effectChanges.Add(effectChange);
            return true;
        }

        if (TryParseSubtitleChange(token, time, bpm, out var subtitleChange))
        {
            subtitleChanges.Add(subtitleChange);
            return true;
        }

        if (TryParseDisplayChange(token, time, bpm, out var displayChange))
        {
            if (!string.IsNullOrEmpty(displayChange.property))
                displayChanges.Add(displayChange);
            return true;
        }

        return TryParseJudgeLineChange(
            token, time, bpm, colorChanges);
    }

    internal static void MarkSimultaneousNotes(IEnumerable<SimaiTimingPoint> notes)
    {
        var materialized = notes as List<SimaiTimingPoint> ?? notes.ToList();
        // 单流且无跨拍错位时，按相邻时间分组即可同时得到全谱和流内的 Each。
        bool ordered = true;
        for (int i = 1; i < materialized.Count; i++)
            if (materialized[i].streamIndex != materialized[0].streamIndex || materialized[i].time < materialized[i - 1].time)
            {
                ordered = false;
                break;
            }
        if (ordered)
        {
            for (int i = 0; i < materialized.Count;)
            {
                int first = i, heads = 0;
                double time = Math.Round(materialized[i].time, 7);
                do
                {
                    foreach (var n in materialized[i++].getNotes())
                        if (n.noteType != SimaiNoteType.NoiseZone && !n.isMineHead && !n.isMineSlide &&
                            EachRule.CountsTowardEach(n.isSlideNoHead)) heads++;
                } while (i < materialized.Count && Math.Round(materialized[i].time, 7) == time);
                bool each = EachRule.IsEach(false, heads);
                for (int j = first; j < i; j++)
                {
                    materialized[j].isEach = each;
                    materialized[j].isEachInStream = each;
                }
            }
            return;
        }
        static int CountHeads(IEnumerable<SimaiTimingPoint> points) =>
            points.Sum(point => point.getNotes().Count(note =>
                note.noteType != SimaiNoteType.NoiseZone && !note.isMineHead && !note.isMineSlide &&
                EachRule.CountsTowardEach(note.isSlideNoHead)));

        // Rendering and waveform use the chart-wide Each state.
        foreach (var group in materialized.GroupBy(note => Math.Round(note.time, 7)))
        {
            var points = group.ToList();
            var isEach = EachRule.IsEach(false, CountHeads(points));
            foreach (var point in points)
                point.isEach = isEach;
        }

        // Typed Alpha state is isolated per note stream.
        foreach (var group in materialized.GroupBy(note => (
                     Time: Math.Round(note.time, 7),
                     note.streamIndex)))
        {
            var points = group.ToList();
            var isEachInStream = EachRule.IsEach(false, CountHeads(points));
            foreach (var point in points)
                point.isEachInStream = isEachInStream;
        }
    }

    internal static void ApplyFakeState(
        IEnumerable<SimaiTimingPoint> timings,
        IReadOnlyCollection<FakeChange> changes)
    {
        if (changes.Count == 0)
            return;

        // 同一轨的状态按时间和源码顺序生效。按类型、流编号建一次索引，避免每个物件整表过滤和排序。
        var states = new Dictionary<string,Dictionary<int,List<FakeChange>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in changes.OrderBy(c => c.time).ThenBy(c => c.sourcePosition))
        {
            string key = change.noteType ?? string.Empty;
            if (!states.TryGetValue(key, out var streams)) states[key] = streams = new();
            if (!streams.TryGetValue(change.streamIndex, out var track)) streams[change.streamIndex] = track = new();
            track.Add(change);
        }

        FakeChange? Latest(int stream, string type, double time)
        {
            if (!states.TryGetValue(type, out var streams) || !streams.TryGetValue(stream, out var track)) return null;
            int low = 0, high = track.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (track[middle].time <= time + 0.000001d) low = middle + 1;
                else high = middle;
            }
            return low == 0 ? null : track[low - 1];
        }

        bool Resolve(SimaiTimingPoint timing, string baseType, bool isBreak)
        {
            var typed = isBreak
                ? Latest(timing.streamIndex, "break", timing.time)
                : (timing.isEachInStream ?? timing.isEach)
                    ? Latest(timing.streamIndex, "each", timing.time)
                    : null;
            typed ??= Latest(timing.streamIndex, baseType, timing.time);
            if (typed != null && !typed.reset)
                return typed.enabled;

            var global = Latest(timing.streamIndex, string.Empty, timing.time);
            return global != null && !global.reset && global.enabled;
        }

        foreach (var timing in timings)
        foreach (var note in timing.getNotes())
        {
            // A borrowed route is visual-only even under FAKE=False/reset.
            if (note.isTrajectoryOnly || note.noteType == SimaiNoteType.NoiseZone)
            {
                note.isFake = note.isFakeHead = note.isFakeSlide = true;
                continue;
            }
            if (note.noteType == SimaiNoteType.Slide)
            {
                var headType = note.isTouchSlide && note.touchArea != 'K' ? "touch" : "star";
                note.isFakeHead = Resolve(timing, headType, note.isBreak);
                note.isFakeSlide = Resolve(timing, "slide", note.isSlideBreak);
                note.isFake = note.isFakeHead && note.isFakeSlide;
                continue;
            }

            var baseType = note.noteType switch
            {
                SimaiNoteType.Tap => note.isForceStar ? "star" : "tap",
                SimaiNoteType.Hold => "hold",
                SimaiNoteType.Touch => "touch",
                SimaiNoteType.TouchHold => "touchhold",
                _ => string.Empty
            };
            note.isFake = Resolve(timing, baseType, note.isBreak);
            note.isFakeHead = note.isFake;
            note.isFakeSlide = note.isFake;
        }
    }

    private static bool TryReadCommand(
        string token,
        AlphaCommandKind kind,
        out AlphaCommandDescriptor descriptor,
        out string body)
    {
        descriptor = null!;
        if (!AlphaCommandGrammar.TrySplitToken(token, out var name, out body) ||
            !AlphaCommandGrammar.TryFind(name, out var found) ||
            found!.kind != kind)
            return false;
        descriptor = found;
        return true;
    }

    internal static bool TryParseMediaChange(string token, double time, float bpm, out MediaChange change)
    {
        change = new MediaChange();
        if (!TryReadCommand(token, AlphaCommandKind.Media, out var descriptor, out var body))
            return false;

        var command = descriptor.name;
        if (body.Length < 3 || body[0] != '(' || body[^1] != ')')
            return true;

        var values = body[1..^1].Split(',', StringSplitOptions.TrimEntries);
        if (values.Length < 1 || !bool.TryParse(values[0], out var enabled))
            return true;

        change.time = time;
        change.kind = descriptor.Canonical;
        change.enabled = enabled;
        if (!enabled)
        {
            if (command == "AUDIO" && values.Length != 1)
                change.kind = "";
            else if (command == "PVOVERLAY" &&
                     (values.Length > 2 ||
                      values.Length == 2 &&
                      (!TryParseCommandDuration(values[1], bpm, out change.transition) ||
                       change.transition < 0f)))
                change.kind = "";
            return true;
        }

        var expectedMaximum = command == "PVOVERLAY" ? 3 : 2;
        if (values.Length < 2 || values.Length > expectedMaximum)
        {
            change.kind = "";
            return true;
        }

        if (command == "PVOVERLAY" && values.Length == 3 &&
            (!TryParseCommandDuration(values[2], bpm, out change.transition) ||
             change.transition < 0f))
        {
            change.kind = "";
            return true;
        }

        // Which extensions play, and that the path may not escape the chart folder,
        // is stated once by the grammar the syntax check reads.
        var pathSpec = descriptor.FormFor(AlphaArgumentFormKind.StateOn, 2)?.slots[1];
        if (pathSpec == null || !pathSpec.Matches(values[1], bpm))
        {
            change.kind = "";
            return true;
        }

        change.path = values[1].Trim().Trim('"').Replace('\\', '/');
        return true;
    }

    // Shared typed keys. HS*slide controls guide-star fade, while visual commands
    // add slidestar as a separate render target.
    private static readonly string[] StateNoteTypes =
    {
        "tap", "each", "hold", "slide", "star", "break", "mine", "touch", "touchhold"
    };
    private static readonly string[] HsNoteTypes =
        { "tap", "each", "hold", "slide", "star", "break", "mine", "touch", "touchhold", "blockarea" };
    private static readonly string[] ScrollNoteTypes = StateNoteTypes.Concat(new[] { "blockarea" }).ToArray();
    private static readonly string[] VisualStateNoteTypes =
        StateNoteTypes.Concat(new[] { "slidestar", "blockarea" }).ToArray();

    private static bool TrySplitTopLevelValues(
        string text,
        out List<string> values)
    {
        values = new List<string>();
        var depth = 0;
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    if (depth == 0)
                        return false;
                    depth--;
                    break;
                case ',' when depth == 0:
                    if (index == start)
                        return false;
                    values.Add(text.Substring(start, index - start).Trim());
                    start = index + 1;
                    break;
            }
        }

        if (depth != 0 || start >= text.Length)
            return false;
        values.Add(text.Substring(start).Trim());
        return values.All(value => value.Length > 0);
    }

    private static bool TryParseTypedSvChange(
        string token,
        double time,
        List<SvPoint> into,
        int sourcePosition = 0)
    {
        if (!token.StartsWith("SV*", StringComparison.OrdinalIgnoreCase))
            return false;
        var body = token[3..].Trim();
        if (!body.Contains('='))
            return false;

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var kv = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length != 2 ||
                !ScrollNoteTypes.Contains(
                    AlphaCommandGrammar.NormalizeTarget(kv[0]), StringComparer.OrdinalIgnoreCase))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            if (string.Equals(kv[1], "NULL", StringComparison.OrdinalIgnoreCase))
                into.Add(new SvPoint
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    noteType = AlphaCommandGrammar.NormalizeTarget(kv[0]),
                    reset = true
                });
            else if (float.TryParse(
                         kv[1],
                         NumberStyles.Float,
                         CultureInfo.InvariantCulture,
                         out var value) &&
                     IsFinite(value))
                into.Add(new SvPoint
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    noteType = AlphaCommandGrammar.NormalizeTarget(kv[0]),
                    multiplier = value
                });
            else
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
        }
        return true;
    }

    private static bool TryParseTypedSpeedChange(
        string token, double time, List<SpeedChange> into, int sourcePosition = 0)
    {
        if (!token.StartsWith("HS*", StringComparison.OrdinalIgnoreCase))
            return false;
        var body = token[3..].Trim();
        if (!body.Contains('='))
            return false;

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var kv = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length != 2 ||
                !HsNoteTypes.Contains(
                    AlphaCommandGrammar.NormalizeTarget(kv[0]), StringComparer.OrdinalIgnoreCase))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            var value = 1f;
            if (!string.Equals(kv[1], "NULL", StringComparison.OrdinalIgnoreCase) &&
                (!float.TryParse(
                     kv[1],
                     NumberStyles.Float,
                     CultureInfo.InvariantCulture,
                     out value) ||
                 !IsFinite(value)))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            into.Add(new SpeedChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = AlphaCommandGrammar.NormalizeTarget(kv[0]),
                multiplier = value,
                reset = string.Equals(kv[1], "NULL", StringComparison.OrdinalIgnoreCase)
            });
        }
        return true;
    }

    private static readonly string[] SpawnNoteTypes =
        { "tap", "each", "hold", "star", "break", "mine" };

    private static bool TryParseSpawnChange(
        string token,
        double time,
        List<SpawnChange> into,
        int sourcePosition = 0)
    {
        if (!token.StartsWith("SPAWN*", StringComparison.OrdinalIgnoreCase))
            return false;

        static bool TryValue(string text, out float radius, out bool reset)
        {
            reset = string.Equals(text.Trim(), "NULL", StringComparison.OrdinalIgnoreCase);
            if (reset)
            {
                radius = 1.225f;
                return true;
            }

            return float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture,
                       out radius) &&
                   !float.IsNaN(radius) && !float.IsInfinity(radius);
        }

        var body = token.Substring(6).Trim();
        if (!body.Contains('='))
        {
            if (TryValue(body, out var radius, out var reset))
                into.Add(new SpawnChange
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    radius = radius,
                    reset = reset
                });
            return true;
        }

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var kv = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length != 2 ||
                !SpawnNoteTypes.Contains(AlphaCommandGrammar.NormalizeTarget(kv[0]), StringComparer.OrdinalIgnoreCase) ||
                !TryValue(kv[1], out var radius, out var reset))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            into.Add(new SpawnChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = AlphaCommandGrammar.NormalizeTarget(kv[0]),
                radius = radius,
                reset = reset
            });
        }
        return true;
    }

    private static bool TryParseSpawnModeChange(
        string token,
        double time,
        List<SpawnModeChange> into,
        int sourcePosition = 0)
    {
        if (!token.StartsWith("SPAWNMODE*", StringComparison.OrdinalIgnoreCase))
            return false;

        static string NormalizeValue(string text)
        {
            var value = text.Trim();
            return value.Length >= 2 && value[0] == '(' && value[^1] == ')'
                ? value[1..^1].Trim()
                : value;
        }

        static bool TryValue(
            string text,
            out SpawnVisualMode mode,
            out bool reset)
        {
            var value = NormalizeValue(text);
            reset = string.Equals(value, "NULL", StringComparison.OrdinalIgnoreCase);
            if (reset || string.Equals(value, "REWIND", StringComparison.OrdinalIgnoreCase))
            {
                mode = SpawnVisualMode.Rewind;
                return true;
            }
            if (string.Equals(value, "ONCE", StringComparison.OrdinalIgnoreCase))
            {
                mode = SpawnVisualMode.Once;
                return true;
            }
            mode = SpawnVisualMode.Rewind;
            return false;
        }

        var body = token[10..].Trim();
        if (!body.Contains('='))
        {
            if (TryValue(body, out var mode, out var reset))
                into.Add(new SpawnModeChange
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    mode = mode,
                    reset = reset
                });
            return true;
        }

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var keyValue = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (keyValue.Length != 2 ||
                !SpawnNoteTypes.Contains(AlphaCommandGrammar.NormalizeTarget(keyValue[0]), StringComparer.OrdinalIgnoreCase) ||
                !TryValue(keyValue[1], out var mode, out var reset))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            into.Add(new SpawnModeChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = AlphaCommandGrammar.NormalizeTarget(keyValue[0]),
                mode = mode,
                reset = reset
            });
        }
        return true;
    }

    private static bool TryParseBounceChange(
        string token,
        double time,
        float bpm,
        List<BounceChange> into,
        int sourcePosition = 0)
    {
        if (!token.StartsWith("BOUNCE*", StringComparison.OrdinalIgnoreCase))
            return false;
        var body = token[7..].Trim();
        var defaultTypes = new[] { "tap", "star", "each", "hold" };

        static bool IsBounceType(string value) =>
            value.Equals("tap", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("star", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("each", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("hold", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("break", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("mine", StringComparison.OrdinalIgnoreCase);

        if (!body.Contains('='))
        {
            var reset = string.Equals(body, "NULL", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(body, "FALSE", StringComparison.OrdinalIgnoreCase);
            var duration = 0f;
            if (!reset && (!TryParseCommandDuration(body, bpm, out duration) || duration <= 0f))
                return true;
            foreach (var noteType in defaultTypes)
                into.Add(new BounceChange
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    noteType = noteType,
                    duration = reset ? 0f : duration,
                    reset = reset
                });
            return true;
        }

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var keyValue = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (keyValue.Length != 2 || !IsBounceType(keyValue[0]))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            var reset = string.Equals(keyValue[1], "NULL", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(keyValue[1], "FALSE", StringComparison.OrdinalIgnoreCase);
            var duration = 0f;
            if (!reset && (!TryParseCommandDuration(keyValue[1], bpm, out duration) || duration <= 0f))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            into.Add(new BounceChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = AlphaCommandGrammar.NormalizeTarget(keyValue[0]),
                duration = reset ? 0f : duration,
                reset = reset
            });
        }
        return true;
    }

    private static bool TryParseDestroyChange(
        string token,
        double time,
        List<DestroyChange> into,
        int sourcePosition = 0)
    {
        if (!token.StartsWith("DESTROY*", StringComparison.OrdinalIgnoreCase))
            return false;

        static bool TryValue(string text, out float radius, out bool reset)
        {
            reset = string.Equals(text.Trim(), "NULL", StringComparison.OrdinalIgnoreCase);
            if (reset)
            {
                radius = 4.8f;
                return true;
            }
            return float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture,
                       out radius) && !float.IsNaN(radius) && !float.IsInfinity(radius);
        }

        var body = token[8..].Trim();
        if (!body.Contains('='))
        {
            if (TryValue(body, out var radius, out var reset))
                into.Add(new DestroyChange
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    radius = radius,
                    reset = reset
                });
            return true;
        }

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var keyValue = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (keyValue.Length != 2 ||
                !SpawnNoteTypes.Contains(AlphaCommandGrammar.NormalizeTarget(keyValue[0]), StringComparer.OrdinalIgnoreCase) ||
                !TryValue(keyValue[1], out var radius, out var reset))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            into.Add(new DestroyChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = AlphaCommandGrammar.NormalizeTarget(keyValue[0]),
                radius = radius,
                reset = reset
            });
        }
        return true;
    }

    private static bool TryParseFakeChange(
        string token,
        double time,
        List<FakeChange> into,
        int sourcePosition = 0)
    {
        if (!token.StartsWith("FAKE*", StringComparison.OrdinalIgnoreCase))
            return false;

        static bool TryValue(string text, out bool enabled, out bool reset)
        {
            var value = AlphaCommandGrammar.Unwrap(text.Trim());
            reset = false;
            enabled = string.Equals(value, "TRUE", StringComparison.OrdinalIgnoreCase) || value == "1";
            var disabled = string.Equals(value, "FALSE", StringComparison.OrdinalIgnoreCase) || value == "0";
            return enabled || disabled;
        }

        var body = token[5..].Trim();
        if (!body.Contains('='))
        {
            if (TryValue(body, out var enabled, out var reset))
                into.Add(new FakeChange
                {
                    time = time,
                    sourcePosition = sourcePosition,
                    enabled = enabled,
                    reset = reset
                });
            return true;
        }

        var start = into.Count;
        if (!TrySplitTopLevelValues(body, out var pairs))
            return true;
        foreach (var pair in pairs)
        {
            var keyValue = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (keyValue.Length != 2 ||
                !StateNoteTypes.Contains(AlphaCommandGrammar.NormalizeTarget(keyValue[0]), StringComparer.OrdinalIgnoreCase) ||
                !TryValue(keyValue[1], out var enabled, out var reset))
            {
                into.RemoveRange(start, into.Count - start);
                return true;
            }
            into.Add(new FakeChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = AlphaCommandGrammar.NormalizeTarget(keyValue[0]),
                enabled = enabled,
                reset = reset
            });
        }
        return true;
    }

    private static bool TryParseColorChange(
        string token, double time, float bpm, List<ColorChange> into, int sourcePosition = 0)
    {
        var live = token.StartsWith("COLORV*", StringComparison.OrdinalIgnoreCase);
        if (!live && !token.StartsWith("COLOR*", StringComparison.OrdinalIgnoreCase))
            return false;
        var rawBody = token.Substring(live ? 7 : 6).Trim();
        var body = AlphaCommandGrammar.Unwrap(rawBody);
        AlphaCommandGrammar.TryFind(live ? "COLORV" : "COLOR", out var command);
        if (!AlphaCommandGrammar.TryValidate(token, bpm, out _)) return true;
        bool AddColor(string type, string value)
        {
            NoteValueTransition.TryParse(value,bpm,command!.scalar!,out var transition);
            var color=AlphaCommandGrammar.Unwrap(value).TrimStart('#');
            if (transition!=null)
            {
                var rgb=transition.EvaluateColor(transition.duration);
                color=$"{(int)MathF.Round(rgb.R*255):X2}{(int)MathF.Round(rgb.G*255):X2}{(int)MathF.Round(rgb.B*255):X2}";
            }
            else if (!string.Equals(color,"NULL",StringComparison.OrdinalIgnoreCase) &&
                (color.Length!=6 || !color.All(Uri.IsHexDigit))) return false;
            into.Add(new ColorChange {time=time,sourcePosition=sourcePosition,noteType=type,
                color=color,live=live,transition=transition});
            return true;
        }
        if (string.Equals(body, "NULL", StringComparison.OrdinalIgnoreCase))
        {
            into.Add(new ColorChange
            {
                time = time,
                sourcePosition = sourcePosition,
                noteType = string.Empty,
                color = "NULL",
                live = live
            });
        }
        else if (!body.Contains('='))
        {
            AddColor(string.Empty,rawBody);
        }
        else
        {
            var start = into.Count;
            if (!TrySplitTopLevelValues(body, out var pairs))
                return true;
            foreach (var pair in pairs)
            {
                var kv = pair.Split('=', 2, StringSplitOptions.TrimEntries);
                if (kv.Length != 2 ||
                    !VisualStateNoteTypes.Contains(
                        AlphaCommandGrammar.NormalizeTarget(kv[0]), StringComparer.OrdinalIgnoreCase))
                {
                    into.RemoveRange(start, into.Count - start);
                    return true;
                }
                var noteType = AlphaCommandGrammar.NormalizeTarget(kv[0]);
                if (!AddColor(noteType,kv[1].Trim()))
                {
                    into.RemoveRange(start, into.Count - start);
                    return true;
                }
            }
        }
        return true;
    }

    // Global size does not scale slide bodies; slide size must be set explicitly.
    private static bool TryParseSizeChange(
        string token, double time, List<SizeChange> into, int sourcePosition = 0)
    {
        var live = token.StartsWith("SIZEV*", StringComparison.OrdinalIgnoreCase);
        if (!live && !token.StartsWith("SIZE*", StringComparison.OrdinalIgnoreCase))
            return false;
        var body = token.Substring(live ? 6 : 5).Trim();
        if (body.Contains('='))
        {
            var start = into.Count;
            if (!TrySplitTopLevelValues(body, out var pairs))
                return true;
            foreach (var pair in pairs)
            {
                var keyValue = pair.Split(
                    '=', 2, StringSplitOptions.TrimEntries);
                if (keyValue.Length != 2 ||
                    !VisualStateNoteTypes.Contains(
                        AlphaCommandGrammar.NormalizeTarget(keyValue[0]), StringComparer.OrdinalIgnoreCase))
                {
                    into.RemoveRange(start, into.Count - start);
                    return true;
                }
                var noteType = AlphaCommandGrammar.NormalizeTarget(keyValue[0]);
                var val = keyValue[1];
                if (string.Equals(val, "NULL", StringComparison.OrdinalIgnoreCase))
                {
                    var change = NewSizeChange(time, noteType, 1f, 1f, sourcePosition);
                    change.reset = true;
                    change.live = live;
                    into.Add(change);
                }
                else if (TryParseScalePair(val, out var x, out var y))
                {
                    var change = NewSizeChange(time, noteType, x, y, sourcePosition);
                    change.live = live;
                    into.Add(change);
                }
                else if (float.TryParse(val, System.Globalization.NumberStyles.Float,
                             System.Globalization.CultureInfo.InvariantCulture, out var s) &&
                         IsFinite(s))
                {
                    var change = NewSizeChange(time, noteType, s, s, sourcePosition);
                    change.live = live;
                    into.Add(change);
                }
                else
                {
                    into.RemoveRange(start, into.Count - start);
                    return true;
                }
            }
        }
        else if (string.Equals(body, "NULL", StringComparison.OrdinalIgnoreCase))
        {
            var change = NewSizeChange(time, null, 1f, 1f, sourcePosition);
            change.reset = true;
            change.live = live;
            into.Add(change);
        }
        else if (TryParseScalePair(body, out var x, out var y))
        {
            var change = NewSizeChange(time, null, x, y, sourcePosition);
            change.live = live;
            into.Add(change);
        }
        else if (float.TryParse(body, System.Globalization.NumberStyles.Float,
                     System.Globalization.CultureInfo.InvariantCulture, out var scale) &&
                 IsFinite(scale))
        {
            var change = NewSizeChange(time, null, scale, scale, sourcePosition);
            change.live = live;
            into.Add(change);
        }
        return true;
    }

    private static SizeChange NewSizeChange(
        double time, string? noteType, float x, float y, int sourcePosition) => new()
    {
        time = time,
        sourcePosition = sourcePosition,
        noteType = noteType,
        scale = MathF.Sqrt(MathF.Abs(x * y)),
        scaleX = x,
        scaleY = y
    };

    private static bool TryParseScalePair(string value, out float x, out float y) =>
        AlphaCommandGrammar.TryParseScalePair(value, out x, out y);

    private static bool TryParseAlphaChange(
        string token, double time, List<AlphaChange> into, int sourcePosition = 0)
    {
        var live = token.StartsWith("ALPHAV*", StringComparison.OrdinalIgnoreCase);
        if (!live && !token.StartsWith("ALPHA*", StringComparison.OrdinalIgnoreCase))
            return false;
        var body = token.Substring(live ? 7 : 6).Trim();
        AlphaCommandGrammar.TryFind(live ? "ALPHAV" : "ALPHA", out var descriptor);
        if (body.Contains('='))
        {
            var start = into.Count;
            if (!TrySplitTopLevelValues(body, out var pairs))
                return true;
            foreach (var pair in pairs)
            {
                var kv = pair.Split('=', 2, StringSplitOptions.TrimEntries);
                if (kv.Length != 2 ||
                    !descriptor!.targets.Contains(
                        AlphaCommandGrammar.NormalizeTarget(kv[0]), StringComparer.OrdinalIgnoreCase))
                {
                    into.RemoveRange(start, into.Count - start);
                    return true;
                }
                var noteType = AlphaCommandGrammar.NormalizeTarget(kv[0]);
                var val = kv[1].Trim();
                if (string.Equals(val, "NULL", StringComparison.OrdinalIgnoreCase))
                    into.Add(new AlphaChange { time = time, sourcePosition = sourcePosition, noteType = noteType, alpha = 1f, reset = true, live = live });
                else if (float.TryParse(val, System.Globalization.NumberStyles.Float,
                             System.Globalization.CultureInfo.InvariantCulture, out var ptAlpha) &&
                         IsFinite(ptAlpha))
                    into.Add(new AlphaChange { time = time, sourcePosition = sourcePosition, noteType = noteType, alpha = Math.Clamp(ptAlpha, 0f, 1f), live = live });
                else
                {
                    into.RemoveRange(start, into.Count - start);
                    return true;
                }
            }
        }
        else if (string.Equals(body, "NULL", StringComparison.OrdinalIgnoreCase))
        {
            into.Add(new AlphaChange { time = time, sourcePosition = sourcePosition, noteType = null, alpha = 1f, reset = true, live = live });
        }
        else if (float.TryParse(body, System.Globalization.NumberStyles.Float,
                     System.Globalization.CultureInfo.InvariantCulture, out var naAlpha) &&
                 IsFinite(naAlpha))
        {
            into.Add(new AlphaChange { time = time, sourcePosition = sourcePosition, noteType = null, alpha = Math.Clamp(naAlpha, 0f, 1f), live = live });
        }
        return true;
    }

    private static bool TryParseJudgeLineChange(
        string token,
        double time,
        float bpm,
        List<ColorChange> into)
    {
        if (!token.StartsWith("JLINE*", StringComparison.OrdinalIgnoreCase))
            return false;

        var body = token.Substring(6).Trim();
        if (body.Length >= 2 && body[0] == '(' && body[^1] == ')')
            body = body.Substring(1, body.Length - 2);

        var values = body.Split(',', StringSplitOptions.TrimEntries);
        if (values.Length is < 1 or > 2)
            return true;

        var color = values[0].Trim().TrimStart('#');
        if (!string.Equals(color, "NULL", StringComparison.OrdinalIgnoreCase) &&
            (color.Length is not (6 or 8) || !color.All(Uri.IsHexDigit)))
            return true;

        var duration = 0f;
        if (values.Length == 2 && !TryParseCommandDuration(values[1], bpm, out duration))
            return true;

        into.Add(new ColorChange
        {
            time = time,
            noteType = "judgeline",
            color = color.ToUpperInvariant(),
            duration = Math.Max(0f, duration)
        });
        return true;
    }

    private static bool TryParseDisplayChange(string token, double time, float bpm, out DisplayChange change)
    {
        change = new DisplayChange();
        if (!TryReadCommand(token, AlphaCommandKind.Display, out var descriptor, out var body))
            return false;

        var canonicalProperty = descriptor.Canonical;
        if (canonicalProperty == "JudgeLineStyle" && !body.StartsWith("(")) body = "(" + body + ")";
        if (body.Length < 3 || body[0] != '(' || body[^1] != ')')
            return true;

        var values = body.Substring(1, body.Length - 2).Split(',');
        if (canonicalProperty == "JudgeLineExpand")
        {
            var hasState = bool.TryParse(values[0].Trim(), out var enabled);
            if (hasState && !enabled)
            {
                if (values.Length != 1) return true;
                change = new DisplayChange { time = time, property = canonicalProperty, target = 0f };
                return true;
            }
            var offset = hasState ? 1 : 0;
            if ((!hasState && values.Length != 2) || (hasState && values.Length > 3)) return true;
            var expandDuration = 0f;
            if (values.Length > offset &&
                (!TryParseCommandDuration(values[offset], bpm, out expandDuration) || expandDuration < 0))
                return true;
            var direction = values.Length > offset + 1 ? values[offset + 1].Trim().ToUpperInvariant() : "1";
            if (direction is not ("1" or "-1" or "CW" or "CCW")) return true;
            change = new DisplayChange { time = time, property = canonicalProperty,
                duration = Math.Max(0f, expandDuration),
                target = direction is "1" or "CW" ? -22.5f : 22.5f };
            return true;
        }
        if (values.Length is < 1 or > 2)
            return true;
        var duration = 0f;
        if (values.Length == 2 && !TryParseCommandDuration(values[1], bpm, out duration))
            return true;

        if (descriptor.SupportsDefaultReset && string.Equals(values[0].Trim(), "Default", StringComparison.OrdinalIgnoreCase))
        {
            change = new DisplayChange { time = time, property = canonicalProperty,
                duration = Math.Max(0f, duration), resetToDefault = true };
            return true;
        }

        float target;
        if (canonicalProperty == "JudgeLineStyle")
        {
            if (!MajdataCore.JudgeLineStyles.TryParse(values[0], out var style)) return true;
            target = style;
        }
        else if (canonicalProperty == "ComboDisplay")
        {
            if (!TryParseComboDisplay(values[0].Trim(), out var mode))
                return true;
            target = (float)mode;
        }
        else if (canonicalProperty.StartsWith("Show", StringComparison.Ordinal))
        {
            if (!bool.TryParse(values[0].Trim(), out var enabled))
                return true;
            target = enabled ? 1f : 0f;
        }
        else if (!TryParseFinite(values[0], out target))
        {
            return true;
        }

        change = new DisplayChange
        {
            time = time,
            property = canonicalProperty,
            target = canonicalProperty is "ComboDisplay" or "JudgeLineStyle" ? target : Math.Clamp(target, 0f, 1f),
            duration = Math.Max(0f, duration)
        };
        return true;
    }

    private static bool TryParseComboDisplay(string value, out EditorComboIndicator mode)
    {
        mode = EditorComboIndicator.None;
        // The aliases and the accepted numbers live in the grammar, so the syntax
        // check and the completion popup accept exactly what the player shows.
        if (!AlphaCommandGrammar.TryParseComboMode(value, out var numeric))
            return false;
        mode = (EditorComboIndicator)numeric;
        return true;
    }

    /// <summary>
    /// Reads a caption: its text, how long it stays, where it sits and how big it is.
    /// </summary>
    /// <remarks>
    /// Caption text is quoted. This makes commas unambiguous and keeps syntax
    /// completion, validation and playback on one grammar.
    /// </remarks>
    internal static bool TryParseSubtitleChange(string token, double time, float bpm, out SubtitleChange change)
    {
        change = new SubtitleChange();
        if (!token.StartsWith("TEXT*", StringComparison.OrdinalIgnoreCase))
            return false;

        var body = token.Substring(5).Trim();
        var duration = -1f;
        var content = string.Empty;
        var x = 0f;
        var y = 0f;
        var size = 0f;
        var font = string.Empty;
        var color = "FFFFFF";
        var origin = "TopLeft";
        var subtitleIndex = 0;
        var style = "Fade";
        var transition = 0f;

        if (body.Length < 4 || body[0] != '(' || body[^1] != ')' ||
            !AlphaCommandGrammar.TrySplitValues(
                body.Substring(1, body.Length - 2), out var values) ||
            values.Count == 0 || values[0].Length < 2 ||
            values[0][0] != '"' || values[0][^1] != '"')
            return false;

        content = values[0].Substring(1, values[0].Length - 2)
            .Replace("\\\"", "\"");
        var positional = values.Count > 1 &&
                         values.Skip(1).All(value => !value.Contains('='));
        if (positional)
        {
            if (values[1].Length > 0)
            {
                if (!TryParseCommandDuration(values[1], bpm, out duration))
                    return false;
                duration = Math.Max(0f, duration);
            }
            if (values.Count > 2 && values[2].Length > 0 &&
                !TryParseSubtitleNumber(values[2], float.MinValue, float.MaxValue, out x))
                return false;
            if (values.Count > 3 && values[3].Length > 0 &&
                !TryParseSubtitleNumber(values[3], float.MinValue, float.MaxValue, out y))
                return false;
            if (values.Count > 4 && values[4].Length > 0 &&
                !TryParseSubtitleNumber(values[4], 8f, 200f, out size))
                return false;
            if (values.Count > 5 && values[5].Length > 0 &&
                !AlphaCommandGrammar.TryNormalizeSubtitleFont(values[5], out font))
                return false;
            if (values.Count > 6 && values[6].Length > 0 &&
                (!int.TryParse(values[6], NumberStyles.Integer,
                     CultureInfo.InvariantCulture, out subtitleIndex) ||
                 subtitleIndex < 0))
                return false;
            if (values.Count > 7 && values[7].Length > 0 &&
                !AlphaCommandGrammar.TryNormalizeSubtitleStyle(values[7], out style))
                return false;
            if (values.Count > 8 && values[8].Length > 0)
            {
                if (!TryParseCommandDuration(values[8], bpm, out transition))
                    return false;
                transition = Math.Max(0f, transition);
            }
            if(values.Count>9 && values[9].Length>0) color=values[9].TrimStart('#');
            if (values.Count > 10 && values[10].Length > 0 &&
                !AlphaCommandGrammar.TryNormalizeSubtitleOrigin(values[10], out origin)) return false;
        }
        else
        for (var index = 1; index < values.Count; index++)
        {
            var value = values[index];
            if (TryParseSubtitlePlacement(value, ref x, ref y, ref size))
                continue;
            if (TryParseSubtitleOption(
                    value, bpm, ref font, ref subtitleIndex,
                    ref style, ref transition, ref color, ref origin))
                continue;
            if (duration < 0f &&
                TryParseCommandDuration(value, bpm, out var parsedDuration))
            {
                duration = Math.Max(0f, parsedDuration);
                continue;
            }
            return false;
        }

        change = new SubtitleChange
        {
            time = time,
            text = content,
            duration = duration,
            x = x,
            y = y,
            size = size,
            font = font,
            color = color,
            origin = origin,
            index = subtitleIndex,
            style = style,
            transition = transition
        };
        return true;
    }

    private static bool TryParseSubtitleNumber(
        string text, float minimum, float maximum, out float value)
    {
        if (!float.TryParse(
                text.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value) ||
            float.IsNaN(value) || float.IsInfinity(value))
            return false;
        value = Math.Clamp(value, minimum, maximum);
        return true;
    }

    private static bool TryParseSubtitlePlacement(
        string text, ref float x, ref float y, ref float size)
    {
        var equals = text.IndexOf('=');
        if (equals <= 0)
            return false;
        var key = text.Substring(0, equals).Trim().ToLowerInvariant();
        if (!float.TryParse(
                text.Substring(equals + 1).Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var value) ||
            float.IsNaN(value) || float.IsInfinity(value))
            return false;
        switch (key)
        {
            case "x":
                x = value;
                return true;
            case "y":
                y = value;
                return true;
            case "size":
                size = Math.Clamp(value, 8f, 200f);
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseSubtitleOption(
        string text,
        float bpm,
        ref string font,
        ref int index,
        ref string style,
        ref float transition,
        ref string color,
        ref string origin)
    {
        var equals = text.IndexOf('=');
        if (equals <= 0)
            return false;
        var key = text.Substring(0, equals).Trim().ToLowerInvariant();
        var value = text.Substring(equals + 1).Trim();
        switch (key)
        {
            case "origin":
                return AlphaCommandGrammar.TryNormalizeSubtitleOrigin(value, out origin);
            case "color":
                color=value.TrimStart('#');
                return color.Length==6 && color.All(Uri.IsHexDigit);
            case "font":
                if (!AlphaCommandGrammar.TryNormalizeSubtitleFont(value, out font))
                    return false;
                return true;
            case "index":
                return int.TryParse(
                           value, NumberStyles.Integer,
                           CultureInfo.InvariantCulture, out index) &&
                       index >= 0;
            case "style":
                return AlphaCommandGrammar.TryNormalizeSubtitleStyle(value, out style);
            case "transition":
                if (!TryParseCommandDuration(value, bpm, out transition))
                    return false;
                transition = Math.Max(0f, transition);
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseScreenEffect(string token, double time, float bpm, out EffectChange change)
    {
        change = new EffectChange();
        if (!TryReadCommand(token, AlphaCommandKind.Effect, out var descriptor, out var body))
            return false;
        if (!AlphaCommandGrammar.TryValidate(token, bpm, out _))
            return false;

        var effect = descriptor.Canonical;
        // FADE is FLASH aimed at black, so its strength is applied negatively.
        var negated = descriptor.negatesIntensity;
        if (body.Length < 3 || body[0] != '(' || body[^1] != ')')
            return true;

        var values = body.Substring(1, body.Length - 2).Split(',');
        var flipNotesOnly = true;
        if (effect == "Flip" && values.Length > 1 && bool.TryParse(values[^1].Trim(), out var onlyNotes))
        { flipNotesOnly = onlyNotes; Array.Resize(ref values, values.Length - 1); }
        var rotatePV = false;
        if ((effect == "Rotate" || effect == "Move") && values.Length > 1 && bool.TryParse(values[^1].Trim(), out rotatePV))
            Array.Resize(ref values, values.Length - 1);
        var gradient = effect == "Vignette";
        if (effect == "Vignette" && values.Length >= 3 &&
            (bool.TryParse(values[^1].Trim(), out var gradientFlag) || values.Length >= 4 && string.IsNullOrWhiteSpace(values[^1])))
        {
            if (!string.IsNullOrWhiteSpace(values[^1])) gradient = gradientFlag;
            Array.Resize(ref values, values.Length - 1);
        }
        float F(int i) => TryParseFinite(values[i], out var v) ? v : float.NaN;
        float D(int i) => TryParseCommandDuration(values[i], bpm, out var v) ? v : float.NaN;

        if (values.Length >= 1 &&
            string.Equals(values[0].Trim(), "Instant", StringComparison.OrdinalIgnoreCase))
        {
            var instant = new EffectChange
            {
                time = time,
                effect = effect,
                gradient = gradient,
                rotatePV = effect == "Rotate" && rotatePV,
                flipNotesOnly = flipNotesOnly,
                movePV = effect == "Move" && rotatePV,
                attack = 0f,
                release = 0f
            };
            var durationIndex = -1;
            switch (effect)
            {
                case "Flip":
                    instant.intensity = 1f;
                    instant.paramA = F(1);
                    durationIndex = 2;
                    break;
                case "Move":
                    if (values.Length != 4)
                        return true;
                    instant.intensity = 1f;
                    instant.paramA = F(1);
                    instant.paramB = F(2);
                    durationIndex = 3;
                    break;
                case "Tint":
                    if (values.Length != 4)
                        return true;
                    instant.color = values[1].Trim().TrimStart('#').ToUpperInvariant();
                    instant.intensity = F(2);
                    durationIndex = 3;
                    if (instant.color.Length != 6 || !instant.color.All(Uri.IsHexDigit))
                        return true;
                    break;
                case "Shake":
                    if (values.Length is < 4 or > 5)
                        return true;
                    instant.intensity = F(1);
                    instant.paramA = F(2);
                    if (values.Length == 5 && !string.IsNullOrWhiteSpace(values[3]))
                    {
                        instant.hasDirection = true;
                        instant.paramB = F(3) * (float)Math.PI / 180f;
                    }
                    durationIndex = values.Length - 1;
                    break;
                default:
                    if (values.Length != 3)
                        return true;
                    instant.intensity = F(1);
                    if (effect == "Zoom")
                        instant.intensity -= 1f;
                    if (negated)
                        instant.intensity = -Math.Abs(instant.intensity);
                    durationIndex = 2;
                    break;
            }

            var duration = D(durationIndex);
            if (float.IsNaN(instant.intensity) || float.IsNaN(instant.paramA) ||
                float.IsNaN(instant.paramB) || float.IsNaN(duration))
                return true;
            instant.holdTime = Math.Max(0f, duration);
            instant.duration = instant.holdTime;
            change = instant;
            return true;
        }

        if (values.Length >= 1 && bool.TryParse(values[0].Trim(), out var enabled))
        {
            var state = new EffectChange
            {
                time = time,
                effect = effect,
                gradient = gradient,
                rotatePV = effect == "Rotate" && rotatePV,
                flipNotesOnly = flipNotesOnly,
                movePV = effect == "Move" && rotatePV,
                stateful = true,
                enabled = enabled
            };

            if (!enabled)
            {
                if (values.Length > 2)
                    return true;
                var transition = values.Length == 2 ? D(1) : 0f;
                if (float.IsNaN(transition))
                    return true;
                state.transition = Math.Max(0f, transition);
                state.duration = state.transition;
                change = state;
                return true;
            }

            var transitionIndex = -1;
            switch (effect)
            {
                case "Flip":
                    state.intensity = 1f;
                    state.paramA = F(1);
                    break;
                case "Move":
                {
                    if (values.Length is < 3 or > 4)
                        return true;
                    var dx = F(1);
                    var dy = F(2);
                    if (float.IsNaN(dx) || float.IsNaN(dy))
                        return true;
                    state.intensity = 1f;
                    state.paramA = dx;
                    state.paramB = dy;
                    transitionIndex = values.Length >= 4 ? 3 : -1;
                    break;
                }
                case "Tint":
                {
                    if (values.Length is < 3 or > 4)
                        return true;
                    var hex = values[1].Trim().TrimStart('#');
                    var amount = F(2);
                    if (float.IsNaN(amount) || hex.Length != 6 || !hex.All(Uri.IsHexDigit))
                        return true;
                    state.intensity = amount;
                    state.color = hex.ToUpperInvariant();
                    transitionIndex = values.Length >= 4 ? 3 : -1;
                    break;
                }
                case "Shake":
                {
                    if (values.Length is < 3 or > 5)
                        return true;
                    var strength = F(1);
                    var frequency = F(2);
                    if (float.IsNaN(strength) || float.IsNaN(frequency) || frequency <= 0f)
                        return true;
                    state.intensity = strength;
                    state.paramA = frequency;
                    if (values.Length >= 4 && !string.IsNullOrWhiteSpace(values[3]))
                    {
                        var angle = F(3);
                        if (float.IsNaN(angle))
                            return true;
                        state.hasDirection = true;
                        state.paramB = angle * (float)Math.PI / 180f;
                    }
                    if (values.Length == 5)
                    {
                        transitionIndex = 4;
                    }
                    break;
                }
                default:
                {
                    if (values.Length is < 2 or > 3)
                        return true;
                    var intensity = F(1);
                    if (float.IsNaN(intensity))
                        return true;
                    state.intensity = negated ? -Math.Abs(intensity) : intensity;
                    if (effect == "Zoom")
                        state.intensity -= 1f;
                    transitionIndex = values.Length >= 3 ? 2 : -1;
                    break;
                }
            }

            if (transitionIndex >= 0)
            {
                var transition = D(transitionIndex);
                if (float.IsNaN(transition))
                    return true;
                state.transition = Math.Max(0f, transition);
                state.duration = state.transition;
            }

            change = state;
            return true;
        }

        if (values.Length == 2)
        {
            var duration = D(0);
            var intensity = F(1);
            if (float.IsNaN(duration) || float.IsNaN(intensity))
                return true;

            change = new EffectChange
            {
                time = time,
                effect = effect,
                gradient = gradient,
                rotatePV = effect == "Rotate" && rotatePV,
                movePV = effect == "Move" && rotatePV,
                duration = Math.Max(0f, duration),
                intensity = negated ? -Math.Abs(intensity) : intensity
            };
            if (effect == "Tint")
                change.color = "FFFFFF";
            else if (effect == "Move")
            {
                change.intensity = 1f;
                change.paramA = intensity;
                change.paramB = 0f;
            }
            return true;
        }

        // The oldest form is (attack,hold,release,strength) plus the one extra value
        // some effects take. Anything past that used to be dropped without a word.
        var envelopeMaximum = effect is "Move" or "Tint" or "Shake" ? 5 : 4;
        if (values.Length < 4 || values.Length > envelopeMaximum)
            return true;
        var attack = D(0);
        var holdFor = D(1);
        var release = D(2);
        if (float.IsNaN(attack) || float.IsNaN(holdFor) || float.IsNaN(release))
            return true;
        attack = Math.Max(0f, attack);
        holdFor = Math.Max(0f, holdFor);
        release = Math.Max(0f, release);

        var v2 = new EffectChange
        {
            time = time,
            effect = effect,
            gradient = gradient,
            attack = attack,
            rotatePV = effect == "Rotate" && rotatePV,
                movePV = effect == "Move" && rotatePV,
            holdTime = holdFor,
            release = release,
            duration = attack + holdFor + release
        };

        switch (effect)
        {
            case "Move":
            {
                var dx = F(3);
                var dy = values.Length >= 5 ? F(4) : 0f;
                if (float.IsNaN(dx) || float.IsNaN(dy))
                    return true;
                v2.intensity = 1f;
                v2.paramA = dx;
                v2.paramB = dy;
                break;
            }
            case "Tint":
            {
                var amount = F(3);
                if (float.IsNaN(amount))
                    return true;
                var hex = values.Length >= 5 ? values[4].Trim().TrimStart('#') : "FFFFFF";
                if (hex.Length != 6 || !hex.All(Uri.IsHexDigit))
                    return true;
                v2.intensity = amount;
                v2.color = hex.ToUpperInvariant();
                break;
            }
            case "Shake":
            {
                var strength = F(3);
                if (float.IsNaN(strength))
                    return true;
                v2.intensity = strength;
                var freq = values.Length >= 5 ? F(4) : 18f;
                v2.paramA = float.IsNaN(freq) || freq <= 0f ? 18f : freq;
                break;
            }
            default:
            {
                var intensity = F(3);
                if (float.IsNaN(intensity))
                    return true;
                v2.intensity = negated ? -Math.Abs(intensity) : intensity;
                break;
            }
        }

        change = v2;
        return true;
    }

    private static bool TryParseCommandDuration(string value, float bpm, out float seconds) =>
        AlphaCommandGrammar.TryParseDuration(value, bpm, out seconds);

    // Commands never mean NaN or Infinity, and a chart that writes one used to
    // reach playback as a filter that renders nothing.
    private static bool TryParseFinite(string value, out float result) =>
        float.TryParse(
            value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result) &&
        IsFinite(result);

    private static bool IsFinite(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);
}
