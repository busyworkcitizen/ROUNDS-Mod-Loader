using System.Security.Cryptography;

namespace RoundsModLoader.Core;

internal static class FileUtil
{
    static readonly StringComparer PathComparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    public static HashSet<string> PathSet() => new(PathComparer);

    public static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>Files a Mac or Windows adds by itself, which are never part of a mod.</summary>
    public static bool IsJunk(string name) =>
        name == "__MACOSX" || name == ".DS_Store" || name.StartsWith("._", StringComparison.Ordinal)
        || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every file under a folder, without the junk files.</summary>
    public static IEnumerable<string> ModFiles(string dir)
    {
        if (File.Exists(dir)) { yield return dir; yield break; }
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.GetFiles(dir).OrderBy(f => f, StringComparer.Ordinal))
            if (!IsJunk(Path.GetFileName(f))) yield return f;
        foreach (var d in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal))
            if (!IsJunk(Path.GetFileName(d)))
                foreach (var f in ModFiles(d)) yield return f;
    }

    public static bool HasDll(string dir) => ModFiles(dir).Any(ModReader.IsDll);

    public static bool HasDllDirectly(string dir) =>
        Directory.Exists(dir) && Directory.GetFiles(dir, "*.dll").Any(f => !IsJunk(Path.GetFileName(f)));

    public static void CopyDir(string from, string to, Func<string, bool>? skipTopLevel = null)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
        {
            var name = Path.GetFileName(f);
            if (IsJunk(name) || skipTopLevel?.Invoke(name) == true) continue;
            File.Copy(f, Path.Combine(to, name), overwrite: true);
        }
        foreach (var d in Directory.GetDirectories(from))
        {
            var name = Path.GetFileName(d);
            if (IsJunk(name) || skipTopLevel?.Invoke(name) == true) continue;
            CopyDir(d, Path.Combine(to, name));
        }
    }

    /// <summary>Same files (by relative path) with the same bytes.</summary>
    public static bool SameTree(string a, string b)
    {
        if (!Directory.Exists(a) || !Directory.Exists(b)) return false;
        var fa = ModFiles(a).Select(f => Path.GetRelativePath(a, f)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        var fb = ModFiles(b).Select(f => Path.GetRelativePath(b, f)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (!fa.SequenceEqual(fb, PathComparer)) return false;
        return fa.All(rel => SameFile(Path.Combine(a, rel), Path.Combine(b, rel)));
    }

    public static bool SameFile(string a, string b)
    {
        var ia = new FileInfo(a);
        var ib = new FileInfo(b);
        if (!ia.Exists || !ib.Exists || ia.Length != ib.Length) return false;
        return Hash(a).AsSpan().SequenceEqual(Hash(b));
    }

    static byte[] Hash(string file)
    {
        using var s = File.OpenRead(file);
        return SHA256.HashData(s);
    }

    /// <summary>A file or folder name without characters that a Mac or Windows doesn't allow.</summary>
    public static string SafeName(string name)
    {
        var bad = "<>:\"/\\|?*";
        var clean = new string(name.Where(c => c >= 32 && !bad.Contains(c)).ToArray()).Trim().TrimEnd('.');
        return clean.Length == 0 ? "mod" : clean;
    }

    public static void DeleteIfExists(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        else if (File.Exists(path)) File.Delete(path);
    }

    public static bool Exists(string path) => Directory.Exists(path) || File.Exists(path);

    public static void Move(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }
}
