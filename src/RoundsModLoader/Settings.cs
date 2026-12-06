using System.Text.Json;

namespace RoundsModLoader;

/// <summary>What the app remembers between starts: the game folder that was picked, and on a Mac whether
/// Play takes macOS's download mark off the game's files.</summary>
sealed class Settings
{
    public string? GamePath { get; set; }
    public bool ClearMacDownloadMark { get; set; }

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ROUNDS Mod Loader", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception) { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }
    }
}
