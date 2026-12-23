namespace MaiEditor;

public sealed partial class Document
{
    bool editLocked;
    public bool EditingLocked => editLocked;

    public IDisposable LockEdits()
    {
        CheckEditLock();
        editLocked = true;
        return new EditLease(this);
    }

    sealed class EditLease(Document owner) : IDisposable
    {
        bool released;
        public void Dispose()
        {
            if (released) return;
            released = true;
            owner.editLocked = false;
        }
    }

    void CheckEditLock()
    {
        if (editLocked) throw new InvalidOperationException("后台处理中，可试听和浏览，暂时不能修改谱面");
    }

    // 工作副本共享不可变的工程记录，缓存和历史记录各自独立。
    public Document WorkCopy()
    {
        var copy = new Document(Text, Path)
        {
            Level = Level, Project = Project, savedProject = savedProject, saved = saved,
            diskText = diskText, diskCompanion = diskCompanion, ProjectWarning = ProjectWarning,
            pendingProject = pendingProject, Conflicts = Conflicts
        };
        return copy;
    }

    public void AcceptSavedCopy(Document copy)
    {
        if (copy.Dirty || copy.Path == null || copy.diskText == null)
            throw new InvalidOperationException("后台保存未完成");
        Path = copy.Path;
        saved = copy.saved;
        diskText = copy.diskText;
        savedProject = Project = copy.Project;
        diskCompanion = copy.diskCompanion;
        LastNotice = copy.LastNotice;
        if (Text != copy.Text) Text = copy.Text;
        draftJson = null;
        prepared = copy.prepared;
        preparedProject = copy.preparedProject;
    }

    readonly record struct Revision(string Text, AlphaProject? Project);
    Revision Snapshot => new(Text,Project);
    AlphaProject? savedProject, pendingProject, preparedProject;
    string? diskText, diskCompanion;
    ProjectFiles? prepared;
    readonly Dictionary<int,AlphaBuild> drafts = [];
    readonly Dictionary<int,AlphaBuild> outputs = [];
    public AlphaProject? Project { get; private set; }
    public AlphaDifficulty? ProjectLevel => drafts.TryGetValue(Level,out var draft) ? draft.Difficulty : Project?.Difficulties.GetValueOrDefault(Level);
    public bool IsProject => ProjectLevel != null;
    public string? ProjectWarning { get; private set; }
    public int[] Conflicts { get; private set; } = [];
    public bool HasConflict => pendingProject != null;
    public AlphaBuild? Reference => IsProject ? Working(Level) : null;
    public AlphaBuild? Compiled => IsProject ? Output(Level) : null;
    public string? SavedCompanion => diskCompanion;
    public string SavedStandard => diskText ?? saved;
    public string PlayerText => Project == null ? Text : PrepareSave().Standard;
    const string recoveryHeader = "MaiEditor.Recovery/1\n";

    // 单文件工作副本使用单行 JSON 头，避免崩溃发生在写入两份文件之间。旧版普通文本仍可恢复。
    public string RecoveryText() => Project == null ? Text : recoveryHeader + WorkingCompanion + "\n" + Text;

    public static Document RecoverCopy(string raw)
    {
        string? companion = null;
        if (raw.StartsWith(recoveryHeader,StringComparison.Ordinal))
        {
            int at = raw.IndexOf('\n',recoveryHeader.Length);
            if (at < 0) throw new FormatException("恢复副本的工程头不完整");
            companion = raw[recoveryHeader.Length..at];
            raw = raw[(at+1)..];
        }
        var result = Recover(raw,Empty);
        if (companion != null) result.AttachProject(companion,true);
        return result;
    }

    public void RestoreProjectSource()
    {
        var draft = Reference?.Difficulty;
        if (draft?.PreviousSource is not { Length: > 0 } previous) throw new InvalidOperationException("没有更早的工程源码");
        var next = AlphaCompiler.Expand(previous,(double)FirstMilliseconds(Level),draft,Project!.Presets);
        Install(next with { Difficulty = next.Difficulty with { PreviousSource = draft.Source } });
    }

    string? draftJson;
    // 工作副本只需源码和人工维护的元数据，轨道、关键帧和物件在重开时重新推导。
    public string? WorkingCompanion
    {
        get
        {
            if (Project == null) return HasConflict ? diskCompanion : null;
            if (draftJson != null) return draftJson;
            var small = Project with { Difficulties = Project.Difficulties.ToDictionary(p => p.Key, p => p.Value with
            {
                Layers = p.Value.Layers.Select(l => l with { Notes = [], Streams = [] }).ToArray(),
                Clips = [], Patterns = [], Automations = [], BaseTempos = []
            }) };
            return draftJson = CompanionStore.Encode(small);
        }
    }
    public string LastNotice { get; private set; } = "";

    void Remember(Revision next)
    {
        CheckEditLock();
        if (next == Snapshot) return;
        if (HasConflict) throw new InvalidOperationException("请选择标准谱或伴随工程后再编辑");
        if (ProjectWarning != null) throw new InvalidOperationException("请先打开独立副本，以保护伴随工程");
        redo.Clear();
        undo.Add(Snapshot);
        if (undo.Count > 150) undo.RemoveAt(0);
        // 大谱一次快照可达数 MiB。只给大谱收紧历史，不影响普通文本的 150 步。
        if (next.Project != null)
        {
            long total = 0;
            for (int i = undo.Count - 1; i >= 0; i--)
            {
                total += undo[i].Text.Length + (undo[i].Project?.Difficulties.Values.Sum(d => d.Source.Length) ?? 0);
                if (i < undo.Count - 2 && total > 32_000_000) { undo.RemoveRange(0,i+1); break; }
            }
        }
        Restore(next);
    }
    void Restore(Revision snapshot)
    {
        if (Text != snapshot.Text || Project != snapshot.Project)
        {
            prepared = null;
            draftJson = null;
            outputs.Clear();
            drafts.Clear();
            LastNotice = "";
        }
        Text = snapshot.Text;
        Project = snapshot.Project;
    }
    public void UpgradeProject()
    {
        if (IsProject) return;
        EnsureProjectWritable();
        var body = Get(Key);
        Install(AlphaDecompiler.Import(body.Length == 0 ? "(120){4}E" : body,(double)FirstMilliseconds(Level)));
    }

    public void ApplyProjectSource(string source)
    {
        EnsureProjectWritable();
        Install(AlphaCompiler.Expand(source,(double)FirstMilliseconds(Level),ProjectLevel,Project?.Presets));
    }

    public void ApplyProjectSource(AlphaBuild build)
    {
        EnsureProjectWritable();
        Install(build);
    }
    void Install(AlphaBuild build)
    {
        if (build.Difficulty.PreviousSource == null && ProjectLevel?.PreviousSource is { } backup)
            build = build with { Difficulty = build.Difficulty with { PreviousSource = backup } };
        var next = (Project ?? new()).WithLevel(Level,build.Difficulty);
        Remember(new(Set(Text,Key,build.Text.TrimEnd()),next));
        drafts[Level] = build;
        LastNotice = build.Notice;
    }

    public void ReplaceFromStandard(string body,bool keepLayers = false)
    {
        if (!IsProject) { Set(Key,body); return; }
        var result = AlphaDecompiler.Import(body,(double)FirstMilliseconds(Level),keepLayers);
        Install(result with { Difficulty = result.Difficulty with { PreviousSource = ProjectLevel!.Source } });
    }

    public void GroupLayers(IReadOnlyCollection<string> ids,string name)
    {
        if (name.Length > 0) name = ProjectEditing.Name(name);
        bool collapsed = name.Length > 0 && ProjectLevel!.Layers.Any(l => l.Group == name && l.Collapsed);
        UpdateLayers(l => ids.Contains(l.Id) ? l with { Group = name, Collapsed = collapsed } : l);
    }

    public void CollapseGroup(string name,bool collapsed)
    {
        if (name.Length == 0) return;
        UpdateLayers(l => l.Group == name ? l with { Collapsed = collapsed } : l);
    }

    public void ShowAllLayers() => UpdateLayers(l => l.Visible ? l : l with { Visible = true });
    void UpdateLayers(Func<ProjectLayer,ProjectLayer> update)
    {
        var current = Reference ?? throw new InvalidOperationException("请先升级为 Alpha 工程");
        var d = current.Difficulty;
        var layers = d.Layers.Select(update).ToArray();
        if (d.Layers.SequenceEqual(layers)) return;
        var changed = d with { Layers = layers };
        string updated = ProjectEditing.WriteLabels(d,layers);
        if (updated != d.Source)
        {
            Install(AlphaCompiler.Expand(updated,(double)FirstMilliseconds(Level),changed,Project!.Presets));
            return;
        }
        Remember(new(Text,Project!.WithLevel(Level,changed)));
        drafts[Level] = current with { Difficulty = changed };
    }

    public void ConfigureProject(CompileOptions options)
    {
        if (Project == null) throw new InvalidOperationException("请先升级为 Alpha 工程");
        if (options == Project.CompileOptions) return;
        Remember(new(Text, Project with { CompileOptions = options }));
    }

    public void SetPresets(EffectPreset[] presets)
    {
        if (Project == null) throw new InvalidOperationException("请先升级为 Alpha 工程");
        CompanionStore.ValidatePresets(presets);
        string next = Text;
        var project = Project with { Presets = presets };
        foreach (int id in Project.Difficulties.Keys)
        {
            var current = Working(id).Difficulty;
            if (!current.Source.Contains("@preset")) continue;
            var build = AlphaCompiler.Expand(current.Source,(double)FirstMilliseconds(id),current,presets);
            next = Set(next,"inote_" + id,build.Text.TrimEnd());
            project = project.WithLevel(id,build.Difficulty);
        }
        Remember(new(next,project));
    }

    public void ChangeLayer(string id, Func<ProjectLayer,ProjectLayer> change)
    {
        var current = Reference ?? throw new InvalidOperationException("请先升级为 Alpha 工程");
        var d = current.Difficulty;
        var layers = d.Layers.Select(l => l.Id == id ? change(l) : l).ToArray();
        if (layers.Select(l => l.Name).Distinct().Count() != layers.Length ||
            layers.Any(l => string.IsNullOrWhiteSpace(l.Name) || l.Name.Length > 128 || l.Group.Length > 128 ||
                l.Color.Length != 6 || !l.Color.All(char.IsAsciiHexDigit))) throw new FormatException("图层名称、分组或色标无效");
        if (d.Layers.SequenceEqual(layers)) return;
        var changed = d with { Layers = layers };
        var original = d.Layers.Single(l => l.Id == id);
        var label = layers.Single(l => l.Id == id).Name;
        var updated = ProjectEditing.WriteLabels(d,layers);
        if (label != original.Name)
            updated = ProjectEditing.Rename(d with { Source = updated },original,label);
        if (updated != d.Source)
        {
            Install(AlphaCompiler.Expand(updated,(double)FirstMilliseconds(Level),changed,Project!.Presets));
            return;
        }
        Remember(new(Text,Project!.WithLevel(Level,changed)));
        drafts[Level] = current with { Difficulty = changed };
    }

    // 传统工具与房间提交的是标准文本。先在局部重建发生变化的难度，成功后一次性写入撤销历史。
    public void ApplyStandard(string next, string? sharedBaseline = null)
    {
        CheckEditLock();
        if (Project == null) { Remember(new(next,null)); return; }
        if (sharedBaseline == null && next == Text) return;
        var target = new Document(next);
        var baseline = sharedBaseline == null ? this : new Document(sharedBaseline);
        var project = Project;
        var updated = new Dictionary<int,AlphaBuild>();
        bool rebuilt = false;
        foreach (var (id,difficulty) in Project.Difficulties)
        {
            string key = "inote_" + id;
            if (!target.Ranges.ContainsKey(key))
            {
                var remaining = new Dictionary<int,AlphaDifficulty>(project.Difficulties);
                remaining.Remove(id);
                project = project with { Difficulties = remaining };
                continue;
            }
            bool same = target.SameDifficulty(baseline,id);
            if (same)
            {
                if (sharedBaseline != null) next = Set(next,key,Get(key));
                if (drafts.TryGetValue(id,out var current)) updated[id] = current;
                continue;
            }
            string body = target.Get(key);
            double first = (double)target.FirstMilliseconds(id);
            var original = Working(id);
            AlphaBuild? result = null;
            if (body == baseline.Get(key))
                result = AlphaCompiler.Expand(original.Difficulty.Source,first,original.Difficulty,project.Presets);
            else if (sharedBaseline == null)
                result = PatchLiteral(original,body,first);
            if (result == null)
            {
                var imported = AlphaDecompiler.Import(body.Length > 0 ? body : "(120){4}E",first);
                result = AlphaCompiler.Expand(imported.Difficulty.Source,first,original.Difficulty,project.Presets);
                result = result with { Difficulty = result.Difficulty with { PreviousSource = original.Difficulty.Source } };
                rebuilt = true;
            }
            else if (difficulty.PreviousSource != null)
                result = result with { Difficulty = result.Difficulty with { PreviousSource = difficulty.PreviousSource } };
            next = Set(next,key,result.Text.TrimEnd());
            updated[id] = result;
            project = project.WithLevel(id,result.Difficulty);
        }
        Remember(new(next,project.Difficulties.Count == 0 ? null : project));
        foreach (var (id,build) in updated) drafts[id] = build;
        if (rebuilt) LastNotice = "已从标准谱重建变化的难度，可在编译选项中恢复上一版源码";
    }

    AlphaBuild Working(int level)
    {
        if (drafts.TryGetValue(level,out var draft)) return draft;
        var d = Project!.Difficulties[level];
        double first = (double)FirstMilliseconds(level);
        var original = AlphaCompiler.Expand(d.Source,first,d,Project.Presets);
        string current = Get("inote_" + level);
        if (original.Text.TrimEnd() == current)
            return drafts[level] = original with { Difficulty=original.Difficulty with {PreviousSource=d.PreviousSource} };
        // 标准文本编辑器与原有编排工具可继续编辑。尽可能只回写变化的字面量，保留周围的宏定义。
        if (PatchLiteral(original,current,first) is { } patched) return drafts[level] = patched;
        var next = AlphaDecompiler.Import(current,first);
        var restored = AlphaCompiler.Expand(next.Difficulty.Source,first,d,Project.Presets);
        LastNotice = "标准编辑改变了展开结构，已还原为可编辑的图层。上一版 Alpha+ 源码可从工程恢复。";
        return drafts[level] = restored with { Difficulty = restored.Difficulty with { PreviousSource = d.Source } };
    }

    AlphaBuild? PatchLiteral(AlphaBuild old, string text, double first)
    {
        string standard = old.Text.TrimEnd();
        int start = 0, end = standard.Length, finish = text.Length;
        while (start < end && start < finish && standard[start] == text[start]) start++;
        while (start < end && start < finish && standard[end-1] == text[finish-1]) { end--; finish--; }
        string source = old.Difficulty.Source;
        foreach (int pos in new[] {start,start-1,end})
        {
            if (old.Map.ToSource(pos) is not { } link || link.Source.Kind.Length != 0) continue;
            int index = link.Source.Start + start - link.Start;
            if (index < 0 || index + end - start > source.Length ||
                !source.AsSpan(index,end-start).SequenceEqual(standard.AsSpan(start,end-start))) continue;
            try
            {
                var candidate = AlphaCompiler.Expand(new Patch(index,end-start,text[start..finish]).Apply(source),
                    first,old.Difficulty,Project!.Presets);
                if (candidate.Text.TrimEnd() == text) return candidate;
            }
            catch (Exception e) when (e is FormatException or InvalidDataException) { }
        }
        return null;
    }

    AlphaBuild Output(int level)
    {
        if (outputs.TryGetValue(level,out var result)) return result;
        var draft = Working(level);
        return outputs[level] = AlphaCompiler.Pack(draft,(double)FirstMilliseconds(level),Project!.CompileOptions);
    }

    public ProjectFiles PrepareSave(Action<string,int,int>? progress = null, CancellationToken cancellation = default)
    {
        if (prepared != null) return prepared;
        EnsureProjectWritable();
        if (Project == null) return prepared = new(StandardExport(),null);
        var standard = Text;
        var project = Project;
        List<string> notices = [];
        int index = 0;
        foreach (int id in Project.Difficulties.Keys.Order())
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Invoke($"合流与校验 · 难度 {id}",index++,Project.Difficulties.Count);
            var build = Output(id);
            if (build.Notice.Length > 0) notices.Add(build.Notice);
            string body = build.Text.TrimEnd();
            standard = Set(standard, "inote_" + id, body);
            project = project.WithLevel(id,build.Difficulty with { CompiledSha256 = CompanionStore.Digest(body) });
        }
        if (LastNotice.Length > 0) notices.Add(LastNotice);
        cancellation.ThrowIfCancellationRequested();
        progress?.Invoke("编码工程源",index,index);
        preparedProject = project;
        return prepared = new(standard,CompanionStore.Encode(project),string.Join(" ",notices));
    }

    public void AttachProject(string json, bool workingCopy = false)
    {
        var project = CompanionStore.Decode(json);
        diskText = Text;
        diskCompanion = json;
        var mismatched = project.Difficulties.Where(p => !string.Equals(p.Value.CompiledSha256,
            CompanionStore.Digest(Get("inote_" + p.Key)),StringComparison.OrdinalIgnoreCase)).Select(p => p.Key).ToArray();
        if (!workingCopy && mismatched.Length > 0)
        {
            pendingProject = project;
            Conflicts = mismatched;
            return;
        }
        bool clean = !Dirty;
        LoadSources(project, false, workingCopy);
        if (workingCopy && clean) { saved = Text; savedProject = Project; }
    }

    void LoadSources(AlphaProject project, bool resolving, bool workingCopy)
    {
        string text = Text;
        Dictionary<int,AlphaBuild> loaded = [];
        foreach (var (id,d) in project.Difficulties)
        {
            var build = AlphaCompiler.Expand(d.Source,(double)FirstMilliseconds(id),d,project.Presets);
            build = build with { Difficulty=build.Difficulty with { PreviousSource=d.PreviousSource } };
            loaded.Add(id,build);
            if (!workingCopy) text = Set(text,"inote_" + id,build.Text.TrimEnd());
            project = project.WithLevel(id,build.Difficulty with { CompiledSha256 = d.CompiledSha256, PreviousSource = d.PreviousSource });
        }
        Restore(new(text,project));
        foreach (var (id,build) in loaded)
            if (!workingCopy || Get("inote_" + id) == build.Text.TrimEnd()) drafts[id] = build;
        if (!resolving && !workingCopy) { saved = text; savedProject = project; }
        Conflicts = [];
        pendingProject = null;
    }

    public string ProjectComparison()
    {
        if (pendingProject == null) throw new InvalidOperationException("当前没有工程冲突");
        string text = Text;
        foreach (int id in Conflicts)
        {
            var d = pendingProject.Difficulties[id];
            var build = AlphaCompiler.Compile(d.Source,(double)FirstMilliseconds(id),pendingProject.CompileOptions,d,pendingProject.Presets);
            text = Set(text,"inote_" + id,build.Text);
        }
        return text;
    }

    public void ResolveConflict(ConflictResolution resolution)
    {
        var project = pendingProject ?? throw new InvalidOperationException("没有待处理的工程冲突");
        if (resolution == ConflictResolution.Standard)
        {
            foreach (int id in Conflicts)
            {
                string standard = Get("inote_" + id);
                if (string.IsNullOrWhiteSpace(standard))
                {
                    var remaining = new Dictionary<int,AlphaDifficulty>(project.Difficulties);
                    remaining.Remove(id);
                    project = project with { Difficulties = remaining };
                }
                else
                {
                    var imported = AlphaDecompiler.Import(standard,(double)FirstMilliseconds(id)).Difficulty;
                    project = project.WithLevel(id,imported with { PreviousSource = project.Difficulties[id].Source });
                }
            }
        }
        if (project.Difficulties.Count == 0)
        {
            savedProject = pendingProject;
            pendingProject = null;
            Conflicts = [];
        }
        else LoadSources(project, true, false);
    }

    internal void ProtectCompanion(string message) => ProjectWarning = message;
    void EnsureProjectWritable()
    {
        if (HasConflict) throw new InvalidOperationException("请先选择标准谱或伴随工程");
        if (ProjectWarning != null) throw new InvalidOperationException(ProjectWarning);
    }
}
