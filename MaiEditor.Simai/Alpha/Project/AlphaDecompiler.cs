using System.Text;
using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

public static partial class AlphaDecompiler
{
    internal static string LayerName(IEnumerable<ScoreEvent> values, int stream)
    {
        bool note = false, noise = true, fake = false, image = false;
        foreach (var item in values)
        {
            if (item.Note)
            {
                note = true;
                noise &= item.Raw.StartsWith('X') || item.Raw.StartsWith('x');
                image |= item.Raw.Contains("~[") && item.Raw.Contains(".png", StringComparison.OrdinalIgnoreCase);
            }
            if (item.Name == "FAKE" && item.Raw.Contains("True", StringComparison.OrdinalIgnoreCase)) fake = true;
        }
        return (!note ? "演出" : noise ? "噪域" : image ? "贴图" : fake ? "假物件" : "叠加流") + " " + stream;
    }

    internal static AlphaDifficulty Describe(string source, ProjectClock clock, List<ProjectLayer> meta, List<ScoreEvent> items,
        Dictionary<int,Dictionary<string,string>> inline, List<Automation> automations, List<(string Name, SourceRange Span)> calls)
    {
        var layers = new ProjectLayer[meta.Count];
        var contents = items.ToLookup(e => e.Source.Layer);
        var spans = new List<ProjectClip>();
        var generated = items.Where(e => e.Source.Kind is "use" or "repeat" or "preset").ToLookup(e => e.Source.Start);
        for (int i = 0; i < layers.Length; i++)
        {
            var layer = meta[i];
            var notes = contents[i].Where(e => e.Note).Select((e,j) =>
                new ProjectNote(layer.Id + "_" + j, clock.Beat(e.Time), e.Raw, e.Source.Start, inline.GetValueOrDefault(e.Stream))).ToArray();
            layers[i] = layer with { Notes = notes, Streams = layer.Streams.Concat(contents[i].Select(e => e.Stream)).Distinct().ToArray() };
            Dictionary<string, int> pending = [];
            Dictionary<(string Cmd, string Target, int Stream), List<(ScoreEvent Event, string[] Values)>> tracks = [];
            foreach (var e in contents[i].Where(e => !e.Note && !e.Tempo && !e.Directive).OrderBy(e => e.Time))
            {
                int star = e.Raw.IndexOf('*');
                if (star < 0) continue;
                string body = e.Raw[(star + 1)..^1];
                if (!e.Global && e.Source.Kind is not ("curve" or "inline"))
                {
                    string cmd = e.Name is "ALPHAV" or "SIZEV" or "ANGLEV" or "COLORV" ? e.Name[..^1] : e.Name;
                    if (AutomationSource.Channels.Contains(cmd))
                    {
                        foreach (string value in Split(body))
                        {
                            int at = value.IndexOf('=');
                            string target = at < 0 ? "" : value[..at].Trim();
                            string raw = value[(at + 1)..].Trim();
                            var parts = raw.StartsWith('(') && raw.EndsWith(')') ? Split(raw[1..^1]) : [raw];
                            if (parts.Length == 2) parts = [raw];
                            if (!tracks.TryGetValue((e.Name, target, e.Stream), out var track)) tracks[(e.Name, target, e.Stream)] = track = [];
                            track.Add((e,parts));
                        }
                    }
                }
                if (!e.Global) continue;
                var args = AlphaArgument.Parse(e.Raw);
                var mode = Split(AlphaCommandGrammar.Unwrap(body)).FirstOrDefault()?.ToLowerInvariant();
                string duration = args.LastOrDefault(a => a.Kind == AlphaValueKind.Duration)?.Value ?? "";
                double beat = clock.Beat(e.Time);
                if (mode == "false" && pending.Remove(e.Name, out int j))
                {
                    spans[j] = spans[j] with { EndBeat = beat, StopSource = e.Source.Start, FadeOut = duration };
                    continue;
                }
                if (mode == "true") pending[e.Name] = spans.Count;
                double end = AlphaCommandGrammar.TryParseDuration(duration, (float)e.Bpm, out float seconds)
                    ? clock.Beat(e.Time + seconds * 1000) : beat;
                spans.Add(new("clip_" + spans.Count, layer.Id, e.Name, mode switch
                {
                    "true" => "Span", "instant" => "Instant", _ => "Step"
                }, beat, end, duration, "", e.Raw, e.Source.Start));
            }

            foreach (var (channel, changes) in tracks)
            {
                if (changes.Count < 2 && changes[0].Values.Length < 3 &&
                    changes[0].Event.Source.Kind is "object" or "inline" or "preset") continue;
                List<CurveKey> keys = [];
                foreach (var (e, values) in changes)
                {
                    if (values.Length == 0 || values[0].Equals("NULL", StringComparison.OrdinalIgnoreCase)) continue;
                    double beat = clock.Beat(e.Time);
                    while (keys.Count > 0 && keys[^1].Beat >= beat - 1e-8) keys.RemoveAt(keys.Count - 1);
                    bool curved = values.Length >= 3;
                    keys.Add(new(beat, values[0], curved ? values.ElementAtOrDefault(3) ?? "linear" : "step",
                        values.Length >= 5 ? (float)Number(values[4]) : 2));
                    if (curved && AlphaCommandGrammar.TryParseDuration(values[2], (float)e.Bpm, out float sec) && sec > 0)
                        keys.Add(new(clock.Beat(e.Time + 1000 * sec), values[1]));
                }
                if (keys.Count == 0) continue;
                bool live = channel.Cmd is "ALPHAV" or "SIZEV" or "COLORV" or "ANGLEV";
                automations.Add(new("curve_" + automations.Count, layer.Id, live ? channel.Cmd[..^1] : channel.Cmd,
                    channel.Target, live, [.. keys], changes[0].Event.Source.Start, 0));
            }
        }

        return new()
        {
            Source = source, Layers = layers, Clips = [.. spans], Automations = [.. automations],
            BaseTempos = items.Where(e => e.Stream == 0 && e.Tempo).Select(e =>
                new AlphaTempo(clock.Beat(e.Time), e.Bpm, clock.Meter(e.Time))).ToArray(),
            Patterns = calls.Select(c =>
            {
                var events = generated[c.Span.Start];
                double start = events.Any() ? events.Min(e => e.Time) : clock.First;
                double end = events.Any() ? events.Max(e => e.Time) : start;
                return new AlphaPattern(c.Name, c.Span.Start, c.Span.Length, source[c.Span.Start..c.Span.End],
                    clock.Beat(start), clock.Beat(end));
            }).ToArray()
        };
    }
}
