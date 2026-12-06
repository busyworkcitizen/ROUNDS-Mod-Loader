using System.Runtime.InteropServices;

namespace RoundsModLoader.Core;

/// <summary>macOS marks every file that came from a download (the "com.apple.quarantine" attribute). A game
/// folder whose files carry it can't load its mod loader: macOS says libdoorstop.dylib "can't be opened" and
/// the game closes, until "Open Anyway" is clicked in System Settings → Privacy & Security. Taking the mark
/// off this one folder's files does the same, which is what the ROUNDS mod installers do too
/// (<c>xattr -dr com.apple.quarantine</c>). Does nothing on Windows.</summary>
public static class MacDownloadMark
{
    const string Attribute = "com.apple.quarantine";
    const int NoFollow = 0x0001; // XATTR_NOFOLLOW: a link's own mark, not that of what it points to
    const string LibSystem = "/usr/lib/libSystem.B.dylib";

    [DllImport(LibSystem, SetLastError = true)]
    static extern nint getxattr(string path, string name, IntPtr value, nuint size, uint position, int options);

    [DllImport(LibSystem, SetLastError = true)]
    static extern int removexattr(string path, string name, int options);

    [DllImport(LibSystem, SetLastError = true)]
    static extern int setxattr(string path, string name, byte[] value, nuint size, uint position, int options);

    /// <summary>Whether this file or folder has the mark.</summary>
    public static bool Has(string path) =>
        OperatingSystem.IsMacOS() && getxattr(path, Attribute, IntPtr.Zero, 0, 0, NoFollow) >= 0;

    /// <summary>Whether anything in the game folder has the mark.</summary>
    public static bool IsOn(string root) => OperatingSystem.IsMacOS() && Walk(root).Any(Has);

    /// <summary>Takes the mark off everything in the game folder. Returns how many files and folders had it.</summary>
    public static int Clear(string root)
    {
        if (!OperatingSystem.IsMacOS()) return 0;
        var cleared = 0;
        foreach (var path in Walk(root))
            if (Has(path) && removexattr(path, Attribute, NoFollow) == 0) cleared++;
        return cleared;
    }

    /// <summary>Puts the mark on a file, as a download would (for the tests).</summary>
    internal static void Put(string path)
    {
        var value = System.Text.Encoding.UTF8.GetBytes("0083;00000000;Safari;");
        if (setxattr(path, Attribute, value, (nuint)value.Length, 0, NoFollow) != 0)
            throw new IOException($"Couldn't mark {path} (error {Marshal.GetLastPInvokeError()}).");
    }

    /// <summary>The folder and everything in it, without going through links, and without the app's own
    /// backups (they can be large, and the game never loads them).</summary>
    static IEnumerable<string> Walk(string root)
    {
        var backups = Path.Combine(root, "BepInEx", "mod-loader-backups");
        var folders = new Stack<string>();
        folders.Push(root);
        while (folders.Count > 0)
        {
            var dir = folders.Pop();
            yield return dir;
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(dir); }
            catch (Exception) { continue; }
            foreach (var entry in entries)
            {
                FileSystemInfo info = Directory.Exists(entry) ? new DirectoryInfo(entry) : new FileInfo(entry);
                if (info is DirectoryInfo && info.LinkTarget == null)
                {
                    if (!entry.Equals(backups, StringComparison.Ordinal)) folders.Push(entry);
                }
                else
                {
                    yield return entry;
                }
            }
        }
    }
}
