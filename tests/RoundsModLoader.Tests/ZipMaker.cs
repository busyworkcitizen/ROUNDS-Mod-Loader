using System.IO.Compression;

namespace RoundsModLoader.Tests;

static class ZipMaker
{
    /// <summary>A zip with the given entries: a name and either a file to put in or some text.</summary>
    public static string Make(string path, params (string Entry, string? FromFile, string? Text)[] entries)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, from, text) in entries)
        {
            if (from != null)
            {
                zip.CreateEntryFromFile(from, entry);
            }
            else
            {
                using var w = new StreamWriter(zip.CreateEntry(entry).Open());
                w.Write(text ?? "");
            }
        }
        return path;
    }
}
