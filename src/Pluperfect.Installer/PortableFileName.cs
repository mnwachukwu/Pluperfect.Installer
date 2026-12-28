namespace Pluperfect.Installer;

/// <summary>File and folder naming rules that hold on Windows, Linux, and macOS.</summary>
internal static class PortableFileName
{
    /// <summary>Characters no supported platform accepts. The Windows set, which contains the POSIX one.</summary>
    private static readonly char[] InvalidChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>True when <paramref name="name"/> is a usable bare file or folder name everywhere; a separator is rejected.</summary>
    public static bool IsValid(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name is "." or "..") return false;
        // Windows drops a trailing dot or space, so the name that lands is not the name asked for.
        if (name[^1] is '.' or ' ') return false;
        foreach (char c in name)
        {
            if (c < ' ' || Array.IndexOf(InvalidChars, c) >= 0) return false;
        }

        return !IsReserved(name);
    }

    /// <summary><paramref name="name"/> made valid by replacing each rejected character.</summary>
    public static string Sanitize(string name)
    {
        if (string.IsNullOrEmpty(name)) return "_";

        var chars = name.Select(c => c < ' ' || Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c).ToArray();
        string clean = new string(chars).TrimEnd('.', ' ');
        if (clean.Length == 0) return "_";
        return IsReserved(clean) ? clean + "_" : clean;
    }

    private static bool IsReserved(string name)
    {
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        string stem = dot < 0 ? name : name[..dot];
        return ReservedNames.Any(r => stem.Equals(r, StringComparison.OrdinalIgnoreCase));
    }
}
