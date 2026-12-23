using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Resolves ARENA2 files across the bundled custom data folder (highest priority)
/// and the player's selected official Daggerfall ARENA2 folder (fallback for
/// files missing from the bundled data).
/// </summary>
public static class Arena2Overlay
{
    static string bundledRoot = string.Empty;
    static string officialRoot = string.Empty;
    static string officialDaggerfallPath = string.Empty;
    static readonly Dictionary<string, string> officialPathCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> officialMissingPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, Dictionary<string, string>> directoryEntryCache = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

    public static string BundledRoot
    {
        get { return bundledRoot; }
    }

    public static string OfficialRoot
    {
        get { return officialRoot; }
    }

    public static string OfficialDaggerfallPath
    {
        get { return officialDaggerfallPath; }
    }

    public static bool HasOverlay
    {
        get
        {
            return !string.IsNullOrEmpty(bundledRoot) &&
                   !string.IsNullOrEmpty(officialRoot) &&
                   !string.Equals(bundledRoot, officialRoot, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Configure(string bundledPath, string officialPath)
    {
        bundledRoot = NormalizeRoot(bundledPath);
        officialRoot = NormalizeRoot(officialPath);
        officialDaggerfallPath = string.IsNullOrEmpty(officialRoot) ? string.Empty : GetParent(officialRoot);
        officialPathCache.Clear();
        officialMissingPaths.Clear();
        directoryEntryCache.Clear();
    }

    static string NormalizeRoot(string path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    static string GetParent(string path)
    {
        try
        {
            return Path.GetDirectoryName(path) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    static bool TryGetRelativeToBundled(string path, out string relative)
    {
        relative = null;
        if (string.IsNullOrEmpty(bundledRoot) || string.IsNullOrEmpty(path))
            return false;

        string normalizedPath = NormalizeRoot(path);
        if (string.Equals(normalizedPath, bundledRoot, StringComparison.OrdinalIgnoreCase))
        {
            relative = string.Empty;
            return true;
        }

        string prefix = bundledRoot + Path.DirectorySeparatorChar;
        if (normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            relative = normalizedPath.Substring(prefix.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return true;
        }

        string altPrefix = bundledRoot + Path.AltDirectorySeparatorChar;
        if (normalizedPath.StartsWith(altPrefix, StringComparison.OrdinalIgnoreCase))
        {
            relative = normalizedPath.Substring(altPrefix.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return true;
        }

        return false;
    }

    static string CombineNormalized(string root, string relative)
    {
        if (string.IsNullOrEmpty(root))
            return string.Empty;
        if (string.IsNullOrEmpty(relative))
            return root;
        return Path.Combine(root, relative);
    }

    static string FindInRootCaseInsensitive(string root, string relative)
    {
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(relative))
            return string.Empty;

        string exact = Path.Combine(root, relative);
        if (File.Exists(exact) || Directory.Exists(exact))
            return exact;

        string[] parts = relative.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        string current = root;
        for (int i = 0; i < parts.Length; i++)
        {
            string match = FindChildCaseInsensitive(current, parts[i]);
            if (string.IsNullOrEmpty(match))
                return string.Empty;
            current = match;
        }

        return current;
    }

    static string FindChildCaseInsensitive(string directory, string name)
    {
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(name) || !Directory.Exists(directory))
            return string.Empty;

        string exact = Path.Combine(directory, name);
        if (File.Exists(exact) || Directory.Exists(exact))
            return exact;

        Dictionary<string, string> entries;
        if (!directoryEntryCache.TryGetValue(directory, out entries))
        {
            entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                    entries[Path.GetFileName(entry)] = entry;
            }
            catch
            {
            }
            directoryEntryCache[directory] = entries;
        }

        string found;
        return entries.TryGetValue(name, out found) ? found : string.Empty;
    }

    static string ResolveInOfficial(string relative)
    {
        if (string.IsNullOrEmpty(officialRoot) || string.IsNullOrEmpty(relative))
            return string.Empty;

        string cached;
        if (officialPathCache.TryGetValue(relative, out cached))
            return cached;
        if (officialMissingPaths.Contains(relative))
            return string.Empty;

        string resolved = FindInRootCaseInsensitive(officialRoot, relative);
        if (!string.IsNullOrEmpty(resolved))
            officialPathCache[relative] = resolved;
        else
            officialMissingPaths.Add(relative);
        return resolved;
    }

    /// <summary>
    /// Resolves a path built under the bundled ARENA2 root. Paths outside the
    /// bundled root are returned unchanged. If the bundled file is missing, the
    /// matching official file is returned when present.
    /// </summary>
    public static string Resolve(string path)
    {
        string relative;
        if (!TryGetRelativeToBundled(path, out relative))
            return path;

        if (string.IsNullOrEmpty(relative))
            return bundledRoot;

        string bundledCandidate = FindInRootCaseInsensitive(bundledRoot, relative);
        if (!string.IsNullOrEmpty(bundledCandidate) &&
            (File.Exists(bundledCandidate) || Directory.Exists(bundledCandidate)))
            return bundledCandidate;

        if (!string.IsNullOrEmpty(officialRoot))
        {
            string official = ResolveInOfficial(relative);
            if (!string.IsNullOrEmpty(official))
                return official;
        }

        return CombineNormalized(bundledRoot, relative);
    }

    public static bool FileExists(string path)
    {
        string relative;
        if (!TryGetRelativeToBundled(path, out relative))
            return File.Exists(path);

        if (string.IsNullOrEmpty(relative))
            return false;

        string bundledCandidate = FindInRootCaseInsensitive(bundledRoot, relative);
        if (!string.IsNullOrEmpty(bundledCandidate) && File.Exists(bundledCandidate))
            return true;

        string official = ResolveInOfficial(relative);
        return !string.IsNullOrEmpty(official) && File.Exists(official);
    }

    public static bool DirectoryExists(string path)
    {
        string relative;
        if (!TryGetRelativeToBundled(path, out relative))
            return Directory.Exists(path);

        if (string.IsNullOrEmpty(relative))
            return Directory.Exists(bundledRoot) || Directory.Exists(officialRoot);

        string bundledCandidate = FindInRootCaseInsensitive(bundledRoot, relative);
        if (!string.IsNullOrEmpty(bundledCandidate) && Directory.Exists(bundledCandidate))
            return true;

        string official = ResolveInOfficial(relative);
        return !string.IsNullOrEmpty(official) && Directory.Exists(official);
    }

    public static byte[] ReadAllBytes(string path)
    {
        return File.ReadAllBytes(Resolve(path));
    }

    public static string ReadAllText(string path)
    {
        return File.ReadAllText(Resolve(path));
    }

    static string[] GetFilesForRoot(string root, string relativeDir, string searchPattern, SearchOption searchOption)
    {
        if (string.IsNullOrEmpty(root))
            return new string[0];

        string directory = string.IsNullOrEmpty(relativeDir) ? root : FindInRootCaseInsensitive(root, relativeDir);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return new string[0];

        try
        {
            return Directory.GetFiles(directory, searchPattern, searchOption);
        }
        catch
        {
            return new string[0];
        }
    }

    static string GetPathRelativeToRoot(string rootDir, string fullPath)
    {
        string rootPrefix = rootDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            return fullPath.Substring(rootPrefix.Length).Replace('\\', '/');
        return fullPath.Replace('\\', '/');
    }

    static string[] MergePaths(string bundledDir, string[] bundledEntries, string officialDir, string[] officialEntries)
    {
        List<string> merged = new List<string>(bundledEntries.Length + officialEntries.Length);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string entry in bundledEntries)
        {
            string key = GetPathRelativeToRoot(bundledDir, entry);
            if (seen.Add(key))
                merged.Add(entry);
        }

        foreach (string entry in officialEntries)
        {
            string key = GetPathRelativeToRoot(officialDir, entry);
            if (seen.Add(key))
                merged.Add(entry);
        }

        return merged.ToArray();
    }

    /// <summary>
    /// Enumerates files from bundled and official roots, with bundled files
    /// taking priority when both roots contain the same relative path.
    /// </summary>
    public static string[] GetFiles(string path, string searchPattern = "*", SearchOption searchOption = SearchOption.TopDirectoryOnly)
    {
        string relativeDir;
        if (!TryGetRelativeToBundled(path, out relativeDir))
            return Directory.GetFiles(path, searchPattern, searchOption);

        if (string.IsNullOrEmpty(officialRoot))
            return GetFilesForRoot(bundledRoot, relativeDir, searchPattern, searchOption);

        string bundledDir = string.IsNullOrEmpty(relativeDir) ? bundledRoot : FindInRootCaseInsensitive(bundledRoot, relativeDir);
        if (string.IsNullOrEmpty(bundledDir))
            bundledDir = CombineNormalized(bundledRoot, relativeDir);
        string officialDir = string.IsNullOrEmpty(relativeDir) ? officialRoot : FindInRootCaseInsensitive(officialRoot, relativeDir);
        if (string.IsNullOrEmpty(officialDir))
            officialDir = CombineNormalized(officialRoot, relativeDir);

        string[] bundledEntries = GetFilesForRoot(bundledRoot, relativeDir, searchPattern, searchOption);
        string[] officialEntries = GetFilesForRoot(officialRoot, relativeDir, searchPattern, searchOption);
        return MergePaths(bundledDir, bundledEntries, officialDir, officialEntries);
    }

    public static string[] GetDirectories(string path, string searchPattern = "*", SearchOption searchOption = SearchOption.TopDirectoryOnly)
    {
        string relativeDir;
        if (!TryGetRelativeToBundled(path, out relativeDir))
            return Directory.GetDirectories(path, searchPattern, searchOption);

        if (string.IsNullOrEmpty(officialRoot))
        {
            string dir = string.IsNullOrEmpty(relativeDir) ? bundledRoot : FindInRootCaseInsensitive(bundledRoot, relativeDir);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return new string[0];
            return Directory.GetDirectories(dir, searchPattern, searchOption);
        }

        string bundledDir = string.IsNullOrEmpty(relativeDir) ? bundledRoot : FindInRootCaseInsensitive(bundledRoot, relativeDir);
        if (string.IsNullOrEmpty(bundledDir))
            bundledDir = CombineNormalized(bundledRoot, relativeDir);
        string officialDir = string.IsNullOrEmpty(relativeDir) ? officialRoot : FindInRootCaseInsensitive(officialRoot, relativeDir);
        if (string.IsNullOrEmpty(officialDir))
            officialDir = CombineNormalized(officialRoot, relativeDir);

        string[] bundledEntries = GetDirectoriesForRoot(bundledRoot, relativeDir, searchPattern, searchOption);
        string[] officialEntries = GetDirectoriesForRoot(officialRoot, relativeDir, searchPattern, searchOption);
        return MergePaths(bundledDir, bundledEntries, officialDir, officialEntries);
    }

    static string[] GetDirectoriesForRoot(string root, string relativeDir, string searchPattern, SearchOption searchOption)
    {
        if (string.IsNullOrEmpty(root))
            return new string[0];

        string directory = string.IsNullOrEmpty(relativeDir) ? root : FindInRootCaseInsensitive(root, relativeDir);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return new string[0];

        try
        {
            return Directory.GetDirectories(directory, searchPattern, searchOption);
        }
        catch
        {
            return new string[0];
        }
    }
}
