using MajdataCore;
using System.Text;

namespace MaiEditor;

public enum AlphaTool
{
    DTap, DHold, DSlide, TouchSlide, Code, Orbit, Reverse, Loops, Noise, Borrow, Radius, Skin
}

// 单次手势同时捕获触摸区、普通键和半键，工具决定哪一个写进原文。
public readonly record struct AlphaAnchor(int Lane, int Half, string Sensor, float Radius, string Shape = "-", int Target = 0)
{
    public string Zone(bool forceD = false, bool touch = false) => Target switch
    {
        1 => Lane.ToString(), 2 => Half + "d", 3 => Sensor,
        _ when forceD => Half + "d", _ when touch || Radius < .94f => Sensor, _ => Lane.ToString()
    };

    public string Orbit => Radius < .18f ? "0" : Radius >= .94f ? "9" : Half.ToString();
    public string Control => Shape switch
    {
        "P" or "Q" => Shape + Orbit,
        "A" or "B" => Shape + Lane,
        "C" => "C",
        _ => Radius < .18f ? "C" : (Radius < .69f ? "B" : "A") + Lane
    };
    public string Offset => SlidePathParser.FormatRadiusOverride(Math.Clamp(MathF.Round(Radius * 4.8f, 2), .01f, SlidePathParser.MaxRadiusOverride));
}

public static class AlphaStroke
{
    // 按已经解析的结构选择主图标。普通 Touch 的 D1 和半键 1d 含义不同。
    public static AlphaTool? ToolFor(Note note)
    {
        if (note.Alpha is not { } head) return null;
        if (note.Noise) return AlphaTool.Noise;
        if (note.Carrier) return AlphaTool.Borrow;

        bool touch = head.isTouchSlide, half = note.DKey || head.isDZoneEnd;
        bool skin = !string.IsNullOrEmpty(head.noteSkin), radius = head.touchRadius > 0;
        foreach (var slide in note.Slides)
        {
            foreach (var part in slide.Parts)
            {
                switch (part.Shape)
                {
                    case "SC": return AlphaTool.Code;
                    case "P" or "Q": return AlphaTool.Orbit;
                    case "rp" or "rq": return AlphaTool.Reverse;
                    case ['>' or '<', _, ..]: return AlphaTool.Loops;
                }
                if (part.Alpha is not { } path) continue;
                touch |= path.start.IsTouch || path.end.IsTouch;
                half |= path.start.isDZone || path.end.isDZone || path.middle.isDZone;
                skin |= path.start.HasSkin || path.end.HasSkin;
                radius |= path.start.HasCustomRadius || path.end.HasCustomRadius;
            }
        }
        if (touch) return AlphaTool.TouchSlide;
        if (half && note.Slides.Count > 0) return AlphaTool.DSlide;
        if (note.DKey) return note.IsHold ? AlphaTool.DHold : AlphaTool.DTap;
        if (radius) return AlphaTool.Radius;
        if (skin) return AlphaTool.Skin;
        return null;
    }

    public static bool IsPath(AlphaTool tool) => tool is AlphaTool.DSlide or AlphaTool.TouchSlide or AlphaTool.Code or
        AlphaTool.Orbit or AlphaTool.Reverse or AlphaTool.Loops or AlphaTool.Borrow;

    public static string Next(AlphaTool tool, int count) => tool switch
    {
        AlphaTool.Borrow when count == 0 => Ui.Tr("载体"),
        AlphaTool.Borrow when count == 1 => Ui.Tr("轨迹起点"),
        _ when count == 0 => Ui.Tr("起点"),
        AlphaTool.Orbit when count % 2 == 1 => Ui.Tr("绕圆"),
        AlphaTool.Code when count == 1 => Ui.Tr("控制点"),
        _ => Ui.Tr("终点")
    };

    public static bool Complete(AlphaTool tool, int count) => tool switch
    {
        AlphaTool.Borrow or AlphaTool.Code => count >= 3,
        AlphaTool.Orbit => count >= 3 && count % 2 == 1,
        _ => count >= (IsPath(tool) ? 2 : 1)
    };

    public static string Build(AlphaTool tool, IReadOnlyList<AlphaAnchor> anchors, string duration,
        string flags = "", string pathFlags = "", string skin = "")
    {
        if (!Complete(tool, anchors.Count)) throw new FormatException(Ui.Tr("请选择") + Next(tool, anchors.Count));
        string Endpoint(AlphaAnchor a) => tool == AlphaTool.Loops ? a.Sensor : a.Zone(tool == AlphaTool.DSlide, tool == AlphaTool.TouchSlide);
        var head = anchors[0];
        switch (tool)
        {
            case AlphaTool.DTap: return head.Half + "d" + flags;
            case AlphaTool.DHold: return head.Half + "d" + flags + "h[" + duration + "]";
            case AlphaTool.Noise: return "X" + head.Sensor + (duration.Length > 0 ? $"[{duration}]" : "");
            case AlphaTool.Radius:
                if (head.Sensor == "C") throw new FormatException(Ui.Tr("中心区没有可调整的径向位置"));
                return head.Sensor + head.Offset + flags;
            case AlphaTool.Skin:
                if (!SlidePathParser.IsSkinPathUsable(skin, out string file))
                    throw new FormatException(Ui.Tr("选择曲包内的贴图"));
                return head.Zone() + "~[" + file + "]" + flags;
        }

        var result = new StringBuilder(Endpoint(head)).Append(flags);
        if (tool == AlphaTool.Borrow) result.Append("~[").Append(Endpoint(anchors[1]));
        if (tool == AlphaTool.Code)
        {
            for (int i = 1; i < anchors.Count - 1; i++) result.Append(anchors[i].Control);
            result.Append('K').Append(Endpoint(anchors[^1]));
        }
        else if (tool == AlphaTool.Orbit)
        {
            for (int i = 1; i < anchors.Count; i += 2)
            {
                var orbit = anchors[i];
                result.Append(orbit.Shape == "Q" ? 'Q' : 'P').Append(orbit.Orbit).Append(Endpoint(anchors[i + 1]));
            }
        }
        else
        {
            for (int i = tool == AlphaTool.Borrow ? 2 : 1; i < anchors.Count; i++)
            {
                var a = anchors[i];
                result.Append(a.Shape).Append(Endpoint(a));
            }
        }
        result.Append('[').Append(duration).Append(']').Append(pathFlags);
        if (tool == AlphaTool.Borrow) result.Append(']');
        return result.ToString();
    }
}
