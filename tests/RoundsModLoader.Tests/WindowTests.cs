using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RoundsModLoader.Core;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(RoundsModLoader.Tests.TestApp))]

namespace RoundsModLoader.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();
}

/// <summary>The window, drawn without a screen. Pictures of it go into the test output folder
/// (window-*.png), to look at.</summary>
public class WindowTests
{
    static string Shots => Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "window-shots")).FullName;

    static async Task Settle(MainWindow w, Func<bool> until)
    {
        for (var i = 0; i < 200 && !until(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(25);
        }
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task Shows_the_game_its_mods_and_what_a_drop_changes()
    {
        Installer.IsGameRunning = () => false;
        using var g = new FakeGame();
        g.MakeMod(Path.Combine(g.Plugins, "CardKit"), "CardKit", "com.test.cardkit", "Card Kit", "1.2.0");
        g.MakeMod(Path.Combine(g.Plugins, "Snappy"), "Snappy", "com.test.snappy", "Snappy", "1.0.0");
        g.MakeMod(Path.Combine(g.Game.PluginsDisabled, "Quiet"), "Quiet", "com.test.quiet", "Quiet", "1.0.0");

        var w = new MainWindow(Array.Empty<string>(), g.Root) { Width = 760, Height = 820 };
        w.Show();
        await Settle(w, () => w.InstalledList.ItemCount == 3);
        Assert.Equal(g.Game.Root, w.GamePath.Text);
        Assert.Equal("Mods in the game (2 on, 1 switched off)", w.InstalledTitle.Text);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-start.png"));

        var add = g.MakeMod(Path.Combine(g.Drops, "a"), "MayhemCards", "com.test.mayhem", "MAYHEM Cards", "1.0.0");
        var update = g.MakeMod(Path.Combine(g.Drops, "b"), "Snappy", "com.test.snappy", "Snappy", "1.1.0");
        var broken = g.MakeMod(Path.Combine(g.Drops, "c"), "OldMod", "com.test.old", "Old Mod", "1.0.0", calls: "Fly");
        await w.AddFilesAsync(new[] { add, update, broken });
        await Settle(w, () => w.PrimaryButton.IsVisible);
        Assert.Equal("Ready to put in 2 mods", w.PanelTitle.Text);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-plan.png"));

        w.PrimaryButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(w, () => w.PanelTitle.Text?.StartsWith("Done") == true && w.InstalledList.ItemCount == 4);
        Assert.StartsWith("Done", w.PanelTitle.Text);
        Assert.True(File.Exists(Path.Combine(g.Plugins, "MayhemCards", "MayhemCards.dll")));
        Assert.False(Directory.Exists(Path.Combine(g.Plugins, "OldMod")));
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-done.png"));
        w.Close();
        Installer.IsGameRunning = GameProcess.IsRunning;
    }

    /// <summary>The picture in the README (window-shots/readme.png). The game's real path is a temp folder
    /// with the user name in it, so a made-up one is shown instead.</summary>
    [AvaloniaFact]
    public async Task Picture_for_the_readme()
    {
        Installer.IsGameRunning = () => false;
        using var g = new FakeGame();
        g.MakeMod(Path.Combine(g.Plugins, "CardKit"), "CardKit", "com.example.cardkit", "Card Kit", "1.2.0");
        g.MakeMod(Path.Combine(g.Plugins, "BetterMaps"), "BetterMaps", "com.example.bettermaps", "Better Maps", "2.0.1");
        g.MakeMod(Path.Combine(g.Plugins, "QuickRounds"), "QuickRounds", "com.example.quickrounds", "Quick Rounds", "1.0.0");
        g.MakeMod(Path.Combine(g.Game.PluginsDisabled, "BigHeads"), "BigHeads", "com.example.bigheads", "Big Heads", "1.0.0");

        var w = new MainWindow(Array.Empty<string>(), g.Root, mac: false) { Width = 760, Height = 900 };
        w.Show();
        await Settle(w, () => w.InstalledList.ItemCount == 4);

        var add = g.MakeMod(Path.Combine(g.Drops, "a"), "ExtraCards", "com.example.extracards", "Extra Cards", "1.0.0");
        var update = g.MakeMod(Path.Combine(g.Drops, "b"), "QuickRounds", "com.example.quickrounds", "Quick Rounds", "1.1.0");
        var old = g.MakeMod(Path.Combine(g.Drops, "c"), "OldMod", "com.example.old", "Old Mod", "1.0.0", calls: "Fly");
        await w.AddFilesAsync(new[] { add, update, old });
        await Settle(w, () => w.PrimaryButton.IsVisible);
        Assert.Equal("Ready to put in 2 mods", w.PanelTitle.Text);

        w.GamePath.Text = @"C:\Users\you\ROUNDS Modded";
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        w.CaptureRenderedFrame(); // the frame before the change
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "readme.png"));
        w.Close();
        Installer.IsGameRunning = GameProcess.IsRunning;
    }

    [AvaloniaFact]
    public async Task Says_so_when_there_is_no_game()
    {
        using var g = new FakeGame();
        var w = new MainWindow(Array.Empty<string>(), g.Drops) { Width = 760, Height = 820 };
        w.Show();
        await Settle(w, () => w.GamePath.Text == "No modded ROUNDS found.");
        Assert.Equal("No modded ROUNDS found.", w.GamePath.Text);
        Assert.Contains("no ROUNDS", w.GameStatus.Text);
        Assert.False(w.PlayButton.IsEnabled);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-no-game.png"));
        w.Close();
    }

    // ---- Play, with Steam and the game swapped for stand-ins: nothing real is started ----

    static void Click(Avalonia.Controls.Button b) =>
        b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

    sealed class StandIns : IDisposable
    {
        readonly (Func<bool>, Func<bool>, Func<LaunchCommand, Func<bool>>, TimeSpan, Func<bool>) _saved =
            (GameLauncher.IsSteamRunning, GameLauncher.StartSteam, GameLauncher.Start, GameLauncher.PollInterval, Installer.IsGameRunning);

        public bool SteamRunning;
        public int SteamStarts;
        public LaunchCommand? Started;

        public StandIns(Func<LaunchCommand, Func<bool>> game)
        {
            Installer.IsGameRunning = () => false;
            GameLauncher.IsSteamRunning = () => SteamRunning;
            GameLauncher.StartSteam = () => { SteamStarts++; SteamRunning = true; return true; };
            GameLauncher.Start = c => { Started = c; return game(c); };
            GameLauncher.PollInterval = TimeSpan.FromMilliseconds(20);
        }

        public void Dispose() =>
            (GameLauncher.IsSteamRunning, GameLauncher.StartSteam, GameLauncher.Start, GameLauncher.PollInterval, Installer.IsGameRunning) = _saved;
    }

    [AvaloniaFact]
    public async Task Play_starts_Steam_then_the_game_and_says_when_the_mods_have_loaded()
    {
        using var g = new FakeGame();
        g.MakeMod(Path.Combine(g.Plugins, "CardKit"), "CardKit", "com.test.cardkit", "Card Kit", "1.2.0");
        using var fake = new StandIns(_ =>
        {
            // What BepInEx writes as the game starts.
            File.WriteAllText(GameLauncher.LogPath(g.Game),
                "[Info   :   BepInEx] Loading [Card Kit 1.2.0]\n[Message:   BepInEx] Chainloader startup complete\n");
            return () => true;
        });

        var w = new MainWindow(Array.Empty<string>(), g.Root, mac: false) { Width = 760, Height = 820 };
        w.Show();
        await Settle(w, () => w.InstalledList.ItemCount == 1 && w.PlayButton.IsEnabled);
        Assert.False(w.MacBox.IsVisible);

        Click(w.PlayButton);
        await Settle(w, () => w.PanelTitle.Text == "Steam first");
        Assert.Equal("Steam first", w.PanelTitle.Text);
        Assert.Equal(1, fake.SteamStarts);
        Assert.Null(fake.Started);
        Assert.Equal("Play", w.PrimaryButton.Content);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-steam-first.png"));

        Click(w.PrimaryButton);
        await Settle(w, () => w.PanelTitle.Text == "Have fun!");
        Assert.Equal("Have fun!", w.PanelTitle.Text);
        Assert.Equal(Path.Combine(g.Root, "ROUNDS.exe"), fake.Started!.FileName);
        Assert.Equal("1557740", File.ReadAllText(Path.Combine(g.Root, "steam_appid.txt")));
        Assert.Equal(1, fake.SteamStarts);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-playing.png"));
        w.Close();
    }

    [AvaloniaFact]
    public async Task Play_wont_start_a_second_ROUNDS()
    {
        using var g = new FakeGame();
        using var fake = new StandIns(_ => () => true) { SteamRunning = true };
        Installer.IsGameRunning = () => true;
        var w = new MainWindow(Array.Empty<string>(), g.Root, mac: false) { Width = 760, Height = 820 };
        w.Show();
        await Settle(w, () => w.PlayButton.IsEnabled);
        Click(w.PlayButton);
        await Settle(w, () => w.PanelTitle.Text == "ROUNDS is already open");
        Assert.Equal("ROUNDS is already open", w.PanelTitle.Text);
        Assert.Null(fake.Started);
        w.Close();
    }

    [AvaloniaFact]
    public async Task On_a_Mac_a_blocked_start_says_how_to_get_past_macOS()
    {
        using var g = new FakeGame(mac: true);
        using var fake = new StandIns(_ => () => false) { SteamRunning = true }; // closes at once, as when macOS blocks it

        var w = new MainWindow(Array.Empty<string>(), g.Root, mac: true) { Width = 760, Height = 900 };
        w.Show();
        await Settle(w, () => w.PlayButton.IsEnabled);
        Assert.True(w.MacBox.IsVisible);
        Assert.False(w.MacBox.IsChecked == true);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-mac.png"));

        Click(w.PlayButton);
        await Settle(w, () => w.PanelTitle.Text == "ROUNDS didn't start with its mods");
        Assert.Equal("ROUNDS didn't start with its mods", w.PanelTitle.Text);
        Assert.Equal("/bin/sh", fake.Started!.FileName);
        Assert.True(w.PrimaryButton.IsVisible);
        Assert.Equal("Open Privacy & Security", w.PrimaryButton.Content);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-mac-blocked.png"));

        // With the box ticked the download mark was already taken off, so macOS's settings won't help.
        w.MacBox.IsChecked = true;
        fake.Started = null;
        Click(w.PlayButton);
        await Settle(w, () => fake.Started != null && !w.Busy.IsVisible);
        Assert.Equal("ROUNDS didn't start with its mods", w.PanelTitle.Text);
        Assert.False(w.PrimaryButton.IsVisible);
        w.Close();
    }

    /// <summary>Needs a real Mac, for the download mark: the build's Mac runs it.</summary>
    [AvaloniaFact]
    public async Task On_a_Mac_Play_offers_to_take_the_download_mark_off()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var g = new FakeGame(mac: true);
        using var fake = new StandIns(_ => () => false) { SteamRunning = true };
        var dylib = Path.Combine(g.Root, "libdoorstop.dylib");
        MacDownloadMark.Put(dylib);

        var w = new MainWindow(Array.Empty<string>(), g.Root, mac: true) { Width = 760, Height = 900 };
        w.Show();
        await Settle(w, () => w.PlayButton.IsEnabled);
        Click(w.PlayButton);
        await Settle(w, () => w.PanelTitle.Text == "macOS would block the mods");
        Assert.Equal("macOS would block the mods", w.PanelTitle.Text);
        Assert.Null(fake.Started);
        Assert.True(MacDownloadMark.Has(dylib));

        Click(w.PrimaryButton); // "Let it through and play"
        await Settle(w, () => fake.Started != null && !w.Busy.IsVisible);
        Assert.True(w.MacBox.IsChecked);
        Assert.False(MacDownloadMark.Has(dylib));
        Assert.NotNull(fake.Started);
        w.Close();
    }

    // A Mac lets people move or replace an app while it is open; the app then can't load its parts any more.
    [AvaloniaFact]
    public async Task Asks_to_be_opened_again_after_being_moved_while_open()
    {
        using var g = new FakeGame();
        using var fake = new StandIns(_ => () => true) { SteamRunning = true };
        var changed = ProgramFile.Changed;
        ProgramFile.Changed = () => true;
        try
        {
            var w = new MainWindow(Array.Empty<string>(), g.Root, mac: true) { Width = 760, Height = 900 };
            w.Show();
            await Settle(w, () => w.PlayButton.IsEnabled);
            Click(w.PlayButton);
            await Settle(w, () => w.PanelTitle.Text == "Open ROUNDS Mod Loader again");
            Assert.Equal("Open ROUNDS Mod Loader again", w.PanelTitle.Text);
            Assert.Null(fake.Started);
            w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-open-again.png"));
            w.Close();
        }
        finally
        {
            ProgramFile.Changed = changed;
        }
    }
}
