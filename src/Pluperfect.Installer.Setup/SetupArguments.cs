namespace Pluperfect.Installer.Setup;

/// <summary>What the installer was started with.</summary>
public sealed record SetupArguments
{
    public const string QuietFlag = "--quiet";
    public const string UninstallFlag = "--uninstall";
    public const string FolderFlag = "--folder";
    public const string PartsFlag = "--parts";
    public const string NoMenuShortcutFlag = "--no-menu-shortcut";
    public const string NoDesktopShortcutFlag = "--no-desktop-shortcut";
    public const string NoFileTypesFlag = "--no-file-types";
    public const string OpenFlag = "--open";

    /// <summary>No window: install, or uninstall, and report by exit code.</summary>
    public bool Quiet { get; init; }

    public bool Uninstall { get; init; }

    /// <summary>The folder to install in, or null for the default.</summary>
    public string? Folder { get; init; }

    /// <summary>The parts to install, or null for the ones this computer remembers or that start chosen.</summary>
    public IReadOnlyList<string>? Parts { get; init; }

    public bool MenuShortcut { get; init; } = true;

    public bool DesktopShortcut { get; init; } = true;

    public bool FileTypes { get; init; } = true;

    /// <summary>Opens the app once a quiet install is done.</summary>
    public bool Open { get; init; }

    /// <summary>What was wrong with the arguments, or null.</summary>
    public string? Problem { get; init; }

    public static SetupArguments Parse(IReadOnlyList<string> args)
    {
        var parsed = new SetupArguments();
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            parsed = arg switch
            {
                QuietFlag => parsed with { Quiet = true },
                UninstallFlag => parsed with { Uninstall = true },
                NoMenuShortcutFlag => parsed with { MenuShortcut = false },
                NoDesktopShortcutFlag => parsed with { DesktopShortcut = false },
                NoFileTypesFlag => parsed with { FileTypes = false },
                OpenFlag => parsed with { Open = true },
                FolderFlag when i + 1 < args.Count => parsed with { Folder = args[++i] },
                FolderFlag => parsed with { Problem = $"{FolderFlag} needs a folder after it." },
                _ when arg.StartsWith(FolderFlag + "=", StringComparison.Ordinal) => parsed with { Folder = arg[(FolderFlag.Length + 1)..] },
                PartsFlag when i + 1 < args.Count => parsed with { Parts = Split(args[++i]) },
                PartsFlag => parsed with { Problem = $"{PartsFlag} needs a list of parts after it, separated by commas." },
                _ when arg.StartsWith(PartsFlag + "=", StringComparison.Ordinal) => parsed with { Parts = Split(arg[(PartsFlag.Length + 1)..]) },
                // macOS once passed every app its process serial number.
                _ when arg.StartsWith("-psn_", StringComparison.Ordinal) => parsed,
                _ => parsed with { Problem = $"'{arg}' is not an option." },
            };
        }

        if (parsed.Folder is { Length: 0 }) parsed = parsed with { Problem = $"{FolderFlag} needs a folder after it." };
        return parsed;
    }

    private static string[] Split(string parts) => parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
