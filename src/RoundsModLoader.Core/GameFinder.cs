using System.Text.RegularExpressions;

namespace RoundsModLoader.Core;

/// <summary>Looks for a modded ROUNDS in the usual places.</summary>
public static class GameFinder
{
    public static GameInstall? FindFirst()
    {
        foreach (var candidate in Candidates().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var game = GameInstall.TryOpen(candidate, out _);
            if (game != null) return game;
        }
        return null;
    }

    public static IEnumerable<string> Candidates()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        // A "ROUNDS Modded" folder next to this app, or this app inside the game folder.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; dir != null && depth < 5; dir = dir.Parent, depth++)
        {
            yield return Path.Combine(dir.FullName, "ROUNDS Modded");
            yield return dir.FullName;
        }

        // Where the ROUNDS mod installers put their own copy of the game.
        if (OperatingSystem.IsMacOS())
        {
            yield return Path.Combine(home, "Applications", "ROUNDS Modded");
            yield return "/Applications/ROUNDS Modded";
        }
        else
        {
            yield return Path.Combine(home, "ROUNDS Modded");
        }

        // The Steam copy, when the mod loader was put straight into it.
        foreach (var library in SteamLibraries())
            yield return Path.Combine(library, "steamapps", "common", "ROUNDS");
    }

    static IEnumerable<string> SteamRoots()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string? fromRegistry = null;
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                fromRegistry = key?.GetValue("SteamPath") as string;
            }
            catch (Exception) { }
            if (!string.IsNullOrEmpty(fromRegistry)) yield return fromRegistry.Replace('/', '\\');
            yield return @"C:\Program Files (x86)\Steam";
            yield return @"C:\Program Files\Steam";
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return Path.Combine(home, "Library", "Application Support", "Steam");
        }
        else
        {
            yield return Path.Combine(home, ".steam", "steam");
            yield return Path.Combine(home, ".local", "share", "Steam");
        }
    }

    /// <summary>Every Steam library folder (Steam's own folder and those in libraryfolders.vdf).</summary>
    public static IEnumerable<string> SteamLibraries()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in SteamRoots())
        {
            if (!Directory.Exists(root)) continue;
            if (seen.Add(root)) yield return root;
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            string text;
            try { text = File.Exists(vdf) ? File.ReadAllText(vdf) : ""; }
            catch (Exception) { continue; }
            foreach (Match m in Regex.Matches(text, "\"path\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
            {
                var path = m.Groups[1].Value.Replace("\\\\", "\\");
                if (Directory.Exists(path) && seen.Add(path)) yield return path;
            }
        }
    }
}
