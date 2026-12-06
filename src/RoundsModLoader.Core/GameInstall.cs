namespace RoundsModLoader.Core;

/// <summary>A ROUNDS game folder that has the BepInEx mod loader in it.</summary>
public sealed class GameInstall
{
    public string Root { get; }
    public string BepInEx => Path.Combine(Root, "BepInEx");
    public string Core => Path.Combine(BepInEx, "core");
    public string Plugins => Path.Combine(BepInEx, "plugins");
    public string PluginsDisabled => Path.Combine(BepInEx, "plugins-disabled");
    public string Config => Path.Combine(BepInEx, "config");
    /// <summary>Where this app keeps everything it takes out of the game.</summary>
    public string Backups => Path.Combine(BepInEx, "mod-loader-backups");

    /// <summary>The game's own code (Assembly-CSharp.dll and Unity's libraries), used to check that a mod
    /// fits this version of ROUNDS. Null when it isn't where ROUNDS keeps it.</summary>
    public string? Managed { get; }

    /// <summary>More folders to look in for assemblies. The tests use it for the .NET base library,
    /// which a real game has in its Managed folder.</summary>
    internal List<string> ExtraSearchDirectories { get; } = new();

    GameInstall(string root, string? managed)
    {
        Root = root;
        Managed = managed;
    }

    /// <summary>Opens a game folder. People pick the folder they see, so the ROUNDS app itself, the
    /// BepInEx folder or its plugins folder lead to the game folder too.</summary>
    public static GameInstall? TryOpen(string? path, out string problem)
    {
        problem = "";
        if (string.IsNullOrWhiteSpace(path))
        {
            problem = "No folder was picked.";
            return null;
        }

        string dir;
        try { dir = Path.GetFullPath(path.Trim()); }
        catch (Exception) { problem = "That isn't a folder path."; return null; }
        dir = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (dir.Length == 0 || dir.EndsWith(':')) dir += Path.DirectorySeparatorChar;

        for (var i = 0; i < 3; i++)
        {
            var name = Path.GetFileName(dir);
            var parent = Path.GetDirectoryName(dir);
            if (parent == null) break;
            var parentName = Path.GetFileName(parent);
            if (name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(Path.Combine(dir, "BepInEx"))
                || name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase)
                || name.Equals("ROUNDS_Data", StringComparison.OrdinalIgnoreCase)
                || parentName.Equals("BepInEx", StringComparison.OrdinalIgnoreCase))
                dir = parent;
            else
                break;
        }

        if (!Directory.Exists(dir))
        {
            problem = "That folder doesn't exist.";
            return null;
        }
        var hasGame = File.Exists(Path.Combine(dir, "ROUNDS.exe")) || File.Exists(Path.Combine(dir, "Rounds.exe"))
                      || Directory.Exists(Path.Combine(dir, "ROUNDS.app")) || Directory.Exists(Path.Combine(dir, "Rounds.app"));
        if (!hasGame)
        {
            problem = "There's no ROUNDS game in that folder. Pick the folder that has ROUNDS and its BepInEx folder in it.";
            return null;
        }
        if (!Directory.Exists(Path.Combine(dir, "BepInEx", "core")))
        {
            problem = "This ROUNDS has no mod loader (there's no BepInEx folder next to the game). Install BepInEx first.";
            return null;
        }

        var managed = new[]
            {
                Path.Combine(dir, "ROUNDS_Data", "Managed"),
                Path.Combine(dir, "Rounds_Data", "Managed"),
                Path.Combine(dir, "ROUNDS.app", "Contents", "Resources", "Data", "Managed"),
                Path.Combine(dir, "Rounds.app", "Contents", "Resources", "Data", "Managed"),
            }
            .FirstOrDefault(p => File.Exists(Path.Combine(p, "Assembly-CSharp.dll")));
        return new GameInstall(dir, managed);
    }

    public override string ToString() => Root;
}
