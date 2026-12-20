// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// Assets/Scripts/Notes/SlideDrop.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using System.Numerics;

namespace MaiEditor;

public sealed partial class Geometry
{
    static float SignedAngle(Vector2 a, Vector2 b) => MathF.Atan2(a.X * b.Y - a.Y * b.X,
        Vector2.Dot(a, b)) * 180 / MathF.PI;

    internal static Vector2[] BuildLightningRoute(
        IReadOnlyList<Vector2> originalRoute,
        Vector2 start,
        Vector2 end)
    {
        var firstCorner = -1;
        var lastCorner = -1;
        for (var i = 1; i < originalRoute.Count - 1; i++)
        {
            var incoming = originalRoute[i] - originalRoute[i - 1];
            var outgoing = originalRoute[i + 1] - originalRoute[i];
            if (incoming.LengthSquared() <= 0.0001f || outgoing.LengthSquared() <= 0.0001f)
                continue;
            if (MathF.Abs(SignedAngle(incoming, outgoing)) < 30f)
                continue;
            if (firstCorner < 0)
                firstCorner = i;
            lastCorner = i;
        }

        if (firstCorner < 1 || lastCorner <= firstCorner ||
            lastCorner >= originalRoute.Count - 1)
            return [start, end];

        // Preserve the two authored corners themselves. Resampling this polyline
        // here can place one route edge across a corner and creates a fourth,
        // diagonal direction that does not exist in the original s/z route.
        return new[]
        {
            start,
            originalRoute[firstCorner],
            originalRoute[lastCorner],
            end
        };
    }

    internal static Vector2[] BuildAdaptiveTangentCircleRoute(
        IReadOnlyList<Vector2> originalRoute,
        Vector2 start,
        Vector2 end,
        bool centerAtOrigin,
        float maxStep = 0.08f)
        => BuildAdaptiveTangentCircleRoute(
            originalRoute, start, end, centerAtOrigin, null, maxStep);

    internal static Vector2[] BuildAdaptiveTangentCircleRouteAround(
        IReadOnlyList<Vector2> originalRoute,
        Vector2 start,
        Vector2 end,
        Vector2 center,
        float maxStep = 0.08f)
        => BuildAdaptiveTangentCircleRoute(
            originalRoute, start, end, false, center, maxStep);

    private static Vector2[] BuildAdaptiveTangentCircleRoute(
        IReadOnlyList<Vector2> originalRoute,
        Vector2 start,
        Vector2 end,
        bool centerAtOrigin,
        Vector2? requestedCenter,
        float maxStep)
    {
        maxStep = MathF.Max(0.01f, maxStep);
        if (!TryFindCircleSection(
                originalRoute,
                out var circleStart,
                out var circleEnd,
                out var sourceCenter,
                out var radius,
                out var direction,
                centerAtOrigin))
        {
            return BuildSampledLine(start, end, maxStep);
        }

        var center = requestedCenter ?? sourceCenter;
        var centerOffset = center - sourceCenter;
        if (
            !TryGetDirectedTangentPoint(
                center, radius, start,
                originalRoute[circleStart] + centerOffset,
                direction, true, out var entry) ||
            !TryGetDirectedTangentPoint(
                center, radius, end,
                originalRoute[circleEnd] + centerOffset,
                direction, false, out var exit))
        {
            return BuildSampledLine(start, end, maxStep);
        }

        var points = new List<Vector2>();
        AppendSampledLine(points, start, entry, maxStep, includeStart: true);

        var startAngle = MathF.Atan2(entry.Y - center.Y, entry.X - center.X);
        var endAngle = MathF.Atan2(exit.Y - center.Y, exit.X - center.X);
        var sourceSweep = MeasureRouteSweep(
            originalRoute, circleStart, circleEnd, sourceCenter, direction);
        var sweep = PreserveRouteTurns(
            GetDirectedSweep(startAngle, endAngle, direction),
            sourceSweep,
            direction);
        var arcLength = MathF.Abs(sweep) * radius;
        var arcSegments = Math.Max(1, (int)MathF.Ceiling(arcLength / maxStep));
        for (var i = 1; i <= arcSegments; i++)
        {
            var progress = i / (float)arcSegments;
            var angle = startAngle + sweep * progress;
            points.Add(new Vector2(
                center.X + MathF.Cos(angle) * radius,
                center.Y + MathF.Sin(angle) * radius));
        }

        AppendSampledLine(points, exit, end, maxStep, includeStart: false);
        points[0] = start;
        points[^1] = end;
        return points.ToArray();
    }

    private static Vector2[] BuildSampledLine(
        Vector2 start, Vector2 end, float maxStep)
    {
        var points = new List<Vector2>();
        AppendSampledLine(points, start, end, maxStep, includeStart: true);
        return points.ToArray();
    }

    private static void AppendSampledLine(
        ICollection<Vector2> points,
        Vector2 start,
        Vector2 end,
        float maxStep,
        bool includeStart)
    {
        var length = Vector2.Distance(start, end);
        var segments = Math.Max(1, (int)MathF.Ceiling(length / maxStep));
        var first = includeStart ? 0 : 1;
        for (var i = first; i <= segments; i++)
            points.Add(Vector2.Lerp(start, end, i / (float)segments));
    }

    private static bool TryFindCircleSection(
        IReadOnlyList<Vector2> route,
        out int sectionStart,
        out int sectionEnd,
        out Vector2 center,
        out float radius,
        out float direction,
        bool centerAtOrigin)
    {
        sectionStart = 0;
        sectionEnd = 0;
        center = Vector2.Zero;
        radius = 0f;
        direction = 1f;
        if (route.Count < 6)
            return false;

        var bestStart = -1;
        var bestEnd = -1;
        var bestDirection = 0f;
        var currentStart = -1;
        var currentDirection = 0f;
        for (var i = 1; i < route.Count - 1; i++)
        {
            var incoming = route[i] - route[i - 1];
            var outgoing = route[i + 1] - route[i];
            if (incoming.LengthSquared() <= 0.0001f || outgoing.LengthSquared() <= 0.0001f)
                continue;

            var turn = SignedAngle(incoming, outgoing);
            var turnDirection = MathF.Sign(turn);
            var isCircleTurn = MathF.Abs(turn) >= 4f && MathF.Abs(turn) <= 30f;
            if (isCircleTurn && (currentStart < 0 || turnDirection == currentDirection))
            {
                if (currentStart < 0)
                {
                    currentStart = i;
                    currentDirection = turnDirection;
                }
                continue;
            }

            if (currentStart >= 0 &&
                (bestStart < 0 || i - 1 - currentStart > bestEnd - bestStart))
            {
                bestStart = currentStart;
                bestEnd = i - 1;
                bestDirection = currentDirection;
            }
            currentStart = isCircleTurn ? i : -1;
            currentDirection = isCircleTurn ? turnDirection : 0f;
        }

        if (currentStart >= 0 &&
            (bestStart < 0 || route.Count - 2 - currentStart > bestEnd - bestStart))
        {
            bestStart = currentStart;
            bestEnd = route.Count - 2;
            bestDirection = currentDirection;
        }

        if (bestStart < 0 || bestEnd - bestStart < 2)
            return false;

        sectionStart = bestStart;
        sectionEnd = bestEnd;
        if (centerAtOrigin)
        {
            center = new Vector2(0f, 0f);
            radius = 0f;
            for (var i = sectionStart; i <= sectionEnd; i++)
                radius += Vector2.Distance(Vector2.Zero, route[i]);
            radius /= sectionEnd - sectionStart + 1f;
        }
        else if (!TryFitCircle(route, sectionStart, sectionEnd, out center, out radius))
        {
            return false;
        }

        direction = bestDirection;
        return true;
    }

    private static bool TryFitCircle(
        IReadOnlyList<Vector2> points,
        int start,
        int end,
        out Vector2 center,
        out float radius)
    {
        center = Vector2.Zero;
        radius = 0f;
        double xx = 0d, xy = 0d, x = 0d;
        double yy = 0d, y = 0d, count = 0d;
        double xb = 0d, yb = 0d, b = 0d;
        for (var i = start; i <= end; i++)
        {
            var px = (double)points[i].X;
            var py = (double)points[i].Y;
            var value = px * px + py * py;
            xx += 4d * px * px;
            xy += 4d * px * py;
            x += 2d * px;
            yy += 4d * py * py;
            y += 2d * py;
            count += 1d;
            xb += 2d * px * value;
            yb += 2d * py * value;
            b += value;
        }

        var determinant = Determinant3(xx, xy, x, xy, yy, y, x, y, count);
        if (Math.Abs(determinant) <= 0.000001d)
            return false;

        var cx = Determinant3(xb, xy, x, yb, yy, y, b, y, count) / determinant;
        var cy = Determinant3(xx, xb, x, xy, yb, y, x, b, count) / determinant;
        var constant = Determinant3(xx, xy, xb, xy, yy, yb, x, y, b) / determinant;
        var radiusSquared = cx * cx + cy * cy + constant;
        if (radiusSquared <= 0.000001d)
            return false;

        center = new Vector2((float)cx, (float)cy);
        radius = MathF.Sqrt((float)radiusSquared);
        return true;
    }

    private static double Determinant3(
        double a, double b, double c,
        double d, double e, double f,
        double g, double h, double i)
        => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);

    private static bool TryGetDirectedTangentPoint(
        Vector2 center,
        float radius,
        Vector2 point,
        Vector2 preferred,
        float direction,
        bool entering,
        out Vector2 tangent)
    {
        tangent = preferred;
        var delta = point - center;
        var distanceSquared = delta.X * delta.X + delta.Y * delta.Y;
        var radiusSquared = radius * radius;
        if (distanceSquared < radiusSquared - 0.0001f)
            return false;
        if (MathF.Abs(distanceSquared - radiusSquared) <= 0.0001f)
        {
            tangent = point;
            return true;
        }

        var baseScale = radiusSquared / distanceSquared;
        var offsetScale = radius * MathF.Sqrt(distanceSquared - radiusSquared) /
                          distanceSquared;
        var basePoint = center + delta * baseScale;
        var perpendicular = new Vector2(-delta.Y, delta.X);
        var first = basePoint + perpendicular * offsetScale;
        var second = basePoint - perpendicular * offsetScale;

        float Continuity(Vector2 candidate)
        {
            var radial = candidate - center;
            var circleDirection = direction >= 0f
                ? new Vector2(-radial.Y, radial.X)
                : new Vector2(radial.Y, -radial.X);
            var lineDirection = entering
                ? candidate - point
                : point - candidate;
            if (circleDirection.LengthSquared() <= 0.000001f ||
                lineDirection.LengthSquared() <= 0.000001f)
                return 1f;
            return Vector2.Dot(
                Vector2.Normalize(circleDirection),
                Vector2.Normalize(lineDirection));
        }

        var firstScore = Continuity(first);
        var secondScore = Continuity(second);
        if (MathF.Abs(firstScore - secondScore) <= 0.0001f)
            tangent = (first - preferred).LengthSquared() <=
                      (second - preferred).LengthSquared()
                ? first
                : second;
        else
            tangent = firstScore > secondScore ? first : second;
        return true;
    }

    private static float GetDirectedSweep(float start, float end, float direction)
    {
        var sweep = end - start;
        if (direction >= 0f)
        {
            while (sweep < 0f)
                sweep += MathF.PI * 2f;
        }
        else
        {
            while (sweep > 0f)
                sweep -= MathF.PI * 2f;
        }
        return sweep;
    }

    private static float MeasureRouteSweep(
        IReadOnlyList<Vector2> route,
        int start,
        int end,
        Vector2 center,
        float direction)
    {
        var sweep = 0f;
        for (var index = start + 1; index <= end; index++)
        {
            var previous = route[index - 1] - center;
            var current = route[index] - center;
            if (previous.LengthSquared() <= 0.000001f ||
                current.LengthSquared() <= 0.000001f)
                continue;
            var delta = SignedAngle(previous, current) * (MathF.PI / 180);
            if (direction >= 0f && delta < 0f)
                delta += MathF.PI * 2f;
            else if (direction < 0f && delta > 0f)
                delta -= MathF.PI * 2f;
            sweep += delta;
        }
        return sweep;
    }

    private static float PreserveRouteTurns(
        float sweep,
        float sourceSweep,
        float direction)
    {
        var turn = direction >= 0f ? MathF.PI * 2f : -MathF.PI * 2f;
        while (MathF.Abs(sweep) + MathF.PI < MathF.Abs(sourceSweep))
            sweep += turn;
        return sweep;
    }
}
