// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// MajdataEdit/SimaiProcess.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using MajdataCore;

namespace MajdataEdit;

internal sealed class SimaiTimingPoint
{
    private bool notesParsed;
    public float currentBpm = -1;
    public int subdivision = 4;
    public bool isEach;
    public bool? isEachInStream;
    public float HSpeed = 1f;
    public List<SimaiNote> noteList = new(); //only used for json serialize
    public string? noteParseError;
    public string notesContent;
    public int rawTextPositionX;
    public int rawTextPositionY;
    public int sourcePosition;
    public int streamIndex;
    public double time;

    public SimaiTimingPoint(double _time, int textposX = 0, int textposY = 0, string _content = "", float bpm = 0f,
        float _hspeed = 1f, int _sourcePosition = 0, int _streamIndex = 0, int _subdivision = 4)
    {
        time = _time;
        rawTextPositionX = textposX;
        rawTextPositionY = textposY;
        sourcePosition = _sourcePosition;
        streamIndex = _streamIndex;
        notesContent = _content;
        currentBpm = bpm;
        HSpeed = _hspeed;
        subdivision = _subdivision;
    }

    public List<SimaiNote> getNotes()
    {
        if (notesParsed || noteList.Count != 0)
        {
            notesParsed = true;
            return noteList;
        }

        var simaiNotes = new List<SimaiNote>();
        if (notesContent == "")
        {
            notesParsed = true;
            return simaiNotes;
        }
        // Only the first problem of a beat is kept. Appending every branch's
        // message stacked several diagnostics onto one squiggle, which is what
        // made the tooltips overlap and run long.
        void recordError(string message)
        {
            if (string.IsNullOrWhiteSpace(noteParseError))
                noteParseError = message;
        }

        try
        {
            // How a slot splits into notes is decided once, in the shared parser,
            // so the editor cannot mark text the player accepts (or the reverse).
            if (!NoteSlotParser.TrySplit(
                    notesContent, out var entries, out var splitError))
                recordError(splitError);

            for (var index = 0; index < entries.Count;)
            {
                var group = entries[index].groupIndex;
                var parsed = new List<SimaiNote>();
                var failed = false;
                // A same-head group is one authored note: if any branch is broken the
                // whole group stays off the playfield, and only it is reported.
                while (index < entries.Count && entries[index].groupIndex == group)
                {
                    var entry = entries[index++];
                    try
                    {
                        // 同一拍内相邻的重复轨迹共享语法与 BPM，仍生成独立的分支和路径对象。
                        var note = entry.fromSameHead && parsed.Count > 0 && parsed[^1].pathExpression == entry.text
                            ? parsed[^1].Copy() : getSingleNote(entry.text);
                        if (entry.fromSameHead)
                        {
                            if (note.noteType != SimaiNoteType.Slide)
                                throw new Exception(
                                    MajdataCore.ParserMessageLocale.PreferChinese
                                        ? $"同头星星的每一条都必须是星星：{entry.text}"
                                        : "EVERY SAME-HEAD BRANCH MUST BE A SLIDE: " +
                                          entry.text);
                            if (parsed.Count != 0)
                                InheritSameHead(parsed[0], note);
                        }
                        parsed.Add(note);
                    }
                    catch (Exception error)
                    {
                        recordError(error.Message);
                        failed = true;
                    }
                }

                if (!failed)
                    simaiNotes.AddRange(parsed);
            }

            // A comma-delimited slot is the playback unit. Keep its diagnostic,
            // but do not send its partially parsed notes or hit sounds to View.
            noteList = string.IsNullOrEmpty(noteParseError) ? simaiNotes : new List<SimaiNote>();
            notesParsed = true;
            return noteList;
        }
        catch (Exception e)
        {
            noteParseError = e.Message;
            noteList = new List<SimaiNote>();
            notesParsed = true;
            return noteList;
        }
    }

    // Only the first branch of a same-head group keeps a head; the rest follow its
    // appearance so the group reads as one star.
    private static void InheritSameHead(SimaiNote head, SimaiNote branch)
    {
        branch.isSlideNoHead = true;
        branch.suppressSlideGuideStarFade = head.suppressSlideGuideStarFade;
        branch.isBreak = false;
        branch.isEx = head.isEx;
        branch.isMineHead = false;
    }


    private static void ApplyModifiers(
        SimaiNote note,
        ParsedNoteModifiers modifiers)
    {
        note.isBreak = modifiers.HasHead(NoteModifierFlags.Break);
        note.isSlideBreak = modifiers.HasSlide(NoteModifierFlags.Break);
        note.isEx = modifiers.HasAny(NoteModifierFlags.Ex);
        note.isHanabi = modifiers.HasAny(NoteModifierFlags.Firework);
        note.isMineHead = modifiers.HasHead(NoteModifierFlags.Mine);
        note.isMineSlide = modifiers.HasSlide(NoteModifierFlags.Mine);
        note.isSlideNoHead = modifiers.HasAny(NoteModifierFlags.NoHead);
        note.suppressSlideGuideStarFade =
            modifiers.HasAny(NoteModifierFlags.NoHeadWithoutFade);
        note.isForceStar = modifiers.HasAny(NoteModifierFlags.ForceStar);
        note.isFakeRotate = modifiers.HasAny(NoteModifierFlags.FakeRotate);
    }

    // The Note kind, its position and its duration all come from one parse in
    // MajdataCore. This used to be decided here by scanning the text for 'h', '['
    // and the slide marks, separately from the syntax check, the preview and View,
    // which is how the same text could be a Hold in one layer and an error in
    // another.
    private SimaiNote getSingleNote(string noteText)
    {
        if (!NoteExpressionParser.TryParse(
                noteText, out var expression, out var parseError))
            throw new Exception(parseError);

        var simaiNote = new SimaiNote();
        simaiNote.pathExpression = noteText;
        var position = expression.position;
        ApplyModifiers(simaiNote, expression.modifiers);
        simaiNote.startPosition = position.position;
        simaiNote.isDZone = position.isDZone;
        simaiNote.touchRadius = position.radius;
        simaiNote.noteSkin = position.skin;

        if (expression.kind == NoteExpressionKind.NoiseZone)
        {
            simaiNote.noteType = SimaiNoteType.NoiseZone;
            simaiNote.touchArea = position.area;
            simaiNote.holdTime = expression.isZeroLengthHold ? 0d : getTimeFromBeats(expression.duration);
            simaiNote.isFake = simaiNote.isFakeHead = simaiNote.isFakeSlide = true;
            simaiNote.noteContent = noteText;
            return simaiNote;
        }

        if (expression.trajectory != null)
        {
            // Everything a slide would have produced except the two things a
            // borrow is defined by not producing: no arc, no head, no judgement.
            // The path is followed exactly as written, so it brings its own start
            // and its own timing with it.
            simaiNote.holdTime = expression.IsHold && !expression.isZeroLengthHold ? getTimeFromBeats(expression.duration) : 0d;
            var borrowed = expression.trajectory;
            var borrowedEnd = borrowed.segments[^1].end;
            simaiNote.trajectoryCarrierPosition = expression.position.position;
            simaiNote.trajectoryCarrierIsDZone = expression.position.isDZone;
            simaiNote.trajectoryCarrierType = expression.kind switch
            {
                NoteExpressionKind.Hold => SimaiNoteType.Hold,
                NoteExpressionKind.Touch => SimaiNoteType.Touch,
                NoteExpressionKind.TouchHold => SimaiNoteType.TouchHold,
                _ => SimaiNoteType.Tap
            };
            simaiNote.noteType = SimaiNoteType.Slide;
            simaiNote.slidePath = borrowed.segments;
            simaiNote.slideTime = getSlideTime(borrowed);
            // A borrowed carrier starts moving on its own note beat. The borrowed
            // slide contributes its route and duration, not a slide-head wait beat.
            simaiNote.slideStartTime = time;
            simaiNote.startPosition = borrowed.segments[0].start.position;
            simaiNote.touchEndPosition = borrowedEnd.position;
            simaiNote.isDZone = borrowed.segments[0].start.isDZone;
            simaiNote.isDZoneEnd = borrowedEnd.isDZone;
            simaiNote.isTrajectoryOnly = true;
            simaiNote.isSlideNoHead = true;
            simaiNote.isFake = true;
            simaiNote.isFakeHead = true;
            simaiNote.isFakeSlide = true;
            if (expression.isTouchPath)
            {
                // A touch star reaches the view through the touch slide fields, and
                // its areas come from the path it travels rather than from the note
                // that borrowed it.
                simaiNote.isTouchSlide = true;
                simaiNote.touchArea = borrowed.segments[0].start.area;
                simaiNote.touchEndArea = borrowedEnd.area;
                simaiNote.touchSlideShape = borrowed.segments[0].shape[0];
                simaiNote.noteContent = expression.trajectorySource;
                return simaiNote;
            }
            simaiNote.noteContent = NormalizeNoteText(expression.trajectorySource);
            return simaiNote;
        }

        if (expression.kind == NoteExpressionKind.Slide)
        {
            var path = expression.path;
            var end = path.segments[^1].end;
            simaiNote.noteType = SimaiNoteType.Slide;
            simaiNote.slidePath = path.segments;
            simaiNote.slideTime = getSlideTime(path);
            simaiNote.slideStartTime = time + getStarWaitTime(
                path.segments.FirstOrDefault(segment => !string.IsNullOrEmpty(segment.duration))?.duration ?? "");
            simaiNote.touchEndPosition = end.position;
            simaiNote.isDZoneEnd = end.isDZone;
            if (expression.isTouchPath)
            {
                simaiNote.isTouchSlide = true;
                simaiNote.touchArea = position.area;
                simaiNote.touchEndArea = end.area;
                simaiNote.touchSlideShape = path.segments[0].shape[0];
                simaiNote.noteContent = noteText;
                return simaiNote;
            }

            simaiNote.noteContent = NormalizeNoteText(noteText);
            return simaiNote;
        }

        if (position.IsTouch)
            simaiNote.touchArea = position.area;
        simaiNote.noteType = expression.kind switch
        {
            NoteExpressionKind.Hold => SimaiNoteType.Hold,
            NoteExpressionKind.Touch => SimaiNoteType.Touch,
            NoteExpressionKind.TouchHold => SimaiNoteType.TouchHold,
            _ => SimaiNoteType.Tap
        };
        if (expression.IsHold)
            simaiNote.holdTime = expression.isZeroLengthHold
                ? 0d
                : getTimeFromBeats(expression.duration);
        simaiNote.noteContent = NormalizeNoteText(noteText);
        return simaiNote;
    }

    // View and the shape detectors read noteContent, which has always been the text
    // without modifiers or D-zone suffixes.
    private static string NormalizeNoteText(string noteText) =>
        NoteModifierParser.RemoveModifiers(
            SlidePathParser.RemoveDZoneSuffixes(noteText));

    private double getSlideTime(SlidePathData path)
    {
        double total = 0d;
        foreach (var segment in path.segments)
        {
            if (string.IsNullOrEmpty(segment.duration))
                continue;
            if (!SlideSyntaxValidator.TryGetLengthSeconds(
                    segment.duration, currentBpm, out var seconds))
                throw new Exception(currentBpm <= 0f
                    ? $"星星时长需要有效 BPM，当前 BPM 为 {currentBpm}：{segment.duration}\n" +
                      $"SLIDE DURATION NEEDS A VALID BPM (current {currentBpm}): {segment.duration}"
                    : $"星星时长写法错误：{segment.duration}\n" +
                      $"INVALID SLIDE DURATION: {segment.duration}");
            total += seconds;
        }
        return total;
    }

    // Hold durations go through the same token parser as Slide durations, so the
    // two can no longer disagree about forms like [#2] or [3##8:1].
    private double getTimeFromBeats(string durationToken)
    {
        if (!SlideSyntaxValidator.TryGetLengthSeconds(
                durationToken, currentBpm, out var seconds))
            throw new Exception(currentBpm <= 0f
                ? $"时长需要有效 BPM，当前 BPM 为 {currentBpm}：{durationToken}\n" +
                  $"DURATION NEEDS A VALID BPM (current {currentBpm}): {durationToken}"
                : $"时长写法错误：{durationToken}\n" +
                  $"INVALID DURATION: {durationToken}");
        return seconds;
    }

    // How long the guide star waits before it starts travelling: a leading
    // "[delay##..." is that delay, otherwise it is one beat of the duration's BPM.
    private double getStarWaitTime(string noteText)
    {
        var open = noteText.IndexOf('[');
        var close = noteText.IndexOf(']');
        double bpm = currentBpm;
        if (open >= 0 && close > open &&
            SlideSyntaxValidator.TryParseDuration(
                noteText.Substring(open, close - open + 1), out var duration))
        {
            if (duration.hasDelay)
                return duration.delay;
            bpm = duration.bpm ?? currentBpm;
        }

        return bpm > 0d ? 60d / bpm : 0d;
    }
}
