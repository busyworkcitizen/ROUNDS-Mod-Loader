using System.Diagnostics;

namespace RoundsModLoader.Core;

public static class GameProcess
{
    /// <summary>Whether ROUNDS is running (ROUNDS.exe on Windows, ROUNDS.app/Contents/MacOS/ROUNDS on a Mac).</summary>
    public static bool IsRunning()
    {
        var running = false;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (!running && p.ProcessName.Equals("ROUNDS", StringComparison.OrdinalIgnoreCase)) running = true;
            }
            catch (Exception) { }
            finally { p.Dispose(); }
        }
        return running;
    }
}
