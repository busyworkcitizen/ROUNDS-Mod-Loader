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

        var w = new MainWindow(Array.Empty<string>(), g.Root) { Width = 760, Height = 860 };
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
        w.CaptureRenderedFrame()?.Save(Path.Combine(Shots, "window-no-game.png"));
        w.Close();
    }
}
