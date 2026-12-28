namespace Pluperfect.Installer.Setup;

/// <summary>What the person chose for an install. An install this computer remembers keeps its first shortcut and file type choices.</summary>
public sealed record InstallChoices(bool MenuShortcut, bool DesktopShortcut, bool FileTypes, IReadOnlyList<string> Parts, string Language);

/// <summary>The install the installer's window looks after: <see cref="AppSetup"/>, or <see cref="PreviewSetup"/> while an installer is being made.</summary>
public interface ISetup
{
    SetupInfo Info { get; }

    /// <summary>The install's folder, or where it will be.</summary>
    string Root { get; }

    /// <summary>Where the app is, or will be, as the window shows it.</summary>
    string Location { get; }

    /// <summary>Whether the person may pick the folder, which on macOS is always Applications.</summary>
    bool CanChooseFolder { get; }

    /// <summary>Whether an install has begun here, finished or not.</summary>
    bool IsStarted { get; }

    /// <summary>Whether there is a whole app to open.</summary>
    bool IsInstalled { get; }

    /// <summary>Whether this computer remembers the install here, with its shortcuts.</summary>
    bool IsRemembered { get; }

    InstalledRelease? Installed { get; }

    /// <summary>Whether the program carries a release, which only the uninstaller does not.</summary>
    bool HasRelease { get; }

    /// <summary>The release the program carries, or null for the uninstaller.</summary>
    ReleaseManifest? Release { get; }

    /// <summary>The language the installer was last shown in here, or null.</summary>
    string? Language { get; }

    /// <summary>The parts this computer remembers being chosen, or the ones that start chosen.</summary>
    IReadOnlyList<string> ChosenParts { get; }

    string KeptFolder { get; }

    void Choose(string folder);

    /// <summary>Compares the install with the release and these parts of it. A repair reads every file.</summary>
    Task<ReleasePlan> CheckAsync(IReadOnlyCollection<string> parts, bool repair = false, IProgress<ReleaseProgress>? progress = null,
                                 CancellationToken cancel = default);

    /// <summary>Puts the release in place, then the shortcuts and file types. Returns where any of a person's files went.</summary>
    Task<IReadOnlyList<string>> InstallAsync(ReleasePlan plan, InstallChoices choices, IProgress<ReleaseProgress>? progress = null,
                                             CancellationToken cancel = default);

    void RememberLanguage(string language);

    void Open();

    /// <summary>Removes everything the installer put on the computer. Returns a folder that still holds a person's files, or null.</summary>
    string? Uninstall();

    /// <summary>Lets go of the install as the window closes.</summary>
    void Leave();
}
