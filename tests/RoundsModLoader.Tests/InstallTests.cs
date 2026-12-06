using RoundsModLoader.Core;
using Xunit;

// The installer's test hooks are static, so the tests run one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace RoundsModLoader.Tests;

public class InstallTests : IDisposable
{
    readonly FakeGame _g = new();

    public InstallTests()
    {
        Installer.IsGameRunning = () => false;
        Installer.FailAfterSteps = null;
    }

    public void Dispose()
    {
        Installer.IsGameRunning = GameProcess.IsRunning;
        Installer.FailAfterSteps = null;
        _g.Dispose();
    }

    InstallPlan PlanFor(params string[] paths) => Planner.Plan(_g.Game, Importer.Stage(paths));

    string InstallNow(string folder, string guid, string version, bool disabled = false, string? fileName = null)
    {
        var dir = Path.Combine(disabled ? _g.Game.PluginsDisabled : _g.Plugins, folder);
        return _g.MakeMod(dir, fileName != null ? Path.GetFileNameWithoutExtension(fileName) : folder, guid, folder, version, fileName: fileName);
    }

    [Fact]
    public void A_dll_goes_into_its_own_folder()
    {
        var dll = _g.MakeMod(_g.Drops, "MayhemCards", "com.test.mayhem", "MAYHEM Cards", "1.0.0");
        using var plan = new PlanScope(PlanFor(dll));

        var c = Assert.Single(plan.Plan.Changes);
        Assert.Equal(ChangeKind.Add, c.Kind);
        Assert.Equal("MAYHEM Cards", c.Mod.DisplayName);
        Assert.True(plan.Plan.Checked);

        var result = Installer.Apply(plan.Plan);
        Assert.True(result.Ok, string.Join("\n", result.Lines));
        Assert.True(File.Exists(Path.Combine(_g.Plugins, "MayhemCards", "MayhemCards.dll")));
        Assert.Null(result.BackupFolder); // nothing was replaced
        Assert.Contains("Added MAYHEM Cards 1.0.0", result.Lines);
        Assert.True(File.Exists(Path.Combine(_g.Game.Backups, "history.txt")));
    }

    [Fact]
    public void An_update_keeps_the_old_copy_as_a_backup()
    {
        var old = InstallNow("Snappy", "com.test.snappy", "1.0.0");
        var oldBytes = File.ReadAllBytes(old);
        var dll = _g.MakeMod(Path.Combine(_g.Drops, "new"), "Snappy", "com.test.snappy", "Snappy", "1.1.0");
        using var plan = new PlanScope(PlanFor(dll));

        var c = Assert.Single(plan.Plan.Changes);
        Assert.Equal(ChangeKind.Update, c.Kind);
        var result = Installer.Apply(plan.Plan);
        Assert.True(result.Ok);
        Assert.Contains("Updated Snappy from 1.0.0 to 1.1.0", result.Lines);
        Assert.Equal(File.ReadAllBytes(dll), File.ReadAllBytes(Path.Combine(_g.Plugins, "Snappy", "Snappy.dll")));
        Assert.NotNull(result.BackupFolder);
        Assert.Equal(oldBytes, File.ReadAllBytes(Path.Combine(result.BackupFolder!, "plugins", "Snappy", "Snappy.dll")));
    }

    [Fact]
    public void An_empty_folder_is_not_a_mod()
    {
        Directory.CreateDirectory(Path.Combine(_g.Plugins, "Leftover"));
        InstallNow("CardKit", "com.test.cardkit", "1.2.0");
        Assert.Equal("CardKit", Assert.Single(InstalledMods.Scan(_g.Game)).FolderName);

        // A mod that goes into a folder with that name just goes in.
        var dll = _g.MakeMod(_g.Drops, "Leftover", "com.test.leftover", "Leftover", "1.0.0");
        using var plan = new PlanScope(PlanFor(dll));
        Assert.Equal(ChangeKind.Add, Assert.Single(plan.Plan.Changes).Kind);
        var result = Installer.Apply(plan.Plan);
        Assert.True(result.Ok, string.Join("\n", result.Lines));
        Assert.True(File.Exists(Path.Combine(_g.Plugins, "Leftover", "Leftover.dll")));
        Assert.Null(result.BackupFolder); // nothing worth keeping was taken out
    }

    [Fact]
    public void The_same_files_again_change_nothing()
    {
        var installed = InstallNow("CardKit", "com.test.cardkit", "1.2.0");
        var copy = Path.Combine(_g.Drops, "CardKit.dll");
        File.Copy(installed, copy);
        using var plan = new PlanScope(PlanFor(copy));

        Assert.Equal(ChangeKind.Unchanged, Assert.Single(plan.Plan.Changes).Kind);
        Assert.False(plan.Plan.HasWork);
    }

    [Fact]
    public void The_same_mod_in_another_folder_is_replaced_by_its_guid()
    {
        InstallNow("Author-Cool_Mod", "com.test.cool", "1.0.0", fileName: "Cool.dll");
        var dll = _g.MakeMod(_g.Drops, "Cool", "com.test.cool", "Cool", "2.0.0");
        using var plan = new PlanScope(PlanFor(dll));

        var c = Assert.Single(plan.Plan.Changes);
        Assert.Equal(ChangeKind.Update, c.Kind);
        Assert.Contains(Path.Combine(_g.Plugins, "Author-Cool_Mod"), c.Replaces);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.False(Directory.Exists(Path.Combine(_g.Plugins, "Author-Cool_Mod")));
        Assert.True(File.Exists(Path.Combine(_g.Plugins, "Cool", "Cool.dll")));
    }

    [Fact]
    public void A_switched_off_mod_stays_switched_off()
    {
        InstallNow("Quiet", "com.test.quiet", "1.0.0", disabled: true);
        var dll = _g.MakeMod(_g.Drops, "Quiet", "com.test.quiet", "Quiet", "1.0.1");
        using var plan = new PlanScope(PlanFor(dll));

        var c = Assert.Single(plan.Plan.Changes);
        Assert.True(c.TargetDisabled);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.True(File.Exists(Path.Combine(_g.Game.PluginsDisabled, "Quiet", "Quiet.dll")));
        Assert.False(Directory.Exists(Path.Combine(_g.Plugins, "Quiet")));
    }

    [Fact]
    public void A_mod_for_another_game_version_is_left_out_unless_wanted()
    {
        var dll = _g.MakeMod(_g.Drops, "OldMod", "com.test.old", "Old Mod", "1.0.0", calls: "Fly"); // Player.Fly doesn't exist
        var before = _g.Snapshot();
        using var plan = new PlanScope(PlanFor(dll));

        var c = Assert.Single(plan.Plan.Changes);
        Assert.Equal(ChangeKind.Risky, c.Kind);
        Assert.Contains("doesn't have", c.Reason);
        Assert.Contains(c.Details, d => d.Contains("Player::Fly"));
        Assert.False(plan.Plan.IncludeRisky);
        Assert.False(plan.Plan.HasWork);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.Equal(before, _g.Snapshot());

        // Ticked "put in anyway":
        var anyway = Planner.Plan(_g.Game, plan.Plan.Staging, includeRisky: true);
        Assert.True(anyway.HasWork);
        var result = Installer.Apply(anyway);
        Assert.Contains("Added Old Mod 1.0.0", result.Lines);
        Assert.True(File.Exists(Path.Combine(_g.Plugins, "OldMod", "OldMod.dll")));
    }

    [Fact]
    public void An_update_no_worse_than_the_copy_in_the_game_goes_in()
    {
        // The game runs a copy with a problem (as real games do: a mod can work with an unused part broken).
        _g.MakeMod(Path.Combine(_g.Plugins, "Perf"), "Perf", "com.test.perf", "Perf", "1.0.0", calls: "Fly");
        var same = _g.MakeMod(Path.Combine(_g.Drops, "a"), "Perf", "com.test.perf", "Perf", "1.0.1", calls: "Fly");
        using (var plan = new PlanScope(PlanFor(same)))
            Assert.Equal(ChangeKind.Update, Assert.Single(plan.Plan.Changes).Kind);

        // A new problem the old copy didn't have is not "no worse".
        var worse = _g.MakeMod(Path.Combine(_g.Drops, "b"), "Perf", "com.test.perf", "Perf", "1.0.2", calls: "Swim");
        using (var plan = new PlanScope(PlanFor(worse)))
            Assert.Equal(ChangeKind.Risky, Assert.Single(plan.Plan.Changes).Kind);
    }

    [Fact]
    public void A_mod_that_uses_another_mods_code_needs_that_mod()
    {
        var kit = _g.MakeMod(Path.Combine(_g.Drops, "kit"), "CardKit", "com.test.cardkit", "Card Kit", "1.2.0");
        var pack = _g.MakeMod(Path.Combine(_g.Drops, "pack"), "MayhemCards", "com.test.mayhem", "MAYHEM Cards", "1.0.0", usesAssembly: kit);

        using (var alone = new PlanScope(PlanFor(pack)))
        {
            var c = Assert.Single(alone.Plan.Changes);
            Assert.Equal(ChangeKind.Risky, c.Kind);
            Assert.Contains("CardKit.dll", c.Reason);
        }
        using (var both = new PlanScope(PlanFor(pack, kit)))
        {
            Assert.All(both.Plan.Changes, c => Assert.Equal(ChangeKind.Add, c.Kind));
            Assert.True(Installer.Apply(both.Plan).Ok);
        }
        // Now that Card Kit is in the game, the pack alone is fine.
        Directory.Delete(Path.Combine(_g.Plugins, "MayhemCards"), recursive: true);
        using var again = new PlanScope(PlanFor(pack));
        Assert.Equal(ChangeKind.Add, Assert.Single(again.Plan.Changes).Kind);
    }

    [Fact]
    public void Hard_dependencies_must_be_there_and_soft_ones_needn_t()
    {
        var hard = _g.MakeMod(Path.Combine(_g.Drops, "a"), "NeedsLib", "com.test.needs", "Needs Lib", "1.0.0", deps: new[] { ("com.test.lib", 1) });
        var soft = _g.MakeMod(Path.Combine(_g.Drops, "b"), "LikesLib", "com.test.likes", "Likes Lib", "1.0.0", deps: new[] { ("com.test.lib", 2) });
        using (var plan = new PlanScope(PlanFor(hard, soft)))
        {
            var needs = plan.Plan.Changes.Single(c => c.Mod.FolderName == "NeedsLib");
            Assert.Equal(ChangeKind.Blocked, needs.Kind);
            Assert.Contains("com.test.lib", needs.Reason);
            Assert.Equal(ChangeKind.Add, plan.Plan.Changes.Single(c => c.Mod.FolderName == "LikesLib").Kind);
        }
        InstallNow("Lib", "com.test.lib", "1.0.0");
        using var withLib = new PlanScope(PlanFor(hard));
        Assert.Equal(ChangeKind.Add, Assert.Single(withLib.Plan.Changes).Kind);
    }

    [Fact]
    public void Whatever_needs_a_risky_mod_goes_in_with_it_or_not_at_all()
    {
        var broken = _g.MakeMod(Path.Combine(_g.Drops, "a"), "Broken", "com.test.broken", "Broken", "1.0.0", calls: "Fly");
        var user = _g.MakeMod(Path.Combine(_g.Drops, "b"), "User", "com.test.user", "User", "1.0.0", deps: new[] { ("com.test.broken", 1) });
        using var plan = new PlanScope(PlanFor(broken, user));
        Assert.All(plan.Plan.Changes, c => Assert.Equal(ChangeKind.Risky, c.Kind));
        Assert.Contains("Broken", plan.Plan.Changes.Single(c => c.Mod.FolderName == "User").Reason);

        var both = Planner.Plan(_g.Game, plan.Plan.Staging, includeRisky: true);
        Assert.Equal(2, both.ToApply.Count());
    }

    [Fact]
    public void Whatever_needs_a_blocked_mod_is_blocked_too()
    {
        var needsLib = _g.MakeMod(Path.Combine(_g.Drops, "a"), "NeedsLib", "com.test.needs", "Needs Lib", "1.0.0", deps: new[] { ("com.test.lib", 1) });
        var user = _g.MakeMod(Path.Combine(_g.Drops, "b"), "User", "com.test.user", "User", "1.0.0", deps: new[] { ("com.test.needs", 1) });
        using var plan = new PlanScope(PlanFor(needsLib, user));
        Assert.All(plan.Plan.Changes, c => Assert.Equal(ChangeKind.Blocked, c.Kind));
    }

    [Fact]
    public void A_zip_from_this_app_puts_risky_mods_in()
    {
        // In the sender's game the mod runs, problem and all: on the other side it goes in too.
        _g.MakeMod(Path.Combine(_g.Plugins, "Perf"), "Perf", "com.test.perf", "Perf", "1.0.0", calls: "Fly");
        var zip = Path.Combine(_g.Drops, "perf.zip");
        Exporter.Export(_g.Game, InstalledMods.Scan(_g.Game), zip, complete: false);

        using var other = new FakeGame();
        using var plan = new PlanScope(Planner.Plan(other.Game, Importer.Stage(new[] { zip })));
        Assert.True(plan.Plan.Staging.FromThisApp);
        Assert.True(plan.Plan.IncludeRisky);
        Assert.Equal(ChangeKind.Risky, Assert.Single(plan.Plan.Changes).Kind);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.True(File.Exists(Path.Combine(other.Plugins, "Perf", "Perf.dll")));
    }

    [Fact]
    public void A_thunderstore_download_goes_into_author_name()
    {
        var dll = _g.MakeMod(Path.Combine(_g.Drops, "ts"), "Cool", "com.test.cool", "Cool", "1.2.3");
        var zip = ZipMaker.Make(Path.Combine(_g.Drops, "Author-Cool_Mod-1.2.3.zip"),
            ("manifest.json", null, "{\"name\":\"Cool_Mod\",\"version_number\":\"1.2.3\",\"dependencies\":[]}"),
            ("icon.png", null, "png"), ("README.md", null, "# Cool"), ("Cool.dll", dll, null));
        using var plan = new PlanScope(PlanFor(zip));

        var c = Assert.Single(plan.Plan.Changes);
        Assert.Equal("Author-Cool_Mod", c.Mod.FolderName);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.Equal(new[] { "Cool.dll" }, Directory.GetFiles(Path.Combine(_g.Plugins, "Author-Cool_Mod")).Select(Path.GetFileName));
    }

    [Fact]
    public void The_mod_loader_itself_is_not_a_mod()
    {
        var zip = ZipMaker.Make(Path.Combine(_g.Drops, "BepInEx-BepInExPack_ROUNDS-5.4.1900.zip"),
            ("manifest.json", null, "{\"name\":\"BepInExPack_ROUNDS\",\"version_number\":\"5.4.1900\"}"),
            ("BepInExPack/BepInEx/core/BepInEx.dll", _g.BepInExDll, null));
        using var plan = new PlanScope(PlanFor(zip));
        Assert.Empty(plan.Plan.Changes);
        Assert.Contains(plan.Plan.Notes, n => n.Contains("mod loader itself"));
    }

    [Fact]
    public void A_zip_of_a_set_brings_its_mods_switched_off_ones_and_new_settings()
    {
        var a = _g.MakeMod(Path.Combine(_g.Drops, "a"), "A", "com.test.a", "A", "1.0.0");
        var b = _g.MakeMod(Path.Combine(_g.Drops, "b"), "B", "com.test.b", "B", "1.0.0");
        var c = _g.MakeMod(Path.Combine(_g.Drops, "c"), "C", "com.test.c", "C", "1.0.0");
        File.WriteAllText(Path.Combine(_g.Game.Config, "com.test.b.cfg"), "mine");
        var zip = ZipMaker.Make(Path.Combine(_g.Drops, "set.zip"),
            ("plugins/A/A.dll", a, null), ("plugins/B/B.dll", b, null), ("plugins-disabled/C/C.dll", c, null),
            ("config/com.test.a.cfg", null, "theirs a"), ("config/com.test.b.cfg", null, "theirs b"),
            ("READ ME.txt", null, "hello"), ("__MACOSX/plugins/A/._A.dll", null, "junk"), ("plugins/.DS_Store", null, "junk"));
        using var plan = new PlanScope(PlanFor(zip));

        Assert.Equal(new[] { "A", "B", "C" }, plan.Plan.Changes.Select(x => x.Mod.FolderName).OrderBy(x => x));
        Assert.True(plan.Plan.Changes.Single(x => x.Mod.FolderName == "C").TargetDisabled);
        Assert.Equal("com.test.a.cfg", Assert.Single(plan.Plan.ConfigsToAdd).RelativePath);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_g.Game.Config, "com.test.b.cfg"))); // the player's settings stay
        Assert.Equal("theirs a", File.ReadAllText(Path.Combine(_g.Game.Config, "com.test.a.cfg")));
        Assert.True(File.Exists(Path.Combine(_g.Game.PluginsDisabled, "C", "C.dll")));
        Assert.False(File.Exists(Path.Combine(_g.Plugins, "A", "._A.dll")));
        Assert.False(File.Exists(Path.Combine(_g.Plugins, ".DS_Store")));
    }

    [Fact]
    public void A_zipped_mod_folder_is_one_mod()
    {
        var dll = _g.MakeMod(Path.Combine(_g.Drops, "x"), "GlitchCards", "com.test.glitch", "GLITCH Cards", "1.0.0");
        var zip = ZipMaker.Make(Path.Combine(_g.Drops, "GlitchCards.zip"), ("GlitchCards/GlitchCards.dll", dll, null), ("GlitchCards/CARDS.txt", null, "cards"));
        using var plan = new PlanScope(PlanFor(zip));
        var c = Assert.Single(plan.Plan.Changes);
        Assert.Equal("GlitchCards", c.Mod.FolderName);
        Assert.True(File.Exists(Path.Combine(c.Mod.StagedDir, "CARDS.txt")));
    }

    [Fact]
    public void Files_that_point_outside_a_zip_are_never_unpacked()
    {
        var dll = _g.MakeMod(Path.Combine(_g.Drops, "x"), "Fine", "com.test.fine", "Fine", "1.0.0");
        var zip = ZipMaker.Make(Path.Combine(_g.Drops, "evil.zip"), ("Fine/Fine.dll", dll, null), ("../../evil.txt", null, "bad"));
        using var plan = new PlanScope(PlanFor(zip));
        Assert.Contains(plan.Plan.Notes, n => n.Contains("pointed outside"));
        Assert.False(File.Exists(Path.Combine(plan.Plan.Staging.Root, "..", "evil.txt")));
        Assert.Equal("Fine", Assert.Single(plan.Plan.Changes).Mod.FolderName);
    }

    [Fact]
    public void Something_that_is_not_a_mod_is_only_noted()
    {
        var txt = Path.Combine(_g.Drops, "notes.txt");
        File.WriteAllText(txt, "hi");
        using var plan = new PlanScope(PlanFor(txt));
        Assert.Empty(plan.Plan.Changes);
        Assert.Contains(plan.Plan.Notes, n => n.Contains("not a mod file"));
    }

    [Fact]
    public void A_failure_halfway_puts_everything_back()
    {
        InstallNow("Snappy", "com.test.snappy", "1.0.0");
        InstallNow("Old", "com.test.old", "1.0.0");
        var update = _g.MakeMod(Path.Combine(_g.Drops, "u"), "Snappy", "com.test.snappy", "Snappy", "1.1.0");
        var add = _g.MakeMod(Path.Combine(_g.Drops, "n"), "Fresh", "com.test.fresh", "Fresh", "1.0.0");
        var zip = ZipMaker.Make(Path.Combine(_g.Drops, "set.zip"),
            ("plugins/Snappy/Snappy.dll", update, null), ("plugins/Fresh/Fresh.dll", add, null), ("config/com.test.fresh.cfg", null, "x"),
            ("rounds-mod-loader.json", null, "{\"format\":1,\"complete\":true}"));
        var before = _g.Snapshot();

        // 7 steps: Fresh copied and moved in, Snappy's old copy out, the new one copied and moved in,
        // Old taken out, the setting added. A failure after each of them.
        for (var failAt = 0; failAt < 7; failAt++)
        {
            using var plan = new PlanScope(PlanFor(zip));
            Assert.True(plan.Plan.RemoveExtras); // "Old" isn't in the set
            Installer.FailAfterSteps = failAt;
            var result = Installer.Apply(plan.Plan);
            Installer.FailAfterSteps = null;
            Assert.False(result.Ok);
            Assert.Contains(result.Lines, l => l.Contains("nothing has changed"));
            Assert.Equal(before, _g.Snapshot());
        }
    }

    [Fact]
    public void Nothing_changes_while_the_game_is_open()
    {
        var dll = _g.MakeMod(_g.Drops, "Fresh", "com.test.fresh", "Fresh", "1.0.0");
        var before = _g.Snapshot();
        using var plan = new PlanScope(PlanFor(dll));
        Installer.IsGameRunning = () => true;
        var result = Installer.Apply(plan.Plan);
        Assert.False(result.Ok);
        Assert.Equal(Installer.GameRunningMessage, result.Lines[0]);
        Assert.Equal(before, _g.Snapshot());
    }

    [Fact]
    public void Taking_mods_out_keeps_them_as_a_backup()
    {
        InstallNow("A", "com.test.a", "1.0.0");
        InstallNow("B", "com.test.b", "1.0.0");
        var mods = InstalledMods.Scan(_g.Game);
        var result = Installer.Remove(_g.Game, mods.Where(m => m.FolderName == "A").ToList());
        Assert.True(result.Ok);
        Assert.False(Directory.Exists(Path.Combine(_g.Plugins, "A")));
        Assert.True(Directory.Exists(Path.Combine(_g.Plugins, "B")));
        Assert.True(File.Exists(Path.Combine(result.BackupFolder!, "plugins", "A", "A.dll")));
    }

    [Fact]
    public void A_zip_of_all_mods_makes_another_game_match()
    {
        // This game: X on, Y switched off, a setting for X.
        InstallNow("X", "com.test.x", "1.0.0");
        InstallNow("Y", "com.test.y", "1.0.0", disabled: true);
        File.WriteAllText(Path.Combine(_g.Game.Config, "com.test.x.cfg"), "x settings");
        var zip = Path.Combine(_g.Drops, "all.zip");
        Exporter.Export(_g.Game, InstalledMods.Scan(_g.Game), zip, complete: true);

        // The other game: an older X and an extra Z.
        using var other = new FakeGame(mac: true);
        other.MakeMod(Path.Combine(other.Plugins, "X"), "X", "com.test.x", "X", "0.9.0");
        other.MakeMod(Path.Combine(other.Plugins, "Z"), "Z", "com.test.z", "Z", "1.0.0");
        using var plan = new PlanScope(Planner.Plan(other.Game, Importer.Stage(new[] { zip })));

        Assert.True(plan.Plan.Staging.CompleteSet);
        Assert.True(plan.Plan.RemoveExtras);
        Assert.Equal("Z", Assert.Single(plan.Plan.Extras).FolderName);
        var result = Installer.Apply(plan.Plan);
        Assert.True(result.Ok, string.Join("\n", result.Lines));

        Assert.Equal(File.ReadAllBytes(Path.Combine(_g.Plugins, "X", "X.dll")), File.ReadAllBytes(Path.Combine(other.Plugins, "X", "X.dll")));
        Assert.True(File.Exists(Path.Combine(other.Game.PluginsDisabled, "Y", "Y.dll")));
        Assert.False(Directory.Exists(Path.Combine(other.Plugins, "Z")));
        Assert.Equal("x settings", File.ReadAllText(Path.Combine(other.Game.Config, "com.test.x.cfg")));
        Assert.Contains("Took out Z", result.Lines);
    }

    [Fact]
    public void A_zip_of_some_mods_leaves_the_others_alone()
    {
        InstallNow("X", "com.test.x", "1.0.0");
        var zip = Path.Combine(_g.Drops, "some.zip");
        Exporter.Export(_g.Game, InstalledMods.Scan(_g.Game), zip, complete: false);

        using var other = new FakeGame();
        other.MakeMod(Path.Combine(other.Plugins, "Z"), "Z", "com.test.z", "Z", "1.0.0");
        using var plan = new PlanScope(Planner.Plan(other.Game, Importer.Stage(new[] { zip })));
        Assert.False(plan.Plan.RemoveExtras);
        Assert.True(Installer.Apply(plan.Plan).Ok);
        Assert.True(Directory.Exists(Path.Combine(other.Plugins, "Z")));
        Assert.True(Directory.Exists(Path.Combine(other.Plugins, "X")));
    }

    /// <summary>Disposes a plan's staging folder.</summary>
    sealed class PlanScope : IDisposable
    {
        public InstallPlan Plan { get; }
        public PlanScope(InstallPlan plan) => Plan = plan;
        public void Dispose() => Plan.Staging.Dispose();
    }
}
