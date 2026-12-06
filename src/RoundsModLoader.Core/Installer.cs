using System.Diagnostics;

namespace RoundsModLoader.Core;

public sealed record InstallResult(bool Ok, IReadOnlyList<string> Lines, string? BackupFolder);

/// <summary>Changes the game's mod folders. Everything taken out is moved (never deleted) into
/// BepInEx/mod-loader-backups/&lt;date time&gt;; if any step fails, every step before it is undone.</summary>
public static class Installer
{
    /// <summary>A mod folder being copied in gets this suffix until it is complete.</summary>
    public const string TempSuffix = ".mod-loader-adding";

    // Whether ROUNDS counts as running (the app's Play button asks too; the tests swap it), and for the
    // tests a failure after this many steps.
    public static Func<bool> IsGameRunning = GameProcess.IsRunning;
    internal static int? FailAfterSteps;

    public const string GameRunningMessage = "ROUNDS is open. Quit it first, then try again: the game uses its mod files while it runs.";

    public static InstallResult Apply(InstallPlan plan)
    {
        var game = plan.Game;
        if (IsGameRunning()) return Failed(GameRunningMessage);

        var backup = NewBackupFolder(game);
        var undo = new Stack<Action>();
        var lines = new List<string>();
        var added = new List<string>();
        var steps = 0;
        void Step()
        {
            if (FailAfterSteps is int n && ++steps > n) throw new IOException("a test failure");
        }

        try
        {
            Directory.CreateDirectory(game.Plugins);
            foreach (var c in plan.ToApply)
            {
                foreach (var old in c.Replaces)
                {
                    if (!FileUtil.Exists(old)) continue; // already moved with its folder
                    MoveToBackup(game, old, backup, undo);
                    Step();
                }
                if (FileUtil.Exists(c.TargetDir)) MoveToBackup(game, c.TargetDir, backup, undo);

                // Copied next to its place first, checked, then moved into place in one step.
                var temp = c.TargetDir + TempSuffix;
                FileUtil.DeleteIfExists(temp);
                Directory.CreateDirectory(Path.GetDirectoryName(c.TargetDir)!);
                undo.Push(() => FileUtil.DeleteIfExists(temp));
                FileUtil.CopyDir(c.Mod.StagedDir, temp);
                if (!FileUtil.SameTree(c.Mod.StagedDir, temp)) throw new IOException($"the files of {c.Mod.DisplayName} didn't copy correctly");
                Step();
                Directory.Move(temp, c.TargetDir);
                var target = c.TargetDir;
                undo.Push(() => FileUtil.DeleteIfExists(target));
                added.Add(target);
                Step();

                var off = c.TargetDisabled ? " (switched off, as before)" : "";
                var kind = c.Kind == ChangeKind.Risky ? c.Intended : c.Kind;
                if (kind == ChangeKind.Add)
                    lines.Add($"Added {c.Mod.DisplayName}{Version(c.Mod.Version)}{(c.TargetDisabled ? " (switched off)" : "")}");
                else if (c.Old != null && c.Old.Version != c.Mod.Version && c.Old.Version.Length > 0 && c.Mod.Version.Length > 0)
                    lines.Add($"Updated {c.Mod.DisplayName} from {c.Old.Version} to {c.Mod.Version}{off}");
                else
                    lines.Add($"Updated {c.Mod.DisplayName}{off}");
            }

            if (plan.RemoveExtras)
            {
                foreach (var e in plan.Extras)
                {
                    if (!FileUtil.Exists(e.Path)) continue;
                    MoveToBackup(game, e.Path, backup, undo);
                    lines.Add($"Took out {e.DisplayName}");
                    Step();
                }
            }

            var configs = 0;
            foreach (var cfg in plan.ConfigsToAdd)
            {
                var dest = Path.Combine(game.Config, cfg.RelativePath);
                if (File.Exists(dest)) continue; // the player's own settings stay
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(cfg.StagedFile, dest);
                undo.Push(() => File.Delete(dest));
                configs++;
                Step();
            }
            if (configs > 0) lines.Add($"Added {configs} mod settings file{(configs == 1 ? "" : "s")} the game didn't have yet");
        }
        catch (Exception ex)
        {
            var allBack = Undo(undo);
            RemoveIfEmpty(backup);
            return Failed(
                $"Something went wrong: {ex.Message}.",
                allBack ? "Everything was put back as it was, so nothing has changed." : $"Not everything could be put back. What was taken out is in {backup}.");
        }

        foreach (var dir in added) ClearQuarantine(dir);
        var hasBackup = RemoveIfEmpty(backup) == false;
        WriteHistory(game, lines);
        return new InstallResult(true, lines, hasBackup ? backup : null);
    }

    /// <summary>Takes mods out of the game (into the backup folder).</summary>
    public static InstallResult Remove(GameInstall game, IReadOnlyList<InstalledMod> mods)
    {
        if (IsGameRunning()) return Failed(GameRunningMessage);
        var backup = NewBackupFolder(game);
        var undo = new Stack<Action>();
        var lines = new List<string>();
        try
        {
            foreach (var m in mods)
            {
                if (!FileUtil.Exists(m.Path)) continue;
                MoveToBackup(game, m.Path, backup, undo);
                lines.Add($"Took out {m.DisplayName}");
            }
        }
        catch (Exception ex)
        {
            var allBack = Undo(undo);
            RemoveIfEmpty(backup);
            return Failed($"Something went wrong: {ex.Message}.",
                allBack ? "Everything was put back as it was, so nothing has changed." : $"Not everything could be put back. What was taken out is in {backup}.");
        }
        var hasBackup = RemoveIfEmpty(backup) == false;
        WriteHistory(game, lines);
        return new InstallResult(true, lines, hasBackup ? backup : null);
    }

    static string Version(string v) => v.Length > 0 ? $" {v}" : "";

    static InstallResult Failed(params string[] lines) => new(false, lines, null);

    static string NewBackupFolder(GameInstall game)
    {
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss");
        var path = Path.Combine(game.Backups, stamp);
        for (var i = 2; FileUtil.Exists(path); i++) path = Path.Combine(game.Backups, $"{stamp} ({i})");
        return path;
    }

    static void MoveToBackup(GameInstall game, string path, string backup, Stack<Action> undo)
    {
        var rel = Path.GetRelativePath(game.BepInEx, path);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) rel = Path.GetFileName(path);
        var dest = Path.Combine(backup, rel);
        for (var i = 2; FileUtil.Exists(dest); i++) dest = Path.Combine(backup, $"{rel} ({i})");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        FileUtil.Move(path, dest);
        undo.Push(() => FileUtil.Move(dest, path));
    }

    static bool Undo(Stack<Action> undo)
    {
        var ok = true;
        while (undo.Count > 0)
        {
            try { undo.Pop()(); }
            catch (Exception) { ok = false; }
        }
        return ok;
    }

    /// <returns>True when the folder was empty (or didn't exist) and is gone now.</returns>
    static bool RemoveIfEmpty(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return true;
            if (Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any()) return false;
            Directory.Delete(dir, recursive: true);
            var parent = Path.GetDirectoryName(dir);
            if (parent != null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent);
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>One line per change in BepInEx/mod-loader-backups/history.txt, to see later what happened.</summary>
    static void WriteHistory(GameInstall game, List<string> lines)
    {
        if (lines.Count == 0) return;
        try
        {
            Directory.CreateDirectory(game.Backups);
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            File.AppendAllLines(Path.Combine(game.Backups, "history.txt"), lines.Select(l => $"{stamp}  {l}"));
        }
        catch (Exception) { }
    }

    /// <summary>On a Mac, files from a downloaded zip are marked as from the internet. Mod DLLs don't need
    /// that mark, so it is taken off (as the ROUNDS installers do).</summary>
    static void ClearQuarantine(string dir)
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("xattr", new[] { "-dr", "com.apple.quarantine", dir })
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            });
            p?.WaitForExit(10000);
        }
        catch (Exception) { }
    }
}
