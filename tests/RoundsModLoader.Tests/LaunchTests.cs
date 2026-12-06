using RoundsModLoader.Core;
using Xunit;

namespace RoundsModLoader.Tests;

/// <summary>Starting the game: what is started on each system, following BepInEx's log, and macOS's
/// download mark. Nothing here starts ROUNDS: the games are made-up ones.</summary>
public class LaunchTests
{
    const string Loaded2 =
        "[Message:   BepInEx] BepInEx 5.4.23 - ROUNDS\n" +
        "[Info   :   BepInEx] Loading [Card Kit 1.2.0]\n" +
        "[Info   :   BepInEx] Loading [Extra Cards 1.0.0]\n";
    const string Complete = "[Message:   BepInEx] Chainloader startup complete\n";

    // ---- What is started ----

    [Fact]
    public void On_Windows_it_starts_ROUNDS_exe_in_the_game_folder()
    {
        using var g = new FakeGame();
        var c = GameLauncher.CommandFor(g.Game, mac: false, out var problem);
        Assert.NotNull(c);
        Assert.Equal("", problem);
        Assert.Equal(Path.Combine(g.Root, "ROUNDS.exe"), c!.FileName);
        Assert.Empty(c.Arguments);
        Assert.Equal(g.Root, c.WorkingDirectory);
    }

    [Fact]
    public void On_Windows_a_game_without_winhttp_dll_would_start_without_mods()
    {
        using var g = new FakeGame();
        File.Delete(Path.Combine(g.Root, "winhttp.dll"));
        Assert.Null(GameLauncher.CommandFor(g.Game, mac: false, out var problem));
        Assert.Contains("winhttp.dll", problem);
    }

    [Fact]
    public void On_a_Mac_it_starts_run_bepinex_sh()
    {
        using var g = new FakeGame(mac: true);
        var c = GameLauncher.CommandFor(g.Game, mac: true, out var problem);
        Assert.NotNull(c);
        Assert.Equal("", problem);
        Assert.Equal("/bin/sh", c!.FileName);
        Assert.Equal(new[] { Path.Combine(g.Root, "run_bepinex.sh"), "-ApplePersistenceIgnoreState", "YES" }, c.Arguments);
        Assert.Equal(g.Root, c.WorkingDirectory);
    }

    [Theory]
    [InlineData("run_bepinex.sh")]
    [InlineData("libdoorstop.dylib")]
    public void On_a_Mac_a_game_without_BepInExs_start_files_is_refused(string file)
    {
        using var g = new FakeGame(mac: true);
        File.Delete(Path.Combine(g.Root, file));
        Assert.Null(GameLauncher.CommandFor(g.Game, mac: true, out var problem));
        Assert.Contains(file, problem);
    }

    [Fact]
    public void A_Windows_game_isnt_started_as_a_Mac_one_or_the_other_way_round()
    {
        using var win = new FakeGame();
        Assert.Null(GameLauncher.CommandFor(win.Game, mac: true, out var p1));
        Assert.Contains("ROUNDS.app", p1);
        using var mac = new FakeGame(mac: true);
        Assert.Null(GameLauncher.CommandFor(mac.Game, mac: false, out var p2));
        Assert.Contains("ROUNDS.exe", p2);
    }

    [Fact]
    public void Steam_app_id_is_written_only_when_missing()
    {
        using var g = new FakeGame();
        var file = Path.Combine(g.Root, "steam_appid.txt");
        Assert.True(GameLauncher.EnsureSteamAppId(g.Game));
        Assert.Equal("1557740", File.ReadAllText(file));

        File.WriteAllText(file, "1557740\n");
        Assert.False(GameLauncher.EnsureSteamAppId(g.Game));
        Assert.Equal("1557740\n", File.ReadAllText(file));
    }

    // ---- Following BepInEx's log ----

    static (LaunchWatch Watch, string Log) Watch(FakeGame g)
    {
        var log = GameLauncher.LogPath(g.Game);
        return (new LaunchWatch(log, DateTime.UtcNow), log);
    }

    [Fact]
    public void The_mods_have_loaded_when_BepInEx_says_its_done()
    {
        using var g = new FakeGame();
        var (w, log) = Watch(g);
        Assert.Null(w.Check(gameRunning: true, TimeSpan.FromSeconds(2)));
        Assert.False(w.Started);

        File.WriteAllText(log, Loaded2);
        Assert.Null(w.Check(gameRunning: true, TimeSpan.FromSeconds(5)));
        Assert.True(w.Started);
        Assert.Equal(2, w.Loaded);

        File.AppendAllText(log, Complete);
        Assert.Equal(LaunchOutcome.Loaded, w.Check(gameRunning: true, TimeSpan.FromSeconds(8)));
        Assert.Empty(w.Failures);
    }

    [Fact]
    public void Mods_that_didnt_load_are_listed()
    {
        using var g = new FakeGame();
        var (w, log) = Watch(g);
        File.WriteAllText(log, Loaded2 +
            "[Error  :   BepInEx] Could not load [Old Mod 1.0.0] because it has missing dependencies: com.example.gone\r\n" +
            "[Error  :   BepInEx] Error loading [Broken 2.0.0] : System.TypeLoadException\r\n" + Complete);
        Assert.Equal(LaunchOutcome.LoadedWithProblems, w.Check(gameRunning: true, TimeSpan.FromSeconds(8)));
        Assert.Equal(new[]
        {
            "Could not load [Old Mod 1.0.0] because it has missing dependencies: com.example.gone",
            "Error loading [Broken 2.0.0] : System.TypeLoadException",
        }, w.Failures);
    }

    [Fact]
    public void A_log_from_an_earlier_start_doesnt_count()
    {
        using var g = new FakeGame();
        var log = GameLauncher.LogPath(g.Game);
        File.WriteAllText(log, Loaded2 + Complete);
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddHours(-1));
        var w = new LaunchWatch(log, DateTime.UtcNow);

        Assert.Null(w.Check(gameRunning: true, TimeSpan.FromSeconds(30)));
        Assert.False(w.Started);
        Assert.Equal(LaunchOutcome.NoModLoader, w.Check(gameRunning: true, TimeSpan.FromSeconds(91)));
        Assert.Equal(LaunchOutcome.ClosedEarly, w.Check(gameRunning: false, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_game_that_closes_before_the_mods_loaded_closed_early()
    {
        using var g = new FakeGame();
        var (w, log) = Watch(g);
        File.WriteAllText(log, Loaded2);
        Assert.Equal(LaunchOutcome.ClosedEarly, w.Check(gameRunning: false, TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public void A_start_that_takes_over_five_minutes_is_given_up_on()
    {
        using var g = new FakeGame();
        var (w, log) = Watch(g);
        File.WriteAllText(log, Loaded2);
        Assert.Null(w.Check(gameRunning: true, TimeSpan.FromMinutes(4)));
        Assert.Equal(LaunchOutcome.TooSlow, w.Check(gameRunning: true, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void The_log_can_be_read_while_the_game_writes_it()
    {
        using var g = new FakeGame();
        var (w, log) = Watch(g);
        // BepInEx keeps its log open for writing and lets others read it.
        using var writer = new StreamWriter(new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        writer.Write(Loaded2 + Complete);
        Assert.Equal(LaunchOutcome.Loaded, w.Check(gameRunning: true, TimeSpan.FromSeconds(8)));
    }

    // ---- On a real Mac only (the build's Mac runs these) ----

    [Fact]
    public void On_a_Mac_the_download_mark_comes_off_the_game()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var g = new FakeGame(mac: true);
        Assert.False(MacDownloadMark.IsOn(g.Root));

        var dylib = Path.Combine(g.Root, "libdoorstop.dylib");
        var app = Path.Combine(g.Root, "ROUNDS.app");
        var mod = Path.Combine(g.Plugins, "CardKit", "CardKit.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(mod)!);
        File.WriteAllText(mod, "a mod");
        var backup = Path.Combine(g.Game.Backups, "2026-12-05 10-00-00", "Old.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.WriteAllText(backup, "an old mod");
        foreach (var p in new[] { dylib, app, mod, backup }) MacDownloadMark.Put(p);

        Assert.True(MacDownloadMark.Has(dylib));
        Assert.True(MacDownloadMark.IsOn(g.Root));
        Assert.Equal(3, MacDownloadMark.Clear(g.Root));
        Assert.False(MacDownloadMark.Has(dylib));
        Assert.False(MacDownloadMark.Has(app));
        Assert.False(MacDownloadMark.Has(mod));
        Assert.True(MacDownloadMark.Has(backup)); // the app's own backups are left alone
        Assert.False(MacDownloadMark.IsOn(g.Root));
    }

    [Fact]
    public void On_a_Mac_the_game_starts_and_its_mods_load()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var g = new FakeGame(mac: true);
        // A stand-in for BepInEx's run_bepinex.sh: writes the log a game with two mods would, then "plays" a bit.
        File.WriteAllText(Path.Combine(g.Root, "run_bepinex.sh"),
            "#!/bin/sh\n" +
            "printf '%s\\n' \"$@\" > args.txt\n" +
            "printf '" + (Loaded2 + Complete).Replace("\n", "\\n") + "' > BepInEx/LogOutput.log\n" +
            "sleep 2\n");
        var command = GameLauncher.CommandFor(g.Game, mac: true, out var problem) ?? throw new Exception(problem);

        var started = DateTime.UtcNow;
        var running = GameLauncher.StartProcess(command);
        var w = new LaunchWatch(GameLauncher.LogPath(g.Game), started);
        LaunchOutcome? outcome = null;
        for (var i = 0; i < 100 && outcome == null; i++)
        {
            Thread.Sleep(100);
            outcome = w.Check(running(), DateTime.UtcNow - started);
        }
        Assert.Equal(LaunchOutcome.Loaded, outcome);
        Assert.Equal(2, w.Loaded);
        Assert.Equal("-ApplePersistenceIgnoreState\nYES\n", File.ReadAllText(Path.Combine(g.Root, "args.txt")));

        for (var i = 0; i < 100 && running(); i++) Thread.Sleep(100);
        Assert.False(running());
    }

    [Fact]
    public void On_a_Mac_a_game_that_fails_to_start_closed_early()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var g = new FakeGame(mac: true); // its run_bepinex.sh just fails
        var command = GameLauncher.CommandFor(g.Game, mac: true, out var problem) ?? throw new Exception(problem);
        var started = DateTime.UtcNow;
        var running = GameLauncher.StartProcess(command);
        var w = new LaunchWatch(GameLauncher.LogPath(g.Game), started);
        LaunchOutcome? outcome = null;
        for (var i = 0; i < 100 && outcome == null; i++)
        {
            Thread.Sleep(100);
            outcome = w.Check(running(), DateTime.UtcNow - started);
        }
        Assert.Equal(LaunchOutcome.ClosedEarly, outcome);
    }
}
