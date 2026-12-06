using System.Diagnostics;

namespace RoundsModLoader.Core;

/// <summary>How to start a game folder with its mods: the program, its arguments and the folder to run it in.</summary>
public sealed record LaunchCommand(string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory);

/// <summary>Starts a modded ROUNDS the way BepInEx needs it: on Windows the game's own ROUNDS.exe (BepInEx
/// comes in through winhttp.dll next to it), on a Mac BepInEx's run_bepinex.sh, which starts ROUNDS.app with
/// the mod loader (libdoorstop.dylib) put in. Steam's own Play button starts neither, so the copy it starts
/// has no mods.</summary>
public static class GameLauncher
{
    /// <summary>ROUNDS on Steam. A game started outside Steam reads it from steam_appid.txt; without that
    /// file it asks Steam to start it instead, and Steam starts it without the mod loader.</summary>
    public const string SteamAppId = "1557740";

    /// <summary>The files through which BepInEx comes into the game on Windows (Unity Doorstop's names).</summary>
    static readonly string[] WindowsDoorstops = { "winhttp.dll", "version.dll", "winmm.dll" };

    // Swapped by the tests, so that nothing real is started.
    public static Func<bool> IsSteamRunning { get; set; } = SteamIsRunning;
    public static Func<bool> StartSteam { get; set; } = TryStartSteam;
    public static Func<LaunchCommand, Func<bool>> Start { get; set; } = StartProcess;
    public static TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    public static string LogPath(GameInstall game) => Path.Combine(game.BepInEx, "LogOutput.log");

    public static LaunchCommand? CommandFor(GameInstall game, out string problem) =>
        CommandFor(game, OperatingSystem.IsMacOS(), out problem);

    public static LaunchCommand? CommandFor(GameInstall game, bool mac, out string problem)
    {
        problem = "";
        if (mac)
        {
            if (!new[] { "ROUNDS.app", "Rounds.app" }.Any(a => Directory.Exists(Path.Combine(game.Root, a))))
            {
                problem = "There's no ROUNDS.app in this folder, so there's nothing to start on a Mac.";
                return null;
            }
            var script = Path.Combine(game.Root, "run_bepinex.sh");
            if (!File.Exists(script))
            {
                problem = "This ROUNDS has no run_bepinex.sh, the file that starts it with its mods. BepInEx for Mac puts it next to ROUNDS.app.";
                return null;
            }
            if (!File.Exists(Path.Combine(game.Root, "libdoorstop.dylib")))
            {
                problem = "This ROUNDS has no libdoorstop.dylib, the file that brings the mods into the game. BepInEx for Mac puts it next to ROUNDS.app.";
                return null;
            }
            // Through /bin/sh, so the script needn't be marked as a program (unzipping can lose that).
            // -ApplePersistenceIgnoreState: don't ask about reopening windows after a crash.
            return new LaunchCommand("/bin/sh", new[] { script, "-ApplePersistenceIgnoreState", "YES" }, game.Root);
        }

        var exe = new[] { "ROUNDS.exe", "Rounds.exe" }.Select(e => Path.Combine(game.Root, e)).FirstOrDefault(File.Exists);
        if (exe == null)
        {
            problem = "There's no ROUNDS.exe in this folder, so there's nothing to start on Windows.";
            return null;
        }
        if (!WindowsDoorstops.Any(d => File.Exists(Path.Combine(game.Root, d))))
        {
            problem = "This ROUNDS has no winhttp.dll, the file that brings the mods into the game, so it would start without them. BepInEx for Windows puts it next to ROUNDS.exe.";
            return null;
        }
        return new LaunchCommand(exe, Array.Empty<string>(), game.Root);
    }

    /// <summary>Writes steam_appid.txt when the game folder has none (see <see cref="SteamAppId"/>).
    /// Returns whether it wrote one.</summary>
    public static bool EnsureSteamAppId(GameInstall game)
    {
        var path = Path.Combine(game.Root, "steam_appid.txt");
        if (File.Exists(path)) return false;
        File.WriteAllText(path, SteamAppId);
        return true;
    }

    static bool SteamIsRunning()
    {
        var name = OperatingSystem.IsMacOS() ? "steam_osx" : "steam";
        var running = false;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (!running && p.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase)) running = true;
            }
            catch (Exception) { }
            finally { p.Dispose(); }
        }
        return running;
    }

    /// <summary>Asks the system to start Steam. False when that didn't work (Steam isn't installed, say).</summary>
    static bool TryStartSteam()
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                using var open = Process.Start("/usr/bin/open", new[] { "-a", "Steam" });
                return open.WaitForExit(15000) && open.ExitCode == 0;
            }
            using var p = Process.Start(new ProcessStartInfo("steam://open/main") { UseShellExecute = true });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Starts the game and returns how to tell whether it is still running.</summary>
    public static Func<bool> StartProcess(LaunchCommand command)
    {
        var info = new ProcessStartInfo(command.FileName)
        {
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
        };
        foreach (var a in command.Arguments) info.ArgumentList.Add(a);
        var process = Process.Start(info) ?? throw new InvalidOperationException($"{command.FileName} didn't start.");
        return () =>
        {
            try { return !process.HasExited; }
            catch (Exception) { return false; }
        };
    }
}
