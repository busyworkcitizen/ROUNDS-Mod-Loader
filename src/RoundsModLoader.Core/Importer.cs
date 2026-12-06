using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RoundsModLoader.Core;

/// <summary>What was dropped, unpacked into a temporary folder: the mods in it, the mod settings that
/// came with them, and notes about anything that wasn't a mod. Dispose deletes the temporary folder.</summary>
public sealed class Staging : IDisposable
{
    public string Root { get; }
    public List<IncomingMod> Mods { get; } = new();
    public List<StagedConfig> Configs { get; } = new();
    public List<string> Notes { get; } = new();
    /// <summary>The drop was a whole set of mods (a "zip of all mods" made by this app), so mods that
    /// aren't in it are offered to be taken out, to match exactly.</summary>
    public bool CompleteSet { get; internal set; }
    /// <summary>The drop is a zip made by this app: its mods come from a game where they are in use.</summary>
    public bool FromThisApp { get; internal set; }

    int _counter;

    internal Staging()
    {
        Root = Path.Combine(Path.GetTempPath(), "ROUNDS Mod Loader", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    internal string NewDir(string kind) => Directory.CreateDirectory(Path.Combine(Root, kind, (++_counter).ToString())).FullName;

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (Exception) { }
    }
}

/// <summary>Turns dropped files into mods: a .dll, a .zip (a Thunderstore download, a zip made by this app,
/// any zip of mod folders), a mod folder, a plugins folder, or a whole BepInEx folder.</summary>
public static class Importer
{
    /// <summary>The name of the file this app puts into the zips it makes.</summary>
    public const string ManifestName = "rounds-mod-loader.json";

    // Thunderstore's own files in a package, which aren't part of the mod.
    static readonly HashSet<string> ThunderstoreMeta = new(StringComparer.OrdinalIgnoreCase)
        { "manifest.json", "icon.png", "README.md", "CHANGELOG.md", "LICENSE", "LICENSE.md", "LICENSE.txt" };

    const long MaxUnzippedBytes = 4L << 30;

    public static Staging Stage(IEnumerable<string> paths)
    {
        var s = new Staging();
        try
        {
            foreach (var path in paths) StageOne(s, path, depth: 0);

            // The same mod folder twice: the last one dropped is used.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = s.Mods.Count - 1; i >= 0; i--)
            {
                if (seen.Add(s.Mods[i].FolderName)) continue;
                s.Notes.Add($"{s.Mods[i].FolderName} was in what you dropped more than once; the last one is used.");
                s.Mods.RemoveAt(i);
            }
        }
        catch
        {
            s.Dispose();
            throw;
        }
        return s;
    }

    static void StageOne(Staging s, string path, int depth)
    {
        var trimmed = path.TrimEnd('/', '\\');
        var name = Path.GetFileName(trimmed);
        if (Directory.Exists(trimmed))
        {
            FromTree(s, trimmed, name, name, depth);
            return;
        }
        if (!File.Exists(trimmed))
        {
            s.Notes.Add($"{name}: couldn't find it.");
            return;
        }
        var ext = Path.GetExtension(trimmed).ToLowerInvariant();
        if (ext == ".dll")
        {
            var dir = Path.Combine(s.NewDir("mods"), FileUtil.SafeName(Path.GetFileNameWithoutExtension(trimmed)));
            Directory.CreateDirectory(dir);
            File.Copy(trimmed, Path.Combine(dir, name));
            s.Mods.Add(new IncomingMod { FolderName = Path.GetFileName(dir), StagedDir = dir, Source = name });
            return;
        }
        if (ext == ".zip")
        {
            var dir = Unzip(s, trimmed, name);
            if (dir != null) FromZipRoot(s, dir, name, Path.GetFileNameWithoutExtension(trimmed), depth);
            return;
        }
        s.Notes.Add($"{name}: not a mod file. Drop a .zip, a .dll or a mod folder.");
    }

    static string? Unzip(Staging s, string zipPath, string source)
    {
        var dest = s.NewDir("raw");
        var destFull = FileUtil.Normalize(dest) + Path.DirectorySeparatorChar;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Sum(e => e.Length) > MaxUnzippedBytes)
            {
                s.Notes.Add($"{source}: too big to be mods.");
                return null;
            }
            var unsafeEntries = false;
            foreach (var entry in zip.Entries)
            {
                var rel = entry.FullName.Replace('\\', '/');
                if (rel.EndsWith('/') || entry.Name.Length == 0) continue;
                if (rel.Split('/').Any(FileUtil.IsJunk)) continue;
                var full = Path.GetFullPath(Path.Combine(dest, rel));
                if (!full.StartsWith(destFull, StringComparison.Ordinal))
                {
                    unsafeEntries = true; // a path that would leave the folder: never unpacked
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                entry.ExtractToFile(full, overwrite: true);
            }
            if (unsafeEntries) s.Notes.Add($"{source}: some files in it pointed outside the zip and were left out.");
            return dest;
        }
        catch (InvalidDataException)
        {
            s.Notes.Add($"{source}: couldn't open it as a zip file.");
            return null;
        }
    }

    static void FromZipRoot(Staging s, string dir, string source, string zipBaseName, int depth)
    {
        // A zip with one folder in it and nothing else (a zipped mod folder, or a zipped set): look inside.
        var top = Directory.GetFileSystemEntries(dir).Where(e => !FileUtil.IsJunk(Path.GetFileName(e))).ToList();
        if (top.Count == 1 && Directory.Exists(top[0]) && !IsModSetName(Path.GetFileName(top[0])) && !FileUtil.HasDllDirectly(top[0]))
        {
            FromTree(s, top[0], source, Path.GetFileName(top[0]), depth);
            return;
        }
        FromTree(s, dir, source, zipBaseName, depth);
    }

    static bool IsModSetName(string name) =>
        name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) || name.Equals("plugins", StringComparison.OrdinalIgnoreCase)
        || name.Equals("plugins-disabled", StringComparison.OrdinalIgnoreCase) || name.Equals("config", StringComparison.OrdinalIgnoreCase);

    /// <summary>A Thunderstore package (manifest.json at the top). It goes into plugins/Author-Name, the way
    /// mod managers install it.</summary>
    static bool TryThunderstore(Staging s, string dir, string source, string baseName)
    {
        var manifest = Path.Combine(dir, "manifest.json");
        if (!File.Exists(manifest)) return false;
        string? name;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifest), new JsonDocumentOptions { AllowTrailingCommas = true });
            if (!doc.RootElement.TryGetProperty("name", out var n) || !doc.RootElement.TryGetProperty("version_number", out _)) return false;
            name = n.GetString();
        }
        catch (Exception) { return false; }
        if (string.IsNullOrWhiteSpace(name)) return false;

        if (name.Contains("BepInExPack", StringComparison.OrdinalIgnoreCase) || name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase))
        {
            s.Notes.Add($"{source}: that's the BepInEx mod loader itself, not a mod. Your game already has a mod loader.");
            return true;
        }

        // Thunderstore names downloads Author-Name-1.2.3.zip.
        var m = Regex.Match(baseName, @"^(?<id>.+)-\d+\.\d+\.\d+$");
        var folder = m.Success ? m.Groups["id"].Value : baseName.EndsWith(name, StringComparison.OrdinalIgnoreCase) ? baseName : name;

        var content = new[] { Path.Combine(dir, "BepInEx", "plugins"), Path.Combine(dir, "plugins") }.FirstOrDefault(Directory.Exists) ?? dir;
        foreach (var cfg in new[] { Path.Combine(dir, "BepInEx", "config"), Path.Combine(dir, "config") })
            AddConfigs(s, cfg);
        if (!FileUtil.HasDll(content))
        {
            s.Notes.Add($"{source}: has no mod files in it (it may only list other mods it needs).");
            return true;
        }
        StageFolder(s, content, FileUtil.SafeName(folder), source, disabled: false,
            skipTopLevel: content == dir ? n => ThunderstoreMeta.Contains(n) || IsModSetName(n) : null);
        return true;
    }

    static void FromTree(Staging s, string dir, string source, string nameIfOneMod, int depth)
    {
        if (depth > 4) return;
        var name = Path.GetFileName(dir);
        // A Thunderstore package: its manifest.json says so.
        if (TryThunderstore(s, dir, source, nameIfOneMod)) return;

        // A game folder, or its BepInEx folder.
        var bep = name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) ? dir : Path.Combine(dir, "BepInEx");
        if (Directory.Exists(Path.Combine(bep, "plugins")) || Directory.Exists(Path.Combine(bep, "plugins-disabled")))
        {
            FromModSet(s, bep, source);
            return;
        }
        // A plugins folder itself.
        if (name.Equals("plugins", StringComparison.OrdinalIgnoreCase) || name.Equals("plugins-disabled", StringComparison.OrdinalIgnoreCase))
        {
            FromPluginsFolder(s, dir, source, disabled: name.Equals("plugins-disabled", StringComparison.OrdinalIgnoreCase));
            return;
        }
        // A set: plugins (and config) at the top, as in the zips this app and the ROUNDS mod packages make.
        if (Directory.Exists(Path.Combine(dir, "plugins")) || Directory.Exists(Path.Combine(dir, "plugins-disabled")))
        {
            FromModSet(s, dir, source);
            return;
        }

        // DLLs right here: this folder is one mod.
        if (FileUtil.HasDllDirectly(dir))
        {
            StageFolder(s, dir, FileUtil.SafeName(nameIfOneMod), source, disabled: false, skipTopLevel: null);
            return;
        }

        // Otherwise the mods are one level down: folders with DLLs in them, and zips.
        var found = false;
        foreach (var sub in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal))
        {
            if (FileUtil.IsJunk(Path.GetFileName(sub)) || !FileUtil.HasDll(sub)) continue;
            FromTree(s, sub, source, Path.GetFileName(sub), depth + 1);
            found = true;
        }
        foreach (var zip in Directory.GetFiles(dir, "*.zip").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (FileUtil.IsJunk(Path.GetFileName(zip))) continue;
            StageOne(s, zip, depth + 1);
            found = true;
        }
        if (!found) s.Notes.Add($"{source}: no mod files in it.");
    }

    static void FromModSet(Staging s, string root, string source)
    {
        FromPluginsFolder(s, Path.Combine(root, "plugins"), source, disabled: false);
        FromPluginsFolder(s, Path.Combine(root, "plugins-disabled"), source, disabled: true);
        AddConfigs(s, Path.Combine(root, "config"));
        var manifest = Path.Combine(root, ManifestName);
        if (File.Exists(manifest))
        {
            s.FromThisApp = true;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.TryGetProperty("complete", out var c) && c.ValueKind == JsonValueKind.True) s.CompleteSet = true;
            }
            catch (Exception) { }
        }
    }

    static void FromPluginsFolder(Staging s, string plugins, string source, bool disabled)
    {
        if (!Directory.Exists(plugins)) return;
        foreach (var sub in Directory.GetDirectories(plugins).OrderBy(d => d, StringComparer.Ordinal))
        {
            if (FileUtil.IsJunk(Path.GetFileName(sub)) || !FileUtil.ModFiles(sub).Any()) continue;
            StageFolder(s, sub, FileUtil.SafeName(Path.GetFileName(sub)), source, disabled, skipTopLevel: null);
        }
        foreach (var dll in Directory.GetFiles(plugins, "*.dll").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (FileUtil.IsJunk(Path.GetFileName(dll))) continue;
            var dir = Path.Combine(s.NewDir("mods"), FileUtil.SafeName(Path.GetFileNameWithoutExtension(dll)));
            Directory.CreateDirectory(dir);
            File.Copy(dll, Path.Combine(dir, Path.GetFileName(dll)));
            s.Mods.Add(new IncomingMod { FolderName = Path.GetFileName(dir), StagedDir = dir, Source = source, Disabled = disabled });
        }
    }

    static void StageFolder(Staging s, string from, string folderName, string source, bool disabled, Func<string, bool>? skipTopLevel)
    {
        var dir = Path.Combine(s.NewDir("mods"), folderName);
        FileUtil.CopyDir(from, dir, skipTopLevel);
        s.Mods.Add(new IncomingMod { FolderName = folderName, StagedDir = dir, Source = source, Disabled = disabled });
    }

    static void AddConfigs(Staging s, string configDir)
    {
        if (!Directory.Exists(configDir)) return;
        var dest = s.NewDir("config");
        foreach (var file in FileUtil.ModFiles(configDir))
        {
            var rel = Path.GetRelativePath(configDir, file);
            var to = Path.Combine(dest, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
            s.Configs.Add(new StagedConfig(rel, to));
        }
    }
}
