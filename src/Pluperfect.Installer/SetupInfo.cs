using System.Text.Json.Serialization;

namespace Pluperfect.Installer;

/// <summary>A shortcut an install makes. <paramref name="Program"/> is a path in the app's folder, with forward slashes.</summary>
public sealed record SetupShortcut(string Name, string Program, bool Menu = true, bool Desktop = true);

/// <summary>Files the person installing can leave out. <paramref name="Selected"/> is whether it starts chosen.</summary>
public sealed record SetupPart(string Id, string Name, string Description = "", bool Selected = true);

/// <summary>Files the app opens. An empty <paramref name="MimeType"/> gets one made from the app's id on Linux.</summary>
public sealed record SetupFileType(string Extension, string Description, string MimeType = "")
{
    /// <summary>The type Linux knows these files by.</summary>
    public string MimeTypeFor(string appId) => MimeType.Length > 0 ? MimeType : $"application/x-{appId}-{Extension.TrimStart('.').ToLowerInvariant()}";
}

/// <summary>The app an installer is for, and what its install offers.</summary>
/// <param name="Id">The app's releases' name, and its key in Windows' list of installed apps.</param>
/// <param name="Identifier">The app's reverse-domain name, which macOS goes by.</param>
public sealed record SetupInfo(string Id, string Name, string Publisher, string Identifier)
{
    /// <summary>A color such as <c>#7C4DFF</c>, or empty for the theme's own.</summary>
    public string Accent { get; init; } = "";

    /// <summary><c>Light</c>, <c>Dark</c>, or <c>Computer</c>.</summary>
    public string Theme { get; init; } = "Computer";

    public bool OffersOpenWhenFinished { get; init; }

    public bool AllowsQuiet { get; init; }

    /// <summary>The Linux applications menu's categories, separated by semicolons.</summary>
    public string LinuxCategories { get; init; } = "";

    public IReadOnlyList<SetupShortcut> Shortcuts { get; init; } = [];

    public IReadOnlyList<SetupPart> Parts { get; init; } = [];

    public IReadOnlyList<SetupFileType> FileTypes { get; init; } = [];

    /// <summary>The text of the license page, or null for none.</summary>
    [JsonIgnore]
    public string? License { get; init; }

    /// <summary>A 256 by 256 PNG, or null.</summary>
    [JsonIgnore]
    public IReadOnlyList<byte>? Icon { get; init; }
}
