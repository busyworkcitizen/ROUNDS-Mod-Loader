namespace RoundsModLoader.Core;

public static class InstalledMods
{
    /// <summary>Every mod in BepInEx/plugins and BepInEx/plugins-disabled.</summary>
    public static List<InstalledMod> Scan(GameInstall game)
    {
        using var resolver = Resolvers.For(game, Array.Empty<string>(), includePlugins: false);
        var list = new List<InstalledMod>();
        foreach (var (dir, disabled) in new[] { (game.Plugins, false), (game.PluginsDisabled, true) })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var sub in Directory.GetDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (FileUtil.IsJunk(name) || name.EndsWith(Installer.TempSuffix, StringComparison.Ordinal)) continue;
                if (!FileUtil.ModFiles(sub).Any()) continue; // an empty folder is no mod (and a zip can't carry it)
                list.Add(new InstalledMod { Path = sub, IsFolder = true, Disabled = disabled, Plugins = ModReader.ReadAll(sub, resolver) });
            }
            foreach (var file in Directory.GetFiles(dir, "*.dll"))
            {
                if (FileUtil.IsJunk(Path.GetFileName(file))) continue;
                list.Add(new InstalledMod { Path = file, IsFolder = false, Disabled = disabled, Plugins = ModReader.ReadPlugins(file, resolver) });
            }
        }
        return list
            .OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.FolderName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
