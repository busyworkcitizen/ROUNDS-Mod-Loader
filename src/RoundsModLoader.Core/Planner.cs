namespace RoundsModLoader.Core;

public enum ChangeKind
{
    /// <summary>Not in the game yet: it goes in.</summary>
    Add,
    /// <summary>An older (or different) copy is in the game: that copy is kept as a backup and this one goes in.</summary>
    Update,
    /// <summary>The game already has exactly these files.</summary>
    Unchanged,
    /// <summary>It uses things this game doesn't have (see Reason): it may still load, but parts of it may
    /// not work. Put in only when the plan includes risky mods.</summary>
    Risky,
    /// <summary>It can't load in this game (see Reason), so it isn't put in.</summary>
    Blocked,
}

public sealed class PlannedChange
{
    public required IncomingMod Mod { get; init; }
    public ChangeKind Kind { get; internal set; }
    /// <summary>Where the mod goes: BepInEx/plugins/&lt;folder&gt;, or plugins-disabled when the copy it
    /// replaces was switched off.</summary>
    public string TargetDir { get; internal set; } = "";
    public bool TargetDisabled { get; internal set; }
    /// <summary>The installed copy this replaces (for its name and version).</summary>
    public InstalledMod? Old { get; internal set; }
    /// <summary>Folders or files in the game that are moved to the backup folder to make room.</summary>
    public List<string> Replaces { get; } = new();
    /// <summary>Why it is risky or blocked, in words for players.</summary>
    public string Reason { get; internal set; } = "";
    /// <summary>The technical details behind Reason (what is missing).</summary>
    public List<string> Details { get; } = new();
    /// <summary>Add or Update: what happens when nothing stands in the way.</summary>
    public ChangeKind Intended { get; internal set; }
}

public sealed class InstallPlan
{
    public required GameInstall Game { get; init; }
    public required Staging Staging { get; init; }
    public List<PlannedChange> Changes { get; } = new();
    /// <summary>Mod settings files that came with the drop and the game doesn't have yet. Settings the
    /// game already has are never overwritten.</summary>
    public List<StagedConfig> ConfigsToAdd { get; } = new();
    /// <summary>Mods in the game that aren't in what was dropped.</summary>
    public List<InstalledMod> Extras { get; } = new();
    /// <summary>Take the Extras out too, so the game has exactly the dropped set.</summary>
    public bool RemoveExtras { get; init; }
    /// <summary>Put in the Risky mods too.</summary>
    public bool IncludeRisky { get; init; }
    public List<string> Notes { get; } = new();
    /// <summary>The game's code was found, so every new mod was checked against it.</summary>
    public bool Checked { get; internal set; }

    public IEnumerable<PlannedChange> ToApply =>
        Changes.Where(c => c.Kind is ChangeKind.Add or ChangeKind.Update || (IncludeRisky && c.Kind == ChangeKind.Risky));
    public bool HasWork => ToApply.Any() || ConfigsToAdd.Count > 0 || (RemoveExtras && Extras.Count > 0);
    public int RiskyCount => Changes.Count(c => c.Kind == ChangeKind.Risky);
    /// <summary>Worth offering "take out the mods that aren't in this": a whole set was dropped (a zip of
    /// all mods made by this app, or a big set that the game's other mods are only a few next to).</summary>
    public bool LooksLikeASet => Staging.CompleteSet || (Staging.Mods.Count >= 20 && Extras.Count < Staging.Mods.Count);
}

/// <summary>Works out what dropping these mods would change, and checks that each new mod would load.</summary>
public static class Planner
{
    /// <param name="removeExtras">Take out the mods that aren't in the drop. Default: when the drop is a
    /// zip of all mods made by this app.</param>
    /// <param name="includeRisky">Put in mods that might not work. Default: when the drop is a zip made by
    /// this app (its mods come from a game where they are in use).</param>
    public static InstallPlan Plan(GameInstall game, Staging staging, bool? removeExtras = null, bool? includeRisky = null)
    {
        var plan = new InstallPlan
        {
            Game = game,
            Staging = staging,
            RemoveExtras = removeExtras ?? staging.CompleteSet,
            IncludeRisky = includeRisky ?? staging.FromThisApp,
        };
        plan.Notes.AddRange(staging.Notes);

        using (var reader = Resolvers.For(game, Array.Empty<string>(), includePlugins: false))
            foreach (var mod in staging.Mods)
                mod.Plugins = ModReader.ReadAll(mod.StagedDir, reader);

        var installed = InstalledMods.Scan(game);
        var claimed = new HashSet<InstalledMod>();
        foreach (var mod in staging.Mods)
        {
            var change = Match(game, mod, installed);
            claimed.UnionWith(change.Matches);
            plan.Changes.Add(change.Change);
        }
        plan.Extras.AddRange(installed.Where(i => !claimed.Contains(i)));

        foreach (var c in plan.Changes) c.Intended = c.Kind;
        if (game.Managed == null)
            plan.Notes.Add("Couldn't find the game's own code, so the mods weren't checked against this version of ROUNDS.");
        // A blocked mod's files don't go in, which can leave another mod without something it needs: check
        // again until no more mods are blocked.
        var oldProblems = new Dictionary<PlannedChange, HashSet<string>>();
        while (true)
        {
            var blocked = plan.Changes.Count(c => c.Kind == ChangeKind.Blocked);
            foreach (var c in plan.Changes.Where(c => c.Kind != ChangeKind.Blocked))
            {
                c.Kind = c.Intended;
                c.Reason = "";
                c.Details.Clear();
            }
            if (game.Managed != null) CheckLoads(plan, oldProblems);
            CheckDependencies(plan, installed);
            if (plan.Changes.Count(c => c.Kind == ChangeKind.Blocked) == blocked) break;
        }
        plan.Checked = game.Managed != null;

        foreach (var cfg in staging.Configs)
            if (!File.Exists(Path.Combine(game.Config, cfg.RelativePath)) && !plan.ConfigsToAdd.Any(c => SamePath(c.RelativePath, cfg.RelativePath)))
                plan.ConfigsToAdd.Add(cfg);
        return plan;
    }

    static (PlannedChange Change, List<InstalledMod> Matches) Match(GameInstall game, IncomingMod mod, List<InstalledMod> installed)
    {
        var change = new PlannedChange { Mod = mod };
        var guids = mod.Plugins.Select(p => p.Guid).ToHashSet(StringComparer.Ordinal);
        var dllNames = FileUtil.ModFiles(mod.StagedDir).Where(ModReader.IsDll).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // The same mod: a folder of the same name, a plugin with the same GUID, or a loose DLL of the same name.
        var matches = installed.Where(i =>
                (i.IsFolder && i.FolderName.Equals(mod.FolderName, StringComparison.OrdinalIgnoreCase))
                || i.Plugins.Any(p => guids.Contains(p.Guid))
                || (!i.IsFolder && dllNames.Contains(Path.GetFileName(i.Path))))
            .ToList();

        if (matches.Count == 0)
        {
            change.Kind = ChangeKind.Add;
            change.TargetDisabled = mod.Disabled;
        }
        else
        {
            change.Old = matches.FirstOrDefault(m => m.FolderName.Equals(mod.FolderName, StringComparison.OrdinalIgnoreCase)) ?? matches[0];
            // A mod that was switched off stays switched off.
            change.TargetDisabled = matches.All(m => m.Disabled);
            if (matches.Count == 1 && matches[0].IsFolder && matches[0].FolderName.Equals(mod.FolderName, StringComparison.OrdinalIgnoreCase)
                && FileUtil.SameTree(matches[0].Path, mod.StagedDir))
            {
                change.Kind = ChangeKind.Unchanged;
            }
            else
            {
                change.Kind = ChangeKind.Update;
                foreach (var m in matches)
                {
                    // A folder that holds only this mod goes as a whole; from a folder that also holds
                    // other mods, only the DLLs of this one.
                    if (!m.IsFolder || m.FolderName.Equals(mod.FolderName, StringComparison.OrdinalIgnoreCase) || m.Plugins.All(p => guids.Contains(p.Guid)))
                        change.Replaces.Add(m.Path);
                    else
                        change.Replaces.AddRange(m.Plugins.Where(p => guids.Contains(p.Guid)).Select(p => p.DllPath).Distinct());
                }
            }
        }
        change.TargetDir = Path.Combine(change.TargetDisabled ? game.PluginsDisabled : game.Plugins, mod.FolderName);
        return (change, matches);
    }

    /// <summary>Checks each mod that would go in against the game plus everything else that goes in. A mod
    /// that uses something that isn't there becomes Risky: Mono only fails a method when it runs, so such a
    /// mod often loads and works in part. An update with no more problems than the copy it replaces is no
    /// worse than what the player runs now, so it goes in as usual.</summary>
    static void CheckLoads(InstallPlan plan, Dictionary<PlannedChange, HashSet<string>> oldProblems)
    {
        var game = plan.Game;
        var active = plan.Changes.Where(c => c.Kind is ChangeKind.Add or ChangeKind.Update).ToList();
        if (active.Count == 0) return;
        var exclude = FileUtil.PathSet();
        foreach (var c in active)
            foreach (var r in c.Replaces) exclude.Add(FileUtil.Normalize(r));
        if (plan.RemoveExtras)
            foreach (var e in plan.Extras) exclude.Add(FileUtil.Normalize(e.Path));

        using var resolver = Resolvers.For(game, active.Select(c => c.Mod.StagedDir), includePlugins: true, exclude);
        Mono.Cecil.DefaultAssemblyResolver? asNow = null; // the game as it is now, for the copies being replaced
        try
        {
            foreach (var c in active)
            {
                var problems = Problems(FileUtil.ModFiles(c.Mod.StagedDir), resolver);
                if (problems.Count == 0) continue;

                if (c.Intended == ChangeKind.Update)
                {
                    if (!oldProblems.TryGetValue(c, out var old))
                    {
                        asNow ??= Resolvers.For(game, Array.Empty<string>(), includePlugins: true);
                        old = Problems(c.Replaces.SelectMany(FileUtil.ModFiles), asNow);
                        oldProblems[c] = old;
                    }
                    if (problems.IsSubsetOf(old)) continue;
                }

                c.Kind = ChangeKind.Risky;
                var assemblies = problems.Where(p => p.StartsWith(AssemblyPrefix, StringComparison.Ordinal)).Select(p => p[AssemblyPrefix.Length..] + ".dll").ToList();
                c.Reason = assemblies.Count > 0
                    ? $"It uses {string.Join(", ", assemblies)}, which {(assemblies.Count == 1 ? "isn't" : "aren't")} in your game. That can be an optional extra, or it can stop the mod from working. If another mod has it, drop that one in too."
                    : "Parts of it use things this version of ROUNDS doesn't have (it was probably made for an older ROUNDS), so it might not work.";
                c.Details.AddRange(problems.Take(8));
                if (problems.Count > 8) c.Details.Add($"and {problems.Count - 8} more");
            }
        }
        finally
        {
            asNow?.Dispose();
        }
    }

    const string AssemblyPrefix = "missing assembly ";

    static HashSet<string> Problems(IEnumerable<string> files, Mono.Cecil.IAssemblyResolver resolver)
    {
        var problems = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var dll in files.Where(ModReader.IsDll))
        {
            var r = CompatChecker.Check(dll, resolver);
            foreach (var a in r.MissingAssemblies) problems.Add(AssemblyPrefix + a);
            foreach (var m in r.MissingMembers) problems.Add(m);
        }
        return problems.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>BepInEx loads a plugin only when every hard [BepInDependency] is loaded too. A mod that needs
    /// one that is nowhere is blocked; one that needs a risky mod from the same drop is risky itself.</summary>
    static void CheckDependencies(InstallPlan plan, List<InstalledMod> installed)
    {
        while (true)
        {
            var available = Available(plan, installed);
            var risky = plan.Changes.Where(c => c.Kind == ChangeKind.Risky)
                .SelectMany(c => c.Mod.Plugins.Select(p => (p.Guid, c.Mod.DisplayName)))
                .GroupBy(x => x.Guid).ToDictionary(g => g.Key, g => g.First().DisplayName);
            var changed = false;
            foreach (var c in plan.Changes.Where(c => (c.Kind is ChangeKind.Add or ChangeKind.Update or ChangeKind.Risky) && !c.TargetDisabled).ToList())
            {
                var missing = c.Mod.Plugins.SelectMany(p => p.Dependencies)
                    .Where(d => d.Hard && !available.Contains(d.Guid))
                    .Select(d => d.Guid).Distinct().ToList();
                if (missing.Count == 0) continue;
                var nowhere = missing.Where(g => !risky.ContainsKey(g)).ToList();
                if (nowhere.Count > 0)
                {
                    c.Kind = ChangeKind.Blocked;
                    c.Reason = nowhere.Count == 1
                        ? $"It needs the mod \"{nowhere[0]}\", which isn't in your game. Drop that mod in too."
                        : $"It needs the mods {string.Join(", ", nowhere.Select(m => $"\"{m}\""))}, which aren't in your game. Drop those in too.";
                    c.Details.Clear();
                    c.Details.AddRange(nowhere.Select(m => $"missing plugin {m}"));
                    changed = true;
                }
                else if (c.Kind != ChangeKind.Risky)
                {
                    c.Kind = ChangeKind.Risky;
                    c.Reason = $"It needs {string.Join(", ", missing.Select(g => risky[g]).Distinct())}, which might not work.";
                    changed = true;
                }
            }
            if (!changed) return;
        }
    }

    /// <summary>The plugin GUIDs BepInEx would load after the plan: what stays in plugins plus what goes in.</summary>
    static HashSet<string> Available(InstallPlan plan, List<InstalledMod> installed)
    {
        var gone = FileUtil.PathSet();
        foreach (var c in plan.ToApply)
            foreach (var r in c.Replaces) gone.Add(FileUtil.Normalize(r));
        if (plan.RemoveExtras)
            foreach (var e in plan.Extras) gone.Add(FileUtil.Normalize(e.Path));

        var guids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var i in installed.Where(i => !i.Disabled && !gone.Contains(FileUtil.Normalize(i.Path))))
            foreach (var p in i.Plugins.Where(p => !gone.Contains(FileUtil.Normalize(p.DllPath))))
                guids.Add(p.Guid);
        foreach (var c in plan.ToApply.Where(c => !c.TargetDisabled))
            foreach (var p in c.Mod.Plugins) guids.Add(p.Guid);
        return guids;
    }

    static bool SamePath(string a, string b) =>
        string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
}
