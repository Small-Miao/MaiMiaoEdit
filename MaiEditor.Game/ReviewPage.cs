// 始终以新版作为编辑目标。原稿独立绘制，双盘共用播放头和一条音轨。
#if !ANDROID
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    const string oldTint = "FFA59C";
    readonly List<(Vector2 At, Note Note)> originalHits = [];
    Vector2 originalCentre;
    bool previewingOld;
    Chart? reviewSoundMap;
    double reviewDisplayTime;
    int reviewDiscCount;

#if !WEB
    void UpdateReviewSounds()
    {
        var map = ReviewAudioMap;
        if (map == reviewSoundMap) return;
        reviewSoundMap = map;
        if (map == null) BuildSounds();
        else
        {
            StopSounds();
            int.TryParse((ShowingOriginal ? new Document(review!.Baseline) : doc).Get("clock_count"), out int count);
            events = SoundSchedule.Build(map, count);
            restartAudio = true;
            prevTime = PlaybackTime;
        }
    }

#endif
    void DrawReview()
    {
        var state = review!;
        originalHits.Clear();
        visibleRings.Clear();
        nodeHits.Clear();
        shiftX = shiftY = 0;
        previewingOld = ShowingOriginal;
        reviewDisplayTime = VisualTime;
        reviewDiscCount = state.Single ? 1 : 2;
        int width = full ? W : ReviewLeft;
        // 按住对照键时保留工具栏的占位，两版的触摸区必须在同一屏幕坐标。
        int left = !full && !ReviewReadOnly ? reviewRail : 0;
        int topY = full ? 0 : NoteTracks.Bottom + reviewToolbar;
        int bottom = full ? H - 66 : H - 50 - reviewFooter;
        int heading = state.Single && !full ? 0 : 43;
        Box(0, topY, width, bottom - topY, EditorTheme.Input);
        if (!full) ReviewTimeline(state);
        float cell = (float)(width - left) / reviewDiscCount;
        R = Math.Max(32, Math.Min((bottom - topY - heading - 14) / 2.32f, (cell - 15) / 2.34f)) * Math.Min(1, cfg.Scale);
        if (full) R = Math.Min(R, PreviewRadiusLimit((topY + heading + bottom) / 2f));
        int arcs = 0;
        if (!state.Single) Box(left + cell, topY + 12, 1, bottom - topY - 24, line);
        for (int i = 0; i < reviewDiscCount; i++)
        {
            bool old = state.Single ? previewingOld : i == 0;
            var map = old ? state.Previous : state.Output;
            bool interactive = !full && !old && ReviewEditing;
            centre = new(left + (i + .5f) * cell, (topY + heading + bottom) / 2f);
            if (heading > 0)
            {
                string label = old ? "原稿 · 只读" : ReviewReadOnly || full ? "新版 · 预览" : "新版 · 可编辑";
                if (doc.HasConflict) label = old ? "Alpha+ 编译版" : "外部标准谱";
                label += $"    ·    {map.Notes.Count} 物件    ·    {map.At(reviewDisplayTime).Bpm:0.##} BPM";
                if (old == previewingOld) label += "    ♪";
                Label(label, centre.X, topY + 26, 16, old ? oldTint : cyan, true, true, cell - 30);
                if (!full)
                    Hit(centre.X - cell / 2, topY, cell, heading, () => { if (!EditingGesture) state.Old = old; });
            }
            targets.Clear();
            guideStars.Clear();
            Dot(centre.X, centre.Y, R * 1.129f, "000000");
            if (interactive && PickingZones && !pending.Active) DrawZoneGuide();
            else if (interactive && cfg.Sensors && tool is 4 or 5) DrawSensors();
            if (interactive && cfg.RhythmLines && tool is 1 or 2) DrawBeatRings(VisualTime);
            Pic("outline", centre.X, centre.Y, R * 2.04f, 0, .85f);
            if (cfg.Numbers && !full && (!interactive || tool < 4 || !cfg.Sensors))
                for (int n = 1; n <= 8; n++)
                {
                    var p = KeyAt(n, "", 1.079f);
                    Label(n.ToString(), p.X, p.Y, 14, muted, true, true);
                }
            // 单盘在新版下方保留删除项。双盘只在原稿侧显示，右侧可以单独核对实际谱面。
            if (state.Single && !old && state.Removed.Count > 0)
                DrawMapNotes(state.Previous, reviewDisplayTime, arcs, state.BeforeNotes, state.Removed);
            arcs = DrawMapNotes(map, reviewDisplayTime, arcs, old ? state.BeforeNotes : state.AfterNotes);
            if (!old && state.Output != chart)
            {
                // 渲染与差异均来自玩家版，交互命中再映射回编辑版，避免点错同拍同图物件。
                for (int j=0;j<targets.Count;j++) targets[j] = (targets[j].p,state.ReferenceNote(targets[j].n));
                for (int j=0;j<markerTargets.Count;j++) markerTargets[j] = (markerTargets[j].At,state.ReferenceNote(markerTargets[j].Note));
            }
            if (!full) DrawReviewSelection(old);
            if (old)
            {
                originalCentre = centre;
                originalHits.AddRange(targets);
            }
            if (!interactive) continue;
            if (pending.Active || drag == "brush" || activeNode != null) Dot(centre.X, centre.Y, R * 1.13f, "000000", .66f);
            DrawPlacementSnap();
            if (PickingZones && pending.Active) DrawZoneGuide();
            DrawDraft();
            DrawStroke();
            DrawNodes();
            DrawDiscGhosts(reviewDisplayTime);
            if (tool is > 0 and < 4 && !pending.Active && drag == "" && !PickingZones && Math.Abs((mouse - centre).Length - R) < 34)
            {
                var pos = KeyAt(Lane(mouse));
                Pic(tool == 3 ? "star" : tool == 2 ? "hold" : "tap", pos.X, pos.Y, R * .22f, 0, .5f);
            }
        }
        if (!full && doc.HasConflict) Btn("选择保留的版本",width / 2 - 93,bottom - 51,186,ShowCompanionChoice,true,42,cyan,16);
        if (full)
        {
            Box(0, H - 66, W, 66, ink);
            if (PreviewOpacity == 0) Label(Stamp(reviewDisplayTime), 26, H - 33, 20, bright, true);
            var marker = state.Threads.LastOrDefault(m => m.Time <= reviewDisplayTime + 270 && m.Time >= reviewDisplayTime - 1750);
            if (marker != null)
            {
                Label(marker.Author, 183, H - 33, 18, gold, true, false, 161);
                Label(ShortReviewText(marker.Text, 78), 361, H - 33, 18, bright, false, false, W - 548);
            }
            Label("Esc  返回审阅", W - 146, H - 33, 16, muted, true);
        }
    }

    // 焦点用四个短角标，避免遮住变动轮廓，也避免把选中状态误认成节拍线。
    void DrawReviewSelection(bool old)
    {
        int index = ActiveChange?.Before?.Index ?? -1;
        Note? original = old && index >= 0 && index < review!.Previous.Notes.Count ? review.Previous.Notes[index] : null;
        if (old ? original == null : selected.Count == 0) return;
        float radius = Math.Max(15, R * .162f), length = Math.Clamp(radius * .32f, 6, 13);
        foreach (var (at, note) in markerTargets)
        {
            if (old ? !ReferenceEquals(note, original) : !selected.Contains(note)) continue;
            for (int i = 0; i < 4; i++)
            {
                int dx = (i & 1) == 0 ? -1 : 1, dy = (i & 2) == 0 ? -1 : 1;
                float x = at.X + dx * radius, y = at.Y + dy * radius;
                Box(x - (dx > 0 ? length : 0), y - (dy > 0 ? 2 : 0), length, 2, bright);
                Box(x - (dx > 0 ? 2 : 0), y - (dy > 0 ? length : 0), 2, length, bright);
            }
        }
    }

    readonly HashSet<(int Column, int Lane, bool Comment)> visiblePins = [];

    void ReviewTimeline(ReviewState state)
    {
        // 先二分到可见时间，再按屏幕位置合并密集标记，手柄和按键仍优先接收编辑操作。
        var pins = state.Pins;
        double from = Ms(NoteTracks.Gutter + 5), to = Ms(timelineW - 5);
        int left = 0, right = pins.Length;
        while (left < right)
        {
            int mid = (left + right) / 2;
            if (pins[mid].Time < from) left = mid + 1;
            else right = mid;
        }
        visiblePins.Clear();
        for (int i = left; i < pins.Length && pins[i].Time <= to; i++)
        {
            var pin = pins[i];
            var row = pin.Row;
            bool comment = row.Mark != null;
            float x = Tx(pin.Time);
            if (!visiblePins.Add(((int)(x / 6), pin.Lane, comment))) continue;
            float y = pin.Lane > 0 ? NoteTracks.Centre(pin.Lane) : 49;
            string colour = row.Tint;
            if (comment)
            {
                y -= pin.Lane == 0 ? 0 : 5;
                Dot(x, y, 4, colour);
            }
            else
            {
                y += pin.Old ? -5 : 6;
                Box(x - 5, y - 1, 10, 2, colour);
            }
            if (!comment && !pin.Old || !Over(x - 6, y - 4, 12, 8) || modal || EditingGesture || PickTimeline(mouse) != null) continue;
            Hit(x - 6, y - 4, 12, 8, () => OpenReviewRow(row));
        }
    }

    bool OverOriginal => Reviewing && (!review!.Single || previewingOld) && (originalCentre - mouse).Length <= R * 1.15f;
    Note? OriginalPick()
    {
        if (!OverOriginal || originalHits.Count == 0) return null;
        var hit = originalHits.MinBy(p => (p.At - mouse).LengthSquared);
        return (mouse - hit.At).Length <= Math.Max(17, R * .16f) ? hit.Note : null;
    }

    void OriginalClick()
    {
        if (OriginalPick() is not { } note) return;
        var state = review!;
        int index = state.Previous.Notes.FindIndex(n => ReferenceEquals(note, n));
        var row = state.Rows.FirstOrDefault(r => r.Change?.Before?.Index == index);
        if (row != null) SelectReviewRow(row, true);
        else
        {
            if (Playing) Toggle();
            selected.Clear();
            state.Selected = null;
            state.Index = -1;
            state.Navigation++;
            state.Old = true;
            Seek(note.Time);
        }
    }

    void ReviewRightClick()
    {
        if (review == null || full || ReviewReadOnly) return;
        bool trackHit = Over(NoteTracks.Gutter, NoteTracks.Top, trackWidth, NoteTracks.Bottom - NoteTracks.Top);
        if (trackHit)
        {
            if (ReviewEditing && PickTimeline(mouse) != null) { ContextMenuAtMouse(); return; }
            EditMark(Math.Clamp(Ms(mouse.X), 0, Duration), NoteTracks.At(mouse.Y), old: previewingOld);
            return;
        }
        if (mouse.Y < NoteTracks.Bottom + reviewToolbar || mouse.Y >= H - 50 - reviewFooter || mouse.X >= ReviewLeft) return;
        if (OverOriginal)
        {
            if (OriginalPick() is { } note) MarkNote(note, true);
            else EditMark(Time, old: true);
        }
        else if (ReviewEditing && (mouse - centre).Length < R * 1.16f)
        {
            if (PickDisc(mouse) != null) ContextMenuAtMouse();
            else EditMark(Time);
        }
    }
}
#endif
