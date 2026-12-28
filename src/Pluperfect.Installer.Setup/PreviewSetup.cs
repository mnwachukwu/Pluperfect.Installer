namespace Pluperfect.Installer.Setup;

/// <summary>An install that only pretends, so the installer's window can be shown while the installer is being made.</summary>
public sealed class PreviewSetup(SetupInfo info, ReleaseManifest? release) : ISetup
{
    private readonly SetupPaths _paths = SetupPaths.ForThisUser(info);

    public SetupInfo Info => info;

    public string Root { get; private set; } = SetupPaths.ForThisUser(info).DefaultRoot;

    public string Location => _paths.App ?? Root;

    public bool CanChooseFolder => _paths.App is null;

    public bool IsStarted => false;

    public bool IsInstalled => false;

    public bool IsRemembered => false;

    public InstalledRelease? Installed => null;

    public bool HasRelease => release is not null;

    public ReleaseManifest? Release => release;

    public string? Language => null;

    public IReadOnlyList<string> ChosenParts => [.. info.Parts.Where(p => p.Selected).Select(p => p.Id)];

    public string KeptFolder => Path.Combine(Root, AppSetup.KeptName);

    public void Choose(string folder) => Root = Path.Combine(folder, Path.GetFileName(_paths.DefaultRoot));

    public Task<ReleasePlan> CheckAsync(IReadOnlyCollection<string> parts, bool repair = false, IProgress<ReleaseProgress>? progress = null,
                                        CancellationToken cancel = default) =>
        Task.FromResult(new ReleasePlan(release!.With(parts), release.With(parts).Files, []));

    public Task<IReadOnlyList<string>> InstallAsync(ReleasePlan plan, InstallChoices choices, IProgress<ReleaseProgress>? progress = null,
                                                    CancellationToken cancel = default) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    public void RememberLanguage(string language)
    {
    }

    public void Open()
    {
    }

    public string? Uninstall() => null;

    public void Leave()
    {
    }
}
