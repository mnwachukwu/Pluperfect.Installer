using System.Text.Json;

namespace Pluperfect.Installer.Setup;

/// <summary>Where an install is, what the person chose for it, the shortcuts and file types it made, and the language the installer was last shown in.</summary>
public sealed record Place(string Root, bool MenuShortcut, bool DesktopShortcut, bool FileTypes, IReadOnlyList<string> Parts, string Language,
                           IReadOnlyList<SetupShortcut> Shortcuts, IReadOnlyList<SetupFileType> Types);

/// <summary>
/// The install on this computer. One folder holds the app, the installer's records, the uninstaller, and <c>Kept Files</c> once a
/// person's file has been in the way; on macOS the app is in Applications instead. <paramref name="program"/> is this installer's own
/// file, or null when it cannot be copied. <paramref name="carried"/> is what it carries, which for the uninstaller is no release.
/// </summary>
public sealed class AppSetup(SetupInfo info, SetupPaths paths, IDesktop desktop, string? program, CarriedRelease? carried) : ISetup
{
    public const string AppFolderName = "app";
    public const string RecordsName = "setup";
    public const string KeptName = "Kept Files";

    public static string UninstallerName { get; } = OperatingSystem.IsWindows() ? "Uninstall.exe" : "uninstall";

    private bool _uninstalled;

    public SetupInfo Info => info;

    public string Root { get; private set; } = Recall(paths, program) ?? paths.DefaultRoot;

    public string Location => paths.App ?? Root;

    public bool CanChooseFolder => paths.App is null;

    public bool IsStarted => ReleaseInstaller.HasRecords(Records);

    public bool IsInstalled => Installer() is { Installed: not null, Unfinished: null };

    public bool IsRemembered => Remembered is not null;

    public InstalledRelease? Installed => Installer().Installed;

    public bool HasRelease => carried?.HasRelease == true;

    public ReleaseManifest? Release => HasRelease ? carried!.Manifest : null;

    public string? Language => ReadPlace(paths)?.Language;

    public IReadOnlyList<string> ChosenParts => Remembered?.Parts ?? [.. info.Parts.Where(p => p.Selected).Select(p => p.Id)];

    public string KeptFolder => Path.Combine(Root, KeptName);

    private Place? Remembered => ReadPlace(paths) is { } place && PathComparison.SameLocation(place.Root, Root) ? place : null;
    private string AppFolder => paths.App ?? Path.Combine(Root, AppFolderName);
    private string Records => Path.Combine(Root, RecordsName);
    private string UninstallerFile => Path.Combine(Root, UninstallerName);
    private bool IsUninstaller => program is not null && PathComparison.SameLocation(program, UninstallerFile);

    /// <summary>Installs into a folder of the app's own inside <paramref name="folder"/>, so nothing already there is mixed with it.</summary>
    public void Choose(string folder)
    {
        if (!CanChooseFolder) throw new InvalidOperationException("The app's folder cannot be chosen on this platform.");
        Root = RootIn(folder);
    }

    /// <summary>The install's folder when <paramref name="folder"/> is chosen.</summary>
    public string RootIn(string folder)
    {
        string name = Path.GetFileName(paths.DefaultRoot);
        return PathComparison.Comparer.Equals(PathComparison.Leaf(folder), name) ? folder : Path.Combine(folder, name);
    }

    public Task<ReleasePlan> CheckAsync(IReadOnlyCollection<string> parts, bool repair = false, IProgress<ReleaseProgress>? progress = null,
                                        CancellationToken cancel = default) =>
        Installer().CheckAsync((Release ?? throw new InvalidOperationException("This program carries no release.")).With(parts), repair, progress, cancel);

    /// <summary>Puts the release in place with the uninstaller beside it, then the shortcuts, the file types, and Windows' entry.</summary>
    public async Task<IReadOnlyList<string>> InstallAsync(ReleasePlan plan, InstallChoices choices, IProgress<ReleaseProgress>? progress = null,
                                                          CancellationToken cancel = default)
    {
        var installer = Installer();
        installer.RequireSpace(plan);
        Directory.CreateDirectory(Records);
        PutUninstallerInPlace();

        var kept = await installer.ApplyAsync(plan, progress, cancel).ConfigureAwait(false);
        var before = Remembered;
        bool inMenu = before?.MenuShortcut ?? choices.MenuShortcut;
        bool onDesktop = before?.DesktopShortcut ?? choices.DesktopShortcut;
        bool fileTypes = before?.FileTypes ?? choices.FileTypes;
        var manifest = plan.Manifest;
        string run = PlaceOf(manifest.Run);

        // A shortcut to a part that was left out is not made.
        List<SetupShortcut> shortcuts =
        [
            .. info.Shortcuts.Where(s => File.Exists(PlaceOf(s.Program)))
                .Select(s => s with { Menu = s.Menu && inMenu, Desktop = s.Desktop && onDesktop })
                .Where(s => s.Menu || s.Desktop),
        ];
        foreach (var gone in (before?.Shortcuts ?? []).Except(shortcuts)) desktop.RemoveShortcut(Root, gone.Name, PlaceOf(gone.Program));
        foreach (var shortcut in shortcuts)
        {
            desktop.AddShortcut(Root, shortcut.Name, PlaceOf(shortcut.Program), shortcut.Program == manifest.Run, UninstallerFile,
                manifest.Version, shortcut.Menu, shortcut.Desktop);
        }

        IReadOnlyList<SetupFileType> types = fileTypes ? info.FileTypes : [];
        if ((before?.Types ?? []).Except(types).ToList() is { Count: > 0 } dropped) desktop.RemoveFileTypes(dropped, run);
        if (types.Count > 0) desktop.AddFileTypes(Root, types, run, UninstallerFile);

        desktop.List(UninstallerFile, manifest.Version, manifest.Files.Sum(f => f.Size));
        Remember(new Place(Root, inMenu, onDesktop, fileTypes, choices.Parts, choices.Language, shortcuts, types));
        return kept;
    }

    /// <summary>Keeps the language for the next time the installer or the uninstaller opens here.</summary>
    public void RememberLanguage(string language)
    {
        if (Remembered is { } place) Remember(place with { Language = language });
    }

    public void Open() => desktop.Start(PlaceOf(Installed!.Run));

    /// <summary>Removes everything the installer put on the computer. Returns where a person's files still are, or null.</summary>
    public string? Uninstall()
    {
        var installer = Installer();
        var place = Remembered;
        string? run = installer.Installed?.Run ?? installer.Unfinished?.Run;
        bool left = installer.Uninstall();

        foreach (var shortcut in (place?.Shortcuts ?? []).Concat(info.Shortcuts).DistinctBy(s => (s.Name, s.Program)))
        {
            desktop.RemoveShortcut(Root, shortcut.Name, PlaceOf(shortcut.Program));
        }

        if (run is not null && (place?.Types ?? info.FileTypes) is { Count: > 0 } types) desktop.RemoveFileTypes(types, PlaceOf(run));
        desktop.Unlist(Root);
        if (place is not null) File.Delete(paths.Remembered);
        if (!IsUninstaller) File.Delete(UninstallerFile);
        _uninstalled = true;
        return left ? Location : Directory.Exists(KeptFolder) ? Root : null;
    }

    /// <summary>Lets go of the install as the installer closes. After an uninstall, the uninstaller is deleted once it has closed.</summary>
    public void Leave()
    {
        if (!_uninstalled) return;
        if (IsUninstaller) desktop.DeleteAfterExit(UninstallerFile);
        else if (Directory.Exists(Root) && !Directory.EnumerateFileSystemEntries(Root).Any()) Directory.Delete(Root);
    }

    private ReleaseInstaller Installer() => new(AppFolder, Records, KeptFolder, (IReleaseSource?)carried ?? NoSource.Instance);

    private string PlaceOf(string path) => Path.GetFullPath(path, AppFolder);

    /// <summary>Writing the bytes rather than copying the file leaves Windows' mark of the web behind.</summary>
    private void PutUninstallerInPlace()
    {
        if (program is null || IsUninstaller) return;
        string fresh = Path.Combine(Records, UninstallerName + ".new");
        try
        {
            OfflineInstaller.MakeUninstaller(program, fresh);
            ProgramFile.Replace(fresh, UninstallerFile, TimeSpan.Zero);
        }
        finally
        {
            File.Delete(fresh);
        }
    }

    // ── Where the install is ─────────────────────────────────────────────────

    /// <summary>The install the uninstaller sits in, or the one this computer remembers.</summary>
    private static string? Recall(SetupPaths paths, string? program)
    {
        if (Path.GetDirectoryName(program) is { } folder
            && PathComparison.SameLocation(program, Path.Combine(folder, UninstallerName))
            && ReleaseInstaller.HasRecords(Path.Combine(folder, RecordsName)))
        {
            return folder;
        }

        return ReadPlace(paths) is { } place && ReleaseInstaller.HasRecords(Path.Combine(place.Root, RecordsName)) ? place.Root : null;
    }

    private static Place? ReadPlace(SetupPaths paths)
    {
        try
        {
            return File.Exists(paths.Remembered) ? JsonSerializer.Deserialize<Place>(File.ReadAllBytes(paths.Remembered), JsonSerializerOptions.Web) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Remember(Place place)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Remembered)!);
        string fresh = paths.Remembered + ".new";
        File.WriteAllBytes(fresh, JsonSerializer.SerializeToUtf8Bytes(place, JsonSerializerOptions.Web));
        File.Move(fresh, paths.Remembered, overwrite: true);
    }

    /// <summary>The uninstaller's source, which is never asked for a file, since it has no release to put in.</summary>
    private sealed class NoSource : IReleaseSource
    {
        public static readonly NoSource Instance = new();

        public Task FetchAsync(ReleaseFile file, string path, Action<long> received, CancellationToken cancel) =>
            throw new InvalidDataException("This program carries no release.");
    }
}
