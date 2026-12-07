using System;
using System.IO;

namespace MyTools.Loader;

internal static class LocalPath
{
    public static string RequireDirectory(string path)
    {
        if (path == null || path.Length < 3 || !IsDriveLetter(path[0]) ||
            path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0)
        {
            throw new IOException("A local drive path is required.");
        }

        string fullPath = Path.GetFullPath(path);
        if (!string.Equals(path.TrimEnd('\\'), fullPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Use a normalized local path.");

        string root = Path.GetPathRoot(fullPath);
        if (new DriveInfo(root).DriveType != DriveType.Fixed)
            throw new IOException("A fixed local drive is required.");

        string current = root;
        RequireAttributes(current, directory: true);
        foreach (string component in fullPath.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, component);
            RequireAttributes(current, directory: true);
        }

        return fullPath;
    }

    public static void RequireFile(string path)
    {
        RequireDirectory(Path.GetDirectoryName(path));
        RequireAttributes(path, directory: false);
    }

    public static bool HasFile(string path)
    {
        try { RequireFile(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    static bool IsDriveLetter(char value) =>
        (value >= 'A' && value <= 'Z') || (value >= 'a' && value <= 'z');

    static void RequireAttributes(string path, bool directory)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0 ||
            ((attributes & FileAttributes.Directory) != 0) != directory)
        {
            throw new IOException("Linked paths and unexpected file types are unsupported.");
        }
    }
}
