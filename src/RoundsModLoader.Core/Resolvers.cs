using Mono.Cecil;

namespace RoundsModLoader.Core;

/// <summary>Assembly resolvers that see what the game would see: its own code, BepInEx and the mods.</summary>
internal static class Resolvers
{
    /// <param name="first">Folders searched before the game's (the dropped mods, so their new versions win).</param>
    /// <param name="includePlugins">Also search the mods in BepInEx/plugins.</param>
    /// <param name="exclude">Mod folders not to search (those about to be taken out).</param>
    public static DefaultAssemblyResolver For(GameInstall game, IEnumerable<string> first, bool includePlugins, ISet<string>? exclude = null)
    {
        var r = new DefaultAssemblyResolver();
        // Not the defaults ("." and "bin"): this app's own folder isn't part of the game.
        foreach (var d in r.GetSearchDirectories()) r.RemoveSearchDirectory(d);

        foreach (var d in first) AddTree(r, d, exclude);
        if (game.Managed != null) r.AddSearchDirectory(game.Managed);
        if (Directory.Exists(game.Core)) r.AddSearchDirectory(game.Core);
        if (includePlugins && Directory.Exists(game.Plugins)) AddTree(r, game.Plugins, exclude);
        foreach (var d in game.ExtraSearchDirectories) r.AddSearchDirectory(d);
        return r;
    }

    static void AddTree(DefaultAssemblyResolver r, string dir, ISet<string>? exclude)
    {
        if (!Directory.Exists(dir) || exclude?.Contains(FileUtil.Normalize(dir)) == true) return;
        r.AddSearchDirectory(dir);
        foreach (var sub in Directory.GetDirectories(dir))
            AddTree(r, sub, exclude);
    }
}
