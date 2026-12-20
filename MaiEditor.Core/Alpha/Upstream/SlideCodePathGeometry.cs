// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// Assets/Scripts/Notes/SlideCodePathGeometry.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using System;
using System.Collections.Generic;
using MajdataCore;
using System.Numerics;

namespace MaiEditor;

public static class SlideCodePathGeometry
{
    private const float JudgeRadius = 4.8f;
    private const float SampleSpacing = 0.055f;
    private const float Epsilon = 0.001f;
    private static readonly float Cos22_5 = MathF.Cos(MathF.PI / 8f);
    private static readonly float Cos67_5 = MathF.Cos(3f * MathF.PI / 8f);

    private readonly struct Circle
    {
        public Circle(int index, Vector2 center, float radius)
        {
            Index = index;
            Center = center;
            Radius = radius;
        }

        public int Index { get; }
        public Vector2 Center { get; }
        public float Radius { get; }
    }

    public static bool TryBuild(string expression, List<Vector2> target)
    {
        target.Clear();
        if (!SlideCodeParser.TryParse(expression, out var code, out _))
            return false;
        return TryBuild(code, target);
    }

    public static bool TryBuild(SlideCodeData code, List<Vector2> target)
    {
        target.Clear();
        if (code?.instructions == null || code.instructions.Count < 2)
            return false;

        var first = code.instructions[0];
        var currentPoint = Node(first);
        Add(target, currentPoint);
        var onOrbit = false;
        var currentCircle = default(Circle);
        var currentAngle = 0f;
        var direction = 0;

        for (var index = 1; index < code.instructions.Count; index++)
        {
            var instruction = code.instructions[index];
            if (instruction.IsNode)
            {
                var nextPoint = Node(instruction);
                if (!onOrbit)
                {
                    AppendLine(target, currentPoint, nextPoint);
                }
                else if (!ExitOrbit(
                             target, currentCircle, currentAngle,
                             direction, nextPoint, out currentAngle))
                {
                    target.Clear();
                    return false;
                }
                currentPoint = nextPoint;
                onOrbit = false;
                continue;
            }

            var nextCircle = Orbit(instruction.parameter);
            var nextDirection = instruction.command == SlideCodeCommand.P ? 1 : -1;
            if (!onOrbit)
            {
                if (!EnterOrbit(
                        target, currentPoint, nextCircle,
                        nextDirection, out currentAngle))
                {
                    target.Clear();
                    return false;
                }
                currentCircle = nextCircle;
                direction = nextDirection;
                onOrbit = true;
                continue;
            }

            if (direction != nextDirection ||
                !TransferOrbit(
                    target, currentCircle, currentAngle, nextCircle,
                    direction, out currentAngle))
            {
                target.Clear();
                return false;
            }
            currentCircle = nextCircle;
        }

        return !onOrbit && target.Count >= 2;
    }

    public static bool AppendSingleOrbit(
        List<Vector2> target,
        Vector2 start,
        Vector2 end,
        int orbitIndex,
        bool counterClockwise)
    {
        var route = new List<Vector2>();
        var circle = Orbit(orbitIndex);
        Add(route, start);
        var direction = counterClockwise ? 1 : -1;
        if (!EnterOrbit(route, start, circle, direction, out var angle) ||
            !ExitOrbit(route, circle, angle, direction, end, out _))
            return false;
        var first = target.Count == 0 ? 0 : 1;
        for (var index = first; index < route.Count; index++)
            Add(target, route[index]);
        return true;
    }

    private static bool EnterOrbit(
        List<Vector2> target,
        Vector2 point,
        Circle circle,
        int direction,
        out float angle)
    {
        var relative = point - circle.Center;
        var distance = relative.Length();
        if (distance < circle.Radius - Epsilon)
        {
            angle = 0f;
            return false;
        }
        var pointAngle = MathF.Atan2(relative.Y, relative.X);
        if (MathF.Abs(distance - circle.Radius) <= Epsilon)
        {
            angle = pointAngle;
            return true;
        }

        var offset = MathF.Acos(Math.Clamp(circle.Radius / distance, -1f, 1f));
        angle = pointAngle + direction * offset;
        AppendLine(target, point, Point(circle, angle));
        return true;
    }

    private static bool ExitOrbit(
        List<Vector2> target,
        Circle circle,
        float currentAngle,
        int direction,
        Vector2 point,
        out float exitAngle)
    {
        var relative = point - circle.Center;
        var distance = relative.Length();
        if (distance < circle.Radius - Epsilon)
        {
            exitAngle = 0f;
            return false;
        }
        var pointAngle = MathF.Atan2(relative.Y, relative.X);
        if (MathF.Abs(distance - circle.Radius) <= Epsilon)
        {
            exitAngle = pointAngle;
        }
        else
        {
            var offset = MathF.Acos(Math.Clamp(circle.Radius / distance, -1f, 1f));
            exitAngle = pointAngle - direction * offset;
        }

        var sweep = DirectedSweep(
            currentAngle, exitAngle, direction, forceFullWhenSame: false);
        AppendArc(target, circle, currentAngle, sweep, direction);
        AppendLine(target, Point(circle, exitAngle), point);
        return true;
    }

    private static bool TransferOrbit(
        List<Vector2> target,
        Circle current,
        float currentAngle,
        Circle next,
        int direction,
        out float nextAngle)
    {
        if (current.Index == next.Index)
        {
            AppendArc(
                target, current, currentAngle, currentAngle,
                direction, forceFullWhenSame: true);
            nextAngle = currentAngle;
            return true;
        }
        if (current.Index == 0 && next.Index == 9 ||
            current.Index == 9 && next.Index == 0)
        {
            nextAngle = 0f;
            return false;
        }
        if (current.Index == 9 || next.Index == 9)
            return TransferOuterOrbit(
                target, current, currentAngle, next, direction, out nextAngle);

        var delta = next.Center - current.Center;
        var distance = delta.Length();
        if (distance <= Epsilon)
        {
            nextAngle = 0f;
            return false;
        }
        var ratio = Math.Clamp(
            (current.Radius - next.Radius) / distance, -1f, 1f);
        var tangentAngle = MathF.Atan2(delta.Y, delta.X) -
                           direction * MathF.Acos(ratio);
        AppendArc(target, current, currentAngle, tangentAngle, direction, false);
        AppendLine(
            target, Point(current, tangentAngle), Point(next, tangentAngle));
        nextAngle = tangentAngle;
        return true;
    }

    private static bool TransferOuterOrbit(
        List<Vector2> target,
        Circle current,
        float currentAngle,
        Circle next,
        int direction,
        out float nextAngle)
    {
        var inner = current.Index == 9 ? next : current;
        if (inner.Index is < 1 or > 8)
        {
            nextAngle = 0f;
            return false;
        }

        var b = Cos22_5 * 0.5f;
        var a = 1f - b;
        // MajdataPlay SlideGeo.TransferOutData: the connector is fixed by
        // orbit and direction, never selected by shortest travel from the head.
        var gamma = MathF.PI / 4f;
        var s = (a * a + b * b - 2f * a * b * MathF.Cos(gamma)) /
                (2f * a - 2f * b * MathF.Cos(gamma));
        var connectorRadius = JudgeRadius * (b + s);
        var connectorCenterDistance = JudgeRadius * (a - s);
        var transferAngle = MathF.Acos(Math.Clamp(
            (s * s + b * b - (a - s) * (a - s)) / (2f * b * s), -1f, 1f));
        var outwardDirection = current.Index == 9 ? -direction : direction;
        var innerAngle = OrbitAngle(inner.Index) - outwardDirection * transferAngle;
        var outerAngle = OrbitAngle(inner.Index) + outwardDirection * gamma;
        var connector = new Circle(-1, Polar(connectorCenterDistance, outerAngle), connectorRadius);

        if (current.Index != 9)
        {
            AppendArc(
                target, current, currentAngle, innerAngle,
                direction, false);
            AppendArc(
                target, connector,
                innerAngle,
                outerAngle,
                direction, false);
            nextAngle = outerAngle;
        }
        else
        {
            AppendArc(
                target, current, currentAngle, outerAngle,
                direction, true);
            AppendArc(
                target, connector,
                outerAngle,
                innerAngle,
                direction, false);
            nextAngle = innerAngle;
        }
        return true;
    }

    private static Vector2 Node(SlideCodeInstruction instruction)
    {
        if (instruction.endpoint != null && (instruction.endpoint.IsTouch || instruction.endpoint.isDZone))
        {
            var point = SlideCodeParser.EndpointPosition(instruction.endpoint);
            return new Vector2((float)point.Real, (float)point.Imaginary);
        }
        if (instruction.command == SlideCodeCommand.C)
            return Vector2.Zero;
        var radius = instruction.command == SlideCodeCommand.B
            ? JudgeRadius * Cos67_5 / Cos22_5
            : JudgeRadius;
        return Polar(radius, KeyAngle(instruction.parameter));
    }

    private static Circle Orbit(int index)
    {
        if (index == 0)
            return new Circle(0, Vector2.Zero, JudgeRadius * Cos67_5);
        if (index == 9)
            return new Circle(9, Vector2.Zero, JudgeRadius);
        var radius = JudgeRadius * Cos22_5 * 0.5f;
        return new Circle(index, Polar(radius, OrbitAngle(index)), radius);
    }

    private static float KeyAngle(int index) =>
        (112.5f - index * 45f) * (MathF.PI / 180f);

    private static float OrbitAngle(int index) =>
        (135f - index * 45f) * (MathF.PI / 180f);

    private static Vector2 Polar(float radius, float angle) =>
        new(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);

    private static Vector2 Point(Circle circle, float angle) =>
        circle.Center + Polar(circle.Radius, angle);

    private static void AppendLine(
        List<Vector2> target, Vector2 start, Vector2 end)
    {
        var count = Math.Max(
            1, (int)MathF.Ceiling(Vector2.Distance(start, end) / SampleSpacing));
        for (var index = 1; index <= count; index++)
            Add(target, Vector2.Lerp(start, end, index / (float)count));
    }

    private static void AppendArc(
        List<Vector2> target,
        Circle circle,
        float startAngle,
        float endAngle,
        int direction,
        bool forceFullWhenSame)
    {
        var sweep = DirectedSweep(
            startAngle, endAngle, direction, forceFullWhenSame);
        AppendArc(target, circle, startAngle, sweep, direction);
    }

    private static void AppendArc(
        List<Vector2> target,
        Circle circle,
        float startAngle,
        float sweep,
        int direction)
    {
        var count = Math.Max(
            1, (int)MathF.Ceiling(circle.Radius * sweep / SampleSpacing));
        var signedSweep = sweep * direction;
        for (var index = 1; index <= count; index++)
            Add(target, Point(
                circle, startAngle + signedSweep * (index / (float)count)));
    }

    private static float Repeat(float value, float length) =>
        value - MathF.Floor(value / length) * length;

    private static float DirectedSweep(
        float startAngle,
        float endAngle,
        int direction,
        bool forceFullWhenSame)
    {
        var delta = direction > 0
            ? Repeat(endAngle - startAngle, MathF.PI * 2f)
            : Repeat(startAngle - endAngle, MathF.PI * 2f);
        if (forceFullWhenSame && delta < Epsilon)
            return MathF.PI * 2f;
        return delta;
    }

    private static void Add(List<Vector2> target, Vector2 point)
    {
        var value = point;
        if (target.Count == 0 ||
            (target[^1] - value).LengthSquared() > 0.000001f)
            target.Add(value);
    }
}
