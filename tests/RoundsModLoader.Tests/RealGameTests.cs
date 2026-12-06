using RoundsModLoader.Core;
using Xunit;
using Xunit.Abstractions;

namespace RoundsModLoader.Tests;

/// <summary>Checks against a real modded ROUNDS. They only run when RML_REAL_GAME names a COPY of a game
/// folder (it gets changed when RML_REAL_APPLY=1); otherwise they pass without doing anything.
///   RML_REAL_GAME   the game copy
///   RML_REAL_DROPS  files or folders to drop, separated by ';'
///   RML_REAL_APPLY  1 to also put them in
/// Run with: dotnet test --filter RealGameTests --logger "console;verbosity=detailed"</summary>
public class RealGameTests
{
    readonly ITestOutputHelper _out;
    public RealGameTests(ITestOutputHelper output) => _out = output;

    static GameInstall? Game()
    {
        var dir = Environment.GetEnvironmentVariable("RML_REAL_GAME");
        return string.IsNullOrEmpty(dir) ? null : GameInstall.TryOpen(dir, out _) ?? throw new InvalidOperationException($"{dir} isn't a modded ROUNDS");
    }

    /// <summary>Lists what the check finds in the mods the game runs (real games run some mods with an
    /// unused part that doesn't fit), and makes sure dropping the game's own mods changes nothing.</summary>
    [Fact]
    public void The_game_s_own_mods()
    {
        var game = Game();
        if (game == null) return;
        Assert.NotNull(game.Managed);
        var mods = InstalledMods.Scan(game);
        _out.WriteLine($"{mods.Count} mods, {mods.Sum(m => m.Plugins.Count)} plugins");

        using var resolver = Resolvers.For(game, Array.Empty<string>(), includePlugins: true);
        var failures = 0;
        foreach (var m in mods.Where(m => !m.Disabled))
        {
            foreach (var dll in FileUtil.ModFiles(m.Path).Where(ModReader.IsDll))
            {
                var r = CompatChecker.Check(dll, resolver);
                if (r.Ok) continue;
                failures++;
                _out.WriteLine($"check finds something in {m.FolderName}/{Path.GetFileName(dll)}: {string.Join("; ", r.MissingAssemblies.Concat(r.MissingMembers).Take(5))}");
            }
        }
        _out.WriteLine($"{failures} DLLs with something the check finds");

        // Dropping the game's own mods changes nothing.
        using var staging = Importer.Stage(new[] { game.Plugins });
        var plan = Planner.Plan(game, staging);
        Assert.All(plan.Changes, c => Assert.Equal(ChangeKind.Unchanged, c.Kind));
        Assert.False(plan.HasWork);
    }

    /// <summary>RML_REAL_EXPORT: a zip of all the game's mods is made there (as "Make a zip of all mods").</summary>
    [Fact]
    public void Export()
    {
        var game = Game();
        var zip = Environment.GetEnvironmentVariable("RML_REAL_EXPORT");
        if (game == null || string.IsNullOrEmpty(zip)) return;
        var mods = InstalledMods.Scan(game);
        Exporter.Export(game, mods, zip, complete: true);
        _out.WriteLine($"{mods.Count} mods, {new FileInfo(zip).Length / 1048576.0:0.0} MB");
    }

    [Fact]
    public void Drops()
    {
        var game = Game();
        var drops = Environment.GetEnvironmentVariable("RML_REAL_DROPS");
        if (game == null || string.IsNullOrEmpty(drops)) return;
        Installer.IsGameRunning = () => false;
        try
        {
            using var staging = Importer.Stage(drops.Split(';', StringSplitOptions.RemoveEmptyEntries));
            var started = DateTime.Now;
            var plan = Planner.Plan(game, staging);
            _out.WriteLine($"planned in {(DateTime.Now - started).TotalSeconds:0.0} s; checked: {plan.Checked}; set: {plan.LooksLikeASet}, complete: {staging.CompleteSet}");
            foreach (var c in plan.Changes.OrderBy(c => c.Kind).ThenBy(c => c.Mod.FolderName))
            {
                _out.WriteLine($"{c.Kind,-9} {c.Mod.FolderName} ({c.Mod.DisplayName} {c.Mod.Version}) -> {Path.GetRelativePath(game.Root, c.TargetDir)}" +
                               (c.Replaces.Count > 0 ? $" replacing {string.Join(", ", c.Replaces.Select(r => Path.GetRelativePath(game.Root, r)))}" : ""));
                if (c.Kind == ChangeKind.Blocked)
                {
                    _out.WriteLine($"          {c.Reason}");
                    foreach (var d in c.Details) _out.WriteLine($"          {d}");
                }
            }
            foreach (var e in plan.Extras) _out.WriteLine($"extra     {e.FolderName}");
            foreach (var cfg in plan.ConfigsToAdd) _out.WriteLine($"config    {cfg.RelativePath}");
            foreach (var n in plan.Notes) _out.WriteLine($"note      {n}");

            if (Environment.GetEnvironmentVariable("RML_REAL_APPLY") == "1")
            {
                var result = Installer.Apply(plan);
                _out.WriteLine(result.Ok ? "APPLIED" : "FAILED");
                foreach (var l in result.Lines) _out.WriteLine("  " + l);
                if (result.BackupFolder != null) _out.WriteLine("  backup: " + result.BackupFolder);
                Assert.True(result.Ok);
            }
        }
        finally
        {
            Installer.IsGameRunning = GameProcess.IsRunning;
        }
    }
}
