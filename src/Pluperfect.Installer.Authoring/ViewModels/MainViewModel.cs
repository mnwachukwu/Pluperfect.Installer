using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pluperfect.Installer.Setup;
using Pluperfect.Installer.Setup.ViewModels;
using System.Text;

namespace Pluperfect.Installer.Authoring.ViewModels;

public enum SaveChoice
{
    Save,
    DoNotSave,
    Cancel,
}

/// <summary>What the window asks the person.</summary>
public interface IDialogs
{
    Task<string?> OpenProjectAsync();

    Task<string?> SaveProjectAsync(string suggestedName);

    /// <summary>Files on this computer; <paramref name="pattern"/> such as <c>*.png</c> narrows them.</summary>
    Task<IReadOnlyList<string>> PickFilesAsync(string title, bool many, string? pattern);

    Task<string?> PickFolderAsync(string title);

    Task<SaveChoice> AskToSaveAsync(string name);

    Task TellAsync(string message);
}

public sealed record PreviewPage(string Name, SetupPage Page)
{
    public override string ToString() => Name;
}

/// <summary>The authoring app: one project, its preview, and making its installers.</summary>
public sealed partial class MainViewModel : ObservableObject, IProjectHost
{
    public const string AppName = "Pluperfect Installer";

    private readonly DispatcherTimer _settle;
    private byte[] _saved;
    private int _refreshes;

    public MainViewModel()
    {
        _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            _ = RefreshAsync();
        };

        _project = Watch(new ProjectViewModel(this, Blank));
        _saved = _project.ToProject().ToJson();
        _previewPage = PreviewPages[2];
        _ = RefreshAsync();
    }

    /// <summary>A new project, which makes installers for every platform.</summary>
    private static InstallerProject Blank => new()
    {
        Platforms = InstallerProject.KnownPlatforms.ToDictionary(p => p, _ => new ProjectPlatform()),
    };

    public IDialogs? Dialogs { get; set; }

    public static IReadOnlyList<PreviewPage> PreviewPages { get; } =
    [
        new("Checking", SetupPage.Checking),
        new("License", SetupPage.License),
        new("Ready to install", SetupPage.Install),
        new("Ready to update", SetupPage.Update),
        new("Installing", SetupPage.Working),
        new("Installed", SetupPage.Installed),
        new("A problem", SetupPage.Problem),
        new("Asking to uninstall", SetupPage.AskUninstall),
        new("Uninstalling", SetupPage.Uninstalling),
        new("Uninstalled", SetupPage.Uninstalled),
    ];

    [ObservableProperty]
    private ProjectViewModel _project;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string? _path;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private bool _isDirty;

    [ObservableProperty]
    private PreviewPage _previewPage;

    [ObservableProperty]
    private SetupViewModel? _preview;

    [ObservableProperty]
    private ThemeVariant _previewTheme = ThemeVariant.Default;

    [ObservableProperty]
    private string _previewAccent = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems), nameof(ProblemSummary))]
    private IReadOnlyList<string> _problems = [];

    [ObservableProperty]
    private string _setupPrograms = InstallerBuilder.SetupProgramsBesideThisProgram;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BuildCommand))]
    private bool _isBuilding;

    [ObservableProperty]
    private string _log = "";

    public string Title => $"{(IsDirty ? "* " : "")}{(Path is null ? "Untitled" : System.IO.Path.GetFileNameWithoutExtension(Path))} - {AppName}";

    public bool HasProblems => Problems.Count > 0;

    public string ProblemSummary => Problems.Count switch
    {
        0 => "Ready to make the installers.",
        1 => "1 thing to fix before making the installers. It is listed under Build.",
        _ => $"{Problems.Count} things to fix before making the installers. They are listed under Build.",
    };

    private string Folder => Path is null ? Environment.CurrentDirectory : System.IO.Path.GetDirectoryName(Path)!;

    public string Store(string path)
    {
        string kept = Path is null ? path : System.IO.Path.GetRelativePath(Folder, path);
        return kept.Replace('\\', '/');
    }

    public string Resolve(string path) => System.IO.Path.GetFullPath(path, Folder);

    /// <summary>Opens a project, as when the app is started with one.</summary>
    public async Task OpenAsync(string path)
    {
        try
        {
            path = System.IO.Path.GetFullPath(path);
            var project = InstallerProject.Load(path);
            Path = path;
            Project = Watch(new ProjectViewModel(this, project));
            _saved = Project.ToProject().ToJson();
            IsDirty = false;
            Log = "";
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if (Dialogs is { } dialogs) await dialogs.TellAsync($"{System.IO.Path.GetFileName(path)} cannot be opened. {e.Message}").ConfigureAwait(true);
        }
    }

    /// <summary>Whether the window may close, once the person has saved or let go of their changes.</summary>
    public async Task<bool> MayCloseAsync()
    {
        if (!IsDirty || Dialogs is not { } dialogs) return true;
        return await dialogs.AskToSaveAsync(Path is null ? "Untitled" : System.IO.Path.GetFileName(Path)).ConfigureAwait(true) switch
        {
            SaveChoice.Save => await TrySaveAsync().ConfigureAwait(true),
            SaveChoice.DoNotSave => true,
            _ => false,
        };
    }

    partial void OnPreviewPageChanged(PreviewPage value) => Preview?.Preview(value.Page);

    [RelayCommand]
    private async Task NewAsync()
    {
        if (!await MayCloseAsync().ConfigureAwait(true)) return;
        Path = null;
        Project = Watch(new ProjectViewModel(this, Blank));
        _saved = Project.ToProject().ToJson();
        IsDirty = false;
        Log = "";
        await RefreshAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        if (!await MayCloseAsync().ConfigureAwait(true) || Dialogs is null || await Dialogs.OpenProjectAsync().ConfigureAwait(true) is not { } path) return;
        await OpenAsync(path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task SaveAsync() => await TrySaveAsync().ConfigureAwait(true);

    [RelayCommand]
    private async Task SaveAsAsync() => await TrySaveAsAsync().ConfigureAwait(true);

    private async Task<bool> TrySaveAsync() => Path is null ? await TrySaveAsAsync().ConfigureAwait(true) : await WriteAsync(Path).ConfigureAwait(true);

    private async Task<bool> TrySaveAsAsync()
    {
        string suggested = (Project.Id.Trim().Length > 0 ? Project.Id.Trim() : "MyApp") + InstallerProject.Extension;
        if (Dialogs is null || await Dialogs.SaveProjectAsync(suggested).ConfigureAwait(true) is not { } path) return false;

        path = System.IO.Path.GetFullPath(path);
        if (!path.EndsWith(InstallerProject.Extension, StringComparison.OrdinalIgnoreCase)) path += InstallerProject.Extension;
        string? from = Path is null ? null : Folder;
        string to = System.IO.Path.GetDirectoryName(path)!;
        Project.Rebase(p =>
        {
            if (from is null && !System.IO.Path.IsPathRooted(p)) return p;
            return System.IO.Path.GetRelativePath(to, System.IO.Path.GetFullPath(p, from ?? to)).Replace('\\', '/');
        });
        Path = path;
        return await WriteAsync(path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ChooseSetupProgramsAsync()
    {
        if (Dialogs is not null && await Dialogs.PickFolderAsync("The setup programs").ConfigureAwait(true) is { } folder) SetupPrograms = folder;
    }

    [RelayCommand(CanExecute = nameof(CanBuild))]
    private async Task BuildAsync()
    {
        if (Path is null)
        {
            if (Dialogs is not null) await Dialogs.TellAsync("Save the project first, so the paths in it have a folder to start from.").ConfigureAwait(true);
            if (!await TrySaveAsAsync().ConfigureAwait(true)) return;
        }

        IsBuilding = true;
        var log = new StringBuilder();
        Log = "";
        void Write(string line) => Dispatcher.UIThread.Post(() => Log = log.AppendLine(line).ToString());
        var project = Project.ToProject();
        string folder = Folder, setup = SetupPrograms;
        try
        {
            var made = await Task.Run(() => InstallerBuilder.Build(project, folder, setup, log: Write)).ConfigureAwait(true);
            Write($"Made {made.Count} installer{(made.Count == 1 ? "" : "s")} in {Resolve(project.Output.Folder)}.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Write(e.Message);
        }
        finally
        {
            IsBuilding = false;
        }
    }

    private bool CanBuild() => !IsBuilding;

    private async Task<bool> WriteAsync(string path)
    {
        try
        {
            var project = Project.ToProject();
            project.Save(path);
            _saved = project.ToJson();
            IsDirty = false;
            await RefreshAsync().ConfigureAwait(true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (Dialogs is not null) await Dialogs.TellAsync($"The project cannot be saved. {e.Message}").ConfigureAwait(true);
            return false;
        }
    }

    private ProjectViewModel Watch(ProjectViewModel project)
    {
        project.Changed += () =>
        {
            IsDirty = !project.ToProject().ToJson().AsSpan().SequenceEqual(_saved);
            _settle.Stop();
            _settle.Start();
        };
        return project;
    }

    /// <summary>Checks the project and shows it in the preview, as the platform this computer is, when the project has it.</summary>
    private async Task RefreshAsync()
    {
        int refresh = ++_refreshes;
        var project = Project.ToProject();
        string folder = Folder;
        string platform = project.Platforms.ContainsKey(ReleaseManifest.ThisPlatform)
            ? ReleaseManifest.ThisPlatform
            : project.Platforms.Keys.FirstOrDefault() ?? ReleaseManifest.ThisPlatform;
        InstallerPlan plan;
        ReleaseManifest release;
        try
        {
            (plan, release) = await Task.Run(() =>
            {
                var plan = InstallerBuilder.Plan(project, folder);
                var files = plan.Releases.FirstOrDefault(r => r.Platform == platform);
                var release = new ReleaseManifest(project.App.Id, platform, plan.Version, plan.Version, files?.Run ?? "",
                    [.. (files?.Files ?? []).Select(f => new ReleaseFile(f.Path, f.From is null ? f.Bytes.Length : new FileInfo(f.From).Length, "", Part: f.Part))]);
                return (plan, release);
            }).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (refresh == _refreshes) Problems = [e.Message];
            return;
        }

        // A slower check that finished after a newer one is not shown.
        if (refresh != _refreshes) return;

        Problems = plan.Problems;
        var info = plan.Info with { Name = plan.Info.Name.Length > 0 ? plan.Info.Name : "My App", Shortcuts = project.Shortcuts };
        var preview = new SetupViewModel(new PreviewSetup(info, release));
        preview.Preview(PreviewPage.Page);
        Preview?.Dispose();
        Preview = preview;
        PreviewTheme = SetupLook.ThemeOf(project.Look.Theme);
        PreviewAccent = project.Look.Accent;
    }
}
