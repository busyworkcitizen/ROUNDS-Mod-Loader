using System.IO.Compression;
using System.Text.Json;

namespace RoundsModLoader.Core;

/// <summary>Makes a zip of mods to send to someone, who drops it onto ROUNDS Mod Loader.</summary>
public static class Exporter
{
    /// <param name="complete">The zip holds every mod of this game: on the other side, mods that aren't
    /// in it are offered to be taken out, so both games have the same mods.</param>
    public static void Export(GameInstall game, IReadOnlyList<InstalledMod> mods, string zipPath, bool complete)
    {
        var temp = zipPath + ".part";
        FileUtil.DeleteIfExists(temp);
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var configs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var m in mods)
                {
                    var top = m.Disabled ? "plugins-disabled" : "plugins";
                    if (m.IsFolder)
                    {
                        foreach (var file in FileUtil.ModFiles(m.Path))
                            zip.CreateEntryFromFile(file, $"{top}/{m.FolderName}/{Path.GetRelativePath(m.Path, file).Replace('\\', '/')}", CompressionLevel.Optimal);
                    }
                    else
                    {
                        zip.CreateEntryFromFile(m.Path, $"{top}/{m.FolderName}/{Path.GetFileName(m.Path)}", CompressionLevel.Optimal);
                    }
                    // BepInEx names a plugin's settings file after its GUID.
                    foreach (var p in m.Plugins)
                    {
                        var cfg = Path.Combine(game.Config, p.Guid + ".cfg");
                        if (File.Exists(cfg) && configs.Add(p.Guid))
                            zip.CreateEntryFromFile(cfg, $"config/{p.Guid}.cfg", CompressionLevel.Optimal);
                    }
                }

                var manifest = new
                {
                    format = 1,
                    complete,
                    made = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    mods = mods.Select(m => new { folder = m.FolderName, name = m.DisplayName, version = m.Version, switchedOff = m.Disabled }),
                };
                Write(zip, Importer.ManifestName, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
                Write(zip, "READ ME.txt",
                    "These are mods for ROUNDS.\n\n" +
                    "To put them in your game: open ROUNDS Mod Loader and drop this zip onto its window.\n" +
                    "(No need to unzip it.)\n\n" +
                    "Mods in here:\n" + string.Join("\n", mods.Select(m => $"  {m.DisplayName}{(m.Version.Length > 0 ? " " + m.Version : "")}{(m.Disabled ? " (switched off)" : "")}")) + "\n");
            }
            File.Move(temp, zipPath, overwrite: true);
        }
        catch
        {
            FileUtil.DeleteIfExists(temp);
            throw;
        }
    }

    static void Write(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open());
        w.Write(text.Replace("\n", Environment.NewLine));
    }
}
