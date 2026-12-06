namespace RoundsModLoader;

/// <summary>The app's own program file, as it was when the app started. The packed app reads its parts from
/// that file while it runs, as it needs them. A Mac lets people move an app, or replace it with a newer
/// version, while it is open; after that every part the app hasn't used yet fails to load ("Could not load
/// file or assembly 'System.IO.Compression' … The system cannot find the file specified"), and dropping a zip
/// is often the first thing that needs one. So the app checks this before each action and asks to be opened
/// again instead.</summary>
static class ProgramFile
{
    static readonly string? StartPath = Environment.ProcessPath;
    static readonly (long Length, DateTime Written)? AtStart = Read();

    /// <summary>Notes the program file now (at start, before anyone can move it).</summary>
    public static void Remember() => Changed();

    /// <summary>True when the program file is gone from where the app started, or is another file now.
    /// The tests swap it.</summary>
    public static Func<bool> Changed { get; set; } = () => AtStart is { } start && (Read() is not { } now || now != start);

    static (long Length, DateTime Written)? Read()
    {
        try
        {
            if (StartPath == null) return null;
            var file = new FileInfo(StartPath);
            return file.Exists ? (file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
