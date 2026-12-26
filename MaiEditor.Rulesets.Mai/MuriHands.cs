using System.Numerics;

namespace MaiEditor;

public sealed partial class MuriAnalyzer
{
    sealed record Hand(Note Owner, double Start, double Until, int Pad, Trace? Motion = null, Geometry? Path = null)
    {
        Vector2 Direction(double progress)
        {
            var tangent = Path!.Tangent(progress);
            if (!Motion!.Ring) return tangent;
            // 同一圆周上不同模板的折线接缝不一致，按径向量求切线，保留真实旋转方向。
            var point = Path.Point(progress);
            var axis = Vector2.Normalize(new Vector2(-point.Y, point.X));
            return Vector2.Dot(tangent, axis) < 0 ? -axis : axis;
        }

        public bool ForksFrom(Hand other) =>
            Motion is { Wifi: false } && other.Motion is { Wifi: false } && Pad == other.Pad &&
            Math.Abs(Start - other.Start) < epsilon && Math.Abs(Owner.Time - other.Owner.Time) < epsilon &&
            Shares(other, Start) && Vector2.DistanceSquared(Path!.Point(1), other.Path!.Point(1)) > .001f;

        public bool Shares(Hand other, double time)
        {
            if (Motion == null || other.Motion == null)
                return Motion == null && other.Motion == null && Pad == other.Pad;
            if (Motion.Wifi != other.Motion.Wifi) return false;

            // 重合段末端保留最后的共同方向，避免一笔连写时因抬手延迟多算一只手。
            double end = Math.Min(Motion.End, other.Motion.End);
            if (time >= end) time = Math.Max(Math.Max(Start, other.Start), end - tick / 2);
            double p = (time - Start) / (Motion.End - Start);
            double q = (time - other.Start) / (other.Motion.End - other.Start);
            const float merge = 20f / 480;
            return Vector2.DistanceSquared(Path!.Point(p), other.Path!.Point(q)) < merge * merge &&
                Vector2.Dot(Direction(p), other.Direction(q)) > MathF.Cos(MathF.PI / 60);
        }
    }

    void CheckHands()
    {
        if (actions.Count < 3) return;
        actions.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Owner.Position.CompareTo(b.Owner.Position));
        List<Hand> active = [], distinct = [];
        int next = 0;
        double time = actions[0].Start;
        ChartFinding? peak = null;
        while (next < actions.Count || active.Count != 0)
        {
            for (int i = active.Count - 1; i >= 0; i--)
                if (active[i].Until <= time + epsilon) active.RemoveAt(i);
            while (next < actions.Count && actions[next].Start <= time + epsilon)
                active.Add(actions[next++]);

            double change = next < actions.Count ? actions[next].Start : double.PositiveInfinity;
            double step = double.PositiveInfinity;
            bool sharedFork = false;
            distinct.Clear();
            foreach (var hand in active)
            {
                change = Math.Min(change, hand.Until);
                if (active.Count < 3) continue;
                if (hand.Motion != null && hand.Motion.End > time)
                    step = Math.Min(step, Math.Max(tick, (hand.Motion.End - hand.Start) / 512));
                bool shared = false;
                foreach (var other in distinct)
                {
                    if (!hand.Shares(other, time)) continue;
                    if (!sharedFork) sharedFork = hand.ForksFrom(other);
                    shared = true;
                    break;
                }
                if (!shared) distinct.Add(hand);
            }

            // 共头分叉仍在重合段时，另一只手被独立点按占用也值得提示。若长按延续到分叉后，保留峰值。
            bool demand = distinct.Count > 2 || sharedFork && distinct.Count == 2 && distinct.Any(h => h.Motion == null);
            if (demand && (peak == null || distinct.Count > peak.Value.Hands))
            {
                var first = distinct.MinBy(h => (h.Owner.Time, h.Owner.Position))!.Owner;
                var other = distinct.LastOrDefault(h => !ReferenceEquals(h.Owner, first))?.Owner;
                peak = new(first, ChartWarning.MultiTouch, other, distinct.Count);
            }
            else if (!demand && peak is { } found)
            {
                Report(found.Note, found.Kind, found.Related, found.Hands);
                peak = null;
            }
            // 只在三只手可能同时活动时细查轨迹分离，整段空白、Hold 和稀疏长曲直接跳到下个边界。
            double sample = time + step;
            time = sample > time ? Math.Min(change, sample) : change;
        }
    }
}
