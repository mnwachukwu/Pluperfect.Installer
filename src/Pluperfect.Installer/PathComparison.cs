namespace Pluperfect.Installer;

/// <summary>Whether two paths name the same place, which only the platform can answer.</summary>
internal static class PathComparison
{
    /// <summary>The rule matching this platform's usual filesystem.</summary>
    public static StringComparison Rule =>
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>The same rule as a comparer, for sets and dictionaries keyed by path.</summary>
    public static StringComparer Comparer =>
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>True when both name the same place.</summary>
    public static bool SameLocation(string? a, string? b)
    {
        if (a is null || b is null) return a is null && b is null;
        return string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), Rule);
    }

    /// <summary>True when a path is the folder or anywhere beneath it.</summary>
    public static bool IsInside(string? path, string? folder)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder)) return false;

        // Rooted when the two are on different drives.
        string relative = Path.GetRelativePath(folder, path);
        return !Path.IsPathRooted(relative) && relative.Split(['\\', '/'])[0] != "..";
    }

    /// <summary>The last segment, ignoring a trailing separator.</summary>
    public static string Leaf(string path)
    {
        string trimmed = path.TrimEnd('\\', '/');
        int cut = trimmed.LastIndexOfAny(['\\', '/']);
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }
}
