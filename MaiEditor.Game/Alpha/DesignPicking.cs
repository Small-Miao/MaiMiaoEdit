namespace MaiEditor;

public partial class Studio
{
    readonly List<ClipHit> designPicks = [];
    AlphaToken? previewEffect;
    Vector2 designPickOrigin;
    double designHoverSince;

    ClipHit DesignHitAt(Vector2 p)
    {
        designPicks.Clear();
        foreach (var hit in designHits)
        {
            if (!InDesignStream(hit.Clip.Token)) continue;
            if (p.X < hit.Left || p.X > hit.Right + 1 || Math.Abs(p.Y - hit.Y) >= designHeight / 2f) continue;
            if (alphaDesk == null || alphaDesk.Matches(hit.Clip))
                designPicks.Add(hit);
        }
        if (designPicks.Count == 0) return default;
        foreach (var hit in designPicks)
            if (visibleSelection.Contains(hit.Clip.Token.Position)) return hit;
        // 靠近起点时优先新开始的片段，同拍则保持源顺序。
        int index = designPicks.Count - 1;
        while (index > 0 && designPicks[index - 1].Clip.Start == designPicks[index].Clip.Start) index--;
        return designPicks[index];
    }

    void UpdateDesignPicks()
    {
        if (Playing || designDrag != null || drag.Length > 0 || alphaDesk != null || designShelf == null)
        {
            if (chooser) ClosePopup();
            designHoverSince = Clock.CurrentTime;
            return;
        }
        if (chooser)
        {
            if (InPopup(mouse) || Math.Abs(mouse.Y - popupAnchor.Y) < 24 && Math.Abs(mouse.X - popupAnchor.X) < 18)
                return;
            ClosePopup();
            designHoverSince = Clock.CurrentTime;
        }
        if (!Over(trackGutter, NoteTracks.Top, trackWidth, NoteTracks.Bottom - NoteTracks.Top)) return;

        var hit = DesignHitAt(mouse);
        if (designPicks.Count < 2 || Vector2.Distance(mouse, designPickOrigin) >= 4)
        {
            designPickOrigin = mouse;
            designHoverSince = Clock.CurrentTime;
        }
        if (designPicks.Count < 2) return;
        float x = Math.Clamp(mouse.X - 30, trackGutter + 32, timelineW - 32), y = Math.Max(52, hit.Y - 18);
        Box(x - 32, y - 10, 64, 20, ink, .98f, 6);
        Label($"{designPicks.IndexOf(hit) + 1}/{designPicks.Count}", x, y, 13, cyan, true, true, 60);
        if (cfg.HoverDelay > 0 && Clock.CurrentTime - designHoverSince >= cfg.HoverDelay)
            ShowDesignChoices(designPickOrigin, true);
    }

    void ShowDesignChoices(Vector2 origin, bool hover)
    {
        IEnumerable<Option> Options()
        {
            foreach (var hit in designPicks)
            {
                var t = hit.Clip.Token;
                string stream = t.Stream == 0 ? Ui.Tr("主谱") : Ui.Tr("流 ") + t.Stream;
                string label = (visibleSelection.Contains(t.Position) ? "●  " : "") + stream + " · " + AlphaWorkbench.NameOf(t.Name);
                string value = t.Raw[(t.Raw.IndexOf('*') + 1)..^1].Replace('\r', ' ').Replace('\n', ' ');
                if (value.Length > 16) value = value[..15] + "…";
                yield return new(label, () => InspectDesign(t, ShiftDown || menuExtend), value, () => previewEffect = t);
            }
        }
        ShowPopup(Ui.F($"重叠事件 · {designPicks.Count}"), Options(), origin, hover);
        designHoverSince = Clock.CurrentTime;
    }
}
