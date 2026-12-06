using RoundsModLoader.Core;
using Xunit;

namespace RoundsModLoader.Tests;

public class GameInstallTests
{
    [Fact]
    public void The_folders_people_pick_lead_to_the_game()
    {
        using var g = new FakeGame();
        foreach (var picked in new[] { g.Root, Path.Combine(g.Root, "BepInEx"), g.Plugins, Path.Combine(g.Root, "BepInEx", "config") + Path.DirectorySeparatorChar })
        {
            var game = GameInstall.TryOpen(picked, out var problem);
            Assert.True(game != null, problem);
            Assert.Equal(g.Game.Root, game!.Root);
        }
    }

    [Fact]
    public void A_mac_game_finds_its_code_inside_the_app()
    {
        using var g = new FakeGame(mac: true);
        Assert.NotNull(g.Game.Managed);
        Assert.EndsWith(Path.Combine("ROUNDS.app", "Contents", "Resources", "Data", "Managed"), g.Game.Managed);
        Assert.Equal(g.Game.Root, GameInstall.TryOpen(Path.Combine(g.Root, "ROUNDS.app"), out _)!.Root);
    }

    [Fact]
    public void A_folder_without_the_game_or_the_loader_is_refused()
    {
        using var g = new FakeGame();
        Assert.Null(GameInstall.TryOpen(g.Drops, out var noGame));
        Assert.Contains("no ROUNDS", noGame);

        Directory.Delete(Path.Combine(g.Root, "BepInEx"), recursive: true);
        Assert.Null(GameInstall.TryOpen(g.Root, out var noLoader));
        Assert.Contains("no mod loader", noLoader);

        Assert.Null(GameInstall.TryOpen(Path.Combine(g.Dir, "missing"), out var missing));
        Assert.Contains("doesn't exist", missing);
    }
}
