namespace RoundsModLoader.Core;

public enum LaunchOutcome
{
    /// <summary>BepInEx loaded every mod.</summary>
    Loaded,
    /// <summary>BepInEx finished, but some mods didn't load (see <see cref="LaunchWatch.Failures"/>).</summary>
    LoadedWithProblems,
    /// <summary>The game closed before BepInEx had finished.</summary>
    ClosedEarly,
    /// <summary>The game runs, but BepInEx never started: no mods.</summary>
    NoModLoader,
    /// <summary>BepInEx started, but hadn't finished after <see cref="LaunchWatch.GiveUpAfter"/>.</summary>
    TooSlow,
}

/// <summary>Follows BepInEx's log (BepInEx/LogOutput.log) after the game was started, to tell whether
/// its mods loaded. BepInEx writes that file anew at every start.</summary>
public sealed class LaunchWatch
{
    /// <summary>BepInEx writes its first lines within seconds of the start. With nothing after this long,
    /// the game runs without it.</summary>
    public static readonly TimeSpan NoModLoaderAfter = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(5);

    readonly string _log;
    readonly DateTime _startedUtc;

    public LaunchWatch(string logPath, DateTime startedUtc)
    {
        _log = logPath;
        _startedUtc = startedUtc;
    }

    /// <summary>Whether BepInEx has written its log since the start.</summary>
    public bool Started { get; private set; }

    /// <summary>How many plugins BepInEx has loaded so far ("Loading [Name 1.0.0]" lines).</summary>
    public int Loaded { get; private set; }

    /// <summary>BepInEx's lines about plugins it couldn't load.</summary>
    public IReadOnlyList<string> Failures { get; private set; } = Array.Empty<string>();

    /// <summary>Reads the log again. Null while the game is still starting.</summary>
    public LaunchOutcome? Check(bool gameRunning, TimeSpan sinceStart)
    {
        var text = ReadFreshLog();
        Started = text != null;
        if (text != null)
        {
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            Loaded = lines.Count(l => l.Contains("] Loading [", StringComparison.Ordinal));
            Failures = lines
                .Where(l => l.Contains("Could not load [", StringComparison.Ordinal) || l.Contains("Error loading [", StringComparison.Ordinal))
                .Select(WithoutPrefix)
                .Distinct()
                .ToList();
            if (lines.Any(l => l.Contains("Chainloader startup complete", StringComparison.Ordinal)))
                return Failures.Count > 0 ? LaunchOutcome.LoadedWithProblems : LaunchOutcome.Loaded;
        }
        if (!gameRunning) return LaunchOutcome.ClosedEarly;
        if (text == null && sinceStart >= NoModLoaderAfter) return LaunchOutcome.NoModLoader;
        if (sinceStart >= GiveUpAfter) return LaunchOutcome.TooSlow;
        return null;
    }

    /// <summary>The log, if BepInEx has written it since the start; null otherwise.</summary>
    string? ReadFreshLog()
    {
        try
        {
            var info = new FileInfo(_log);
            // A second of slack for file systems that keep times coarsely; the game wasn't running before.
            if (!info.Exists || info.LastWriteTimeUtc < _startedUtc.AddSeconds(-1)) return null;
            // The game keeps the file open for writing while it runs.
            using var stream = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>"[Error  :   BepInEx] Could not load [X]…" without the "[Error  :   BepInEx] ".</summary>
    static string WithoutPrefix(string line)
    {
        var t = line.Trim();
        if (t.StartsWith('['))
        {
            var end = t.IndexOf("] ", StringComparison.Ordinal);
            if (end > 0) t = t[(end + 2)..];
        }
        return t.Length > 200 ? t[..200] + "…" : t;
    }
}
