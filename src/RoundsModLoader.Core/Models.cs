namespace RoundsModLoader.Core;

/// <summary>A [BepInDependency] of a plugin. Hard ones must be in the game or the plugin isn't loaded.</summary>
public sealed record Dependency(string Guid, bool Hard);

/// <summary>A BepInEx plugin: a class with [BepInPlugin(guid, name, version)] in a mod's DLL.</summary>
public sealed record PluginInfo(string Guid, string Name, string Version, string DllPath, IReadOnlyList<Dependency> Dependencies);

/// <summary>A mod in the game: a folder in BepInEx/plugins (or plugins-disabled), or a DLL lying loose there.</summary>
public sealed class InstalledMod
{
    public required string Path { get; init; }
    public required bool IsFolder { get; init; }
    /// <summary>In plugins-disabled: switched off (a mod manager moved it there), so BepInEx doesn't load it.</summary>
    public required bool Disabled { get; init; }
    public required IReadOnlyList<PluginInfo> Plugins { get; init; }

    public string FolderName => IsFolder ? System.IO.Path.GetFileName(Path) : System.IO.Path.GetFileNameWithoutExtension(Path);
    public string DisplayName => Plugins.Count > 0 ? Plugins[0].Name : FolderName;
    public string Version => Plugins.Count > 0 ? Plugins[0].Version : "";
}

/// <summary>A mod that was dropped in, unpacked into a staging folder and not yet in the game.</summary>
public sealed class IncomingMod
{
    /// <summary>The folder it goes into: BepInEx/plugins/&lt;FolderName&gt;.</summary>
    public required string FolderName { get; init; }
    /// <summary>The files, exactly as they will be in the game.</summary>
    public required string StagedDir { get; init; }
    /// <summary>What was dropped (a file or folder name), to say where the mod came from.</summary>
    public required string Source { get; init; }
    /// <summary>It came from a plugins-disabled folder, so a new install keeps it switched off.</summary>
    public bool Disabled { get; init; }
    public IReadOnlyList<PluginInfo> Plugins { get; internal set; } = Array.Empty<PluginInfo>();

    public string DisplayName => Plugins.Count > 0 ? Plugins[0].Name : FolderName;
    public string Version => Plugins.Count > 0 ? Plugins[0].Version : "";
}

/// <summary>A mod settings file (BepInEx/config/...) that came with a drop.</summary>
public sealed record StagedConfig(string RelativePath, string StagedFile);
