// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// Assets/Scripts/UI/ScreenEffectController.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using MajdataEdit;

namespace MaiEditor;

public sealed partial class AlphaScreen
{
    private sealed class EffectTrack
    {
        private readonly List<EffectChange> allEvents;
        private readonly List<EffectChange> legacyEvents = new();
        private readonly List<StateSegment> stateSegments = new();
        private readonly bool triangularEnvelope;
        private int cursor;
        private int stateCursor;
        private float lastTime = float.MinValue;

        public EffectTrack(List<EffectChange> events, bool triangularEnvelope)
        {
            allEvents = events;
            this.triangularEnvelope = triangularEnvelope;
            if (events == null)
                return;

            EffectChange activeSource = null;
            foreach (var item in events)
            {
                if (!item.stateful)
                {
                    legacyEvents.Add(item);
                    continue;
                }

                var startValue = stateSegments.Count == 0
                    ? 0f
                    : stateSegments[^1].ValueAt((float)item.time);
                var source = item.enabled
                    ? item
                    : activeSource ?? (stateSegments.Count > 0 ? stateSegments[^1].Source : null);
                var startParamA = stateSegments.Count == 0
                    ? 0f
                    : stateSegments[^1].ParamAAt((float)item.time);
                var startParamB = stateSegments.Count == 0
                    ? 0f
                    : stateSegments[^1].ParamBAt((float)item.time);
                stateSegments.Add(new StateSegment(item, startValue,
                    item.enabled ? item.intensity : 0f, source,
                    startParamA, startParamB,
                    item.enabled ? item.paramA : 0f,
                    item.enabled ? item.paramB : 0f));
                activeSource = item.enabled ? item : null;
            }
        }

        public float Evaluate(float time) => Evaluate(time, out _);

        public float Evaluate(float time, out EffectChange dominant)
        {
            dominant = null;
            if ((allEvents == null || allEvents.Count == 0))
                return 0f;

            if (time < lastTime)
            {
                cursor = 0;
                stateCursor = 0;
            }
            lastTime = time;

            while (cursor < legacyEvents.Count &&
                   legacyEvents[cursor].time + legacyEvents[cursor].duration < time)
                cursor++;

            var result = 0f;
            for (var i = cursor; i < legacyEvents.Count; i++)
            {
                var item = legacyEvents[i];
                if (item.time > time)
                    break;
                // Events are ordered by start, not end. An older long effect
                // can keep the cursor before an already expired short effect.
                if (time > item.time + item.duration)
                    continue;

                var envelope = MajdataCore.EffectEnvelope.Evaluate(
                    time - (float)item.time, item.duration, item.attack,
                    item.holdTime, item.release, triangularEnvelope);
                var value = item.intensity * envelope;
                if (MathF.Abs(value) > MathF.Abs(result))
                {
                    result = value;
                    dominant = item;
                }
            }

            while (stateCursor + 1 < stateSegments.Count &&
                   stateSegments[stateCursor + 1].Time <= time)
                stateCursor++;

            if (stateCursor < stateSegments.Count && stateSegments[stateCursor].Time <= time)
            {
                var segment = stateSegments[stateCursor];
                var stateValue = segment.ValueAt(time);
                if (MathF.Abs(stateValue) > MathF.Abs(result))
                {
                    result = stateValue;
                    dominant = MathF.Abs(stateValue) > 0.0001f ? segment.Source : null;
                }
            }
            return result;
        }

        public void EvaluateVector(float time, out float x, out float y)
        {
            var amount = Evaluate(time, out var dominant);
            if (stateCursor < stateSegments.Count && stateSegments[stateCursor].Time <= time)
            {
                var segment = stateSegments[stateCursor];
                x = segment.ParamAAt(time);
                y = segment.ParamBAt(time);
                return;
            }

            x = dominant == null ? 0f : dominant.paramA * amount;
            y = dominant == null ? 0f : dominant.paramB * amount;
        }

        // 原版 IsUpcoming 的时间窗；编辑器频繁回拖，直接二分到首个未来事件。
        public bool IsUpcoming(float time, float leadTime)
        {
            if (allEvents == null) return false;
            int lo = 0, hi = allEvents.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (allEvents[mid].time < time) lo = mid + 1;
                else hi = mid;
            }
            return lo < allEvents.Count && (float)allEvents[lo].time - time <= leadTime;
        }

        private sealed class StateSegment
        {
            private readonly float startValue;
            private readonly float targetValue;
            private readonly float startParamA;
            private readonly float startParamB;
            private readonly float targetParamA;
            private readonly float targetParamB;
            private readonly float transition;

            public StateSegment(EffectChange item, float startValue, float targetValue,
                EffectChange source, float startParamA, float startParamB,
                float targetParamA, float targetParamB)
            {
                Time = (float)item.time;
                this.startValue = startValue;
                this.targetValue = targetValue;
                this.startParamA = startParamA;
                this.startParamB = startParamB;
                this.targetParamA = targetParamA;
                this.targetParamB = targetParamB;
                transition = MathF.Max(0f, item.transition);
                Source = source;
            }

            public float Time { get; }
            public EffectChange Source { get; }

            public float ValueAt(float time)
            {
                if (transition <= 0f)
                    return targetValue;
                return float.Lerp(startValue, targetValue,
                    Math.Clamp((time - Time) / transition, 0, 1));
            }

            public float ParamAAt(float time) => Interpolate(startParamA, targetParamA, time);
            public float ParamBAt(float time) => Interpolate(startParamB, targetParamB, time);

            private float Interpolate(float start, float target, float time)
            {
                if (transition <= 0f)
                    return target;
                return float.Lerp(start, target,
                    Math.Clamp((time - Time) / transition, 0, 1));
            }
        }
    }
}
