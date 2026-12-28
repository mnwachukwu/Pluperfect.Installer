using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

#pragma warning disable CA1822 // A binding reads instance properties only.

namespace Pluperfect.Installer.Authoring.ViewModels;

/// <summary>What a project's editors need from the window: pickers, and paths written the way the project keeps them.</summary>
public interface IProjectHost
{
    IDialogs? Dialogs { get; }

    /// <summary>A path picked on this computer, as the project keeps it: from the project's folder once it has one.</summary>
    string Store(string path);

    /// <summary>A path the project keeps, as a full path on this computer.</summary>
    string Resolve(string path);
}

public sealed partial class SourceRow(Action<SourceRow> remove) : ObservableObject
{
    [ObservableProperty]
    private string _from = "";

    [ObservableProperty]
    private string _to = "";

    [ObservableProperty]
    private string _part = "";

    [RelayCommand]
    private void Remove() => remove(this);

    public ProjectSource ToSource() => new() { From = From.Trim(), To = To.Trim(), Part = Part.Trim() };
}

public sealed partial class PartRow(Action<PartRow> remove) : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private bool _selected = true;

    [RelayCommand]
    private void Remove() => remove(this);
}

public sealed partial class ShortcutRow(Action<ShortcutRow> remove) : ObservableObject
{
    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _program = "";

    [ObservableProperty]
    private bool _menu = true;

    [ObservableProperty]
    private bool _desktop = true;

    [RelayCommand]
    private void Remove() => remove(this);
}

public sealed partial class FileTypeRow(Action<FileTypeRow> remove) : ObservableObject
{
    [ObservableProperty]
    private string _extension = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private string _mimeType = "";

    [RelayCommand]
    private void Remove() => remove(this);
}

/// <summary>The files every platform's installer carries, or one platform's with the program that starts the app.</summary>
public sealed partial class FileList : ObservableObject
{
    private readonly IProjectHost _host;

    public FileList(IProjectHost host, string title, string? platform, string program, IEnumerable<ProjectSource> files)
    {
        _host = host;
        Title = title;
        Platform = platform;
        _program = program;
        foreach (var file in files) Files.Add(new SourceRow(Remove) { From = file.From, To = file.To, Part = file.Part });
    }

    public string Title { get; }

    /// <summary>The platform's name in the project, or null for the files of every platform.</summary>
    public string? Platform { get; }

    public bool IsPlatform => Platform is not null;

    public bool IsMac => Platform == "osx-x64";

    public string ProgramHint => Platform switch
    {
        "win-x64" => "MyApp.exe",
        "osx-x64" => "MyApp, or leave it empty when a .app is among the files",
        _ => "MyApp",
    };

    public ObservableCollection<SourceRow> Files { get; } = [];

    [ObservableProperty]
    private bool _included = true;

    [ObservableProperty]
    private string _program;

    public ProjectPlatform ToPlatform() => new() { Program = Program.Trim(), Files = [.. Files.Select(f => f.ToSource())] };

    [RelayCommand]
    private async Task AddFilesAsync()
    {
        if (_host.Dialogs is not { } dialogs) return;
        foreach (string file in await dialogs.PickFilesAsync("Add files", many: true, pattern: null).ConfigureAwait(true))
            Files.Add(new SourceRow(Remove) { From = _host.Store(file) });
    }

    [RelayCommand]
    private async Task AddFolderAsync()
    {
        if (_host.Dialogs is not { } dialogs || await dialogs.PickFolderAsync("Add a folder").ConfigureAwait(true) is not { } folder) return;
        Files.Add(new SourceRow(Remove) { From = _host.Store(folder) });
    }

    private void Remove(SourceRow row) => Files.Remove(row);
}

/// <summary>A project as the authoring app edits it.</summary>
public sealed partial class ProjectViewModel : ObservableObject
{
    private readonly IProjectHost _host;

    public ProjectViewModel(IProjectHost host, InstallerProject project)
    {
        _host = host;
        _id = project.App.Id;
        _name = project.App.Name;
        _publisher = project.App.Publisher;
        _identifier = project.App.Identifier;
        _version = project.App.Version;
        _icon = project.Look.Icon;
        _accent = project.Look.Accent;
        _theme = project.Look.Theme;
        _license = project.License;
        _openWhenFinished = project.OpenWhenFinished;
        _quietInstall = project.QuietInstall;
        _linuxCategories = project.LinuxCategories;
        _outputFolder = project.Output.Folder;
        _fileName = project.Output.FileName;

        Every = new FileList(host, "Every platform", null, "", project.Files);
        Platforms =
        [
            .. InstallerProject.KnownPlatforms.Select(p => project.Platforms.TryGetValue(p, out var settings)
                ? new FileList(host, InstallerProject.PlatformName(p), p, settings.Program, settings.Files)
                : new FileList(host, InstallerProject.PlatformName(p), p, "", []) { Included = false }),
        ];

        foreach (var part in project.Parts)
            Parts.Add(new PartRow(r => Parts.Remove(r)) { Id = part.Id, Name = part.Name, Description = part.Description, Selected = part.Selected });
        foreach (var shortcut in project.Shortcuts)
            Shortcuts.Add(new ShortcutRow(r => Shortcuts.Remove(r)) { Name = shortcut.Name, Program = shortcut.Program, Menu = shortcut.Menu, Desktop = shortcut.Desktop });
        foreach (var type in project.FileTypes)
            FileTypes.Add(new FileTypeRow(r => FileTypes.Remove(r)) { Extension = type.Extension, Description = type.Description, MimeType = type.MimeType });

        PropertyChanged += (_, e) => { if (e.PropertyName is not (nameof(IconImage) or nameof(AccentBrush))) Changed?.Invoke(); };
        foreach (var list in Platforms.Prepend(Every))
        {
            list.PropertyChanged += (_, _) => Changed?.Invoke();
            Watch(list.Files);
        }

        Watch(Parts);
        Watch(Shortcuts);
        Watch(FileTypes);
    }

    /// <summary>Raised whenever anything in the project changes.</summary>
    public event Action? Changed;

    public static IReadOnlyList<string> Themes { get; } = ["Computer", "Light", "Dark"];

    [ObservableProperty]
    private string _id;

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _publisher;

    [ObservableProperty]
    private string _identifier;

    [ObservableProperty]
    private string _version;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IconImage))]
    private string _icon;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccentBrush))]
    private string _accent;

    [ObservableProperty]
    private string _theme;

    [ObservableProperty]
    private string _license;

    [ObservableProperty]
    private bool _openWhenFinished;

    [ObservableProperty]
    private bool _quietInstall;

    [ObservableProperty]
    private string _linuxCategories;

    [ObservableProperty]
    private string _outputFolder;

    [ObservableProperty]
    private string _fileName;

    public FileList Every { get; }

    public IReadOnlyList<FileList> Platforms { get; }

    public IReadOnlyList<FileList> FileLists => [Every, .. Platforms];

    public ObservableCollection<PartRow> Parts { get; } = [];

    public ObservableCollection<ShortcutRow> Shortcuts { get; } = [];

    public ObservableCollection<FileTypeRow> FileTypes { get; } = [];

    /// <summary>The icon as it looks, or null when it is not a picture.</summary>
    public Bitmap? IconImage
    {
        get
        {
            try
            {
                return Icon.Length > 0 && File.Exists(_host.Resolve(Icon)) ? new Bitmap(_host.Resolve(Icon)) : null;
            }
            catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
            {
                return null;
            }
        }
    }

    public IBrush AccentBrush => Color.TryParse(Accent, out var color) ? new SolidColorBrush(color) : Brushes.Transparent;

    public InstallerProject ToProject() => new()
    {
        App = new ProjectApp { Id = Id.Trim(), Name = Name.Trim(), Publisher = Publisher.Trim(), Identifier = Identifier.Trim(), Version = Version.Trim() },
        Look = new ProjectLook { Icon = Icon.Trim(), Accent = Accent.Trim(), Theme = Theme },
        License = License.Trim(),
        OpenWhenFinished = OpenWhenFinished,
        QuietInstall = QuietInstall,
        LinuxCategories = LinuxCategories.Trim(),
        Files = [.. Every.Files.Select(f => f.ToSource())],
        Platforms = Platforms.Where(p => p.Included).ToDictionary(p => p.Platform!, p => p.ToPlatform()),
        Parts = [.. Parts.Select(p => new SetupPart(p.Id.Trim(), p.Name.Trim(), p.Description.Trim(), p.Selected))],
        Shortcuts = [.. Shortcuts.Select(s => new SetupShortcut(s.Name.Trim(), s.Program.Trim(), s.Menu, s.Desktop))],
        FileTypes = [.. FileTypes.Select(t => new SetupFileType(t.Extension.Trim(), t.Description.Trim(), t.MimeType.Trim()))],
        Output = new ProjectOutput { Folder = OutputFolder.Trim(), FileName = FileName.Trim() },
    };

    /// <summary>Rewrites every path the project keeps, as it moves to another folder.</summary>
    public void Rebase(Func<string, string> map)
    {
        if (Icon.Length > 0) Icon = map(Icon);
        if (License.Length > 0) License = map(License);
        if (OutputFolder.Length > 0) OutputFolder = map(OutputFolder);
        foreach (var row in FileLists.SelectMany(l => l.Files).Where(r => r.From.Length > 0)) row.From = map(row.From);
    }

    [RelayCommand]
    private async Task ChooseIconAsync()
    {
        if (_host.Dialogs is { } dialogs && (await dialogs.PickFilesAsync("Choose the icon", many: false, pattern: "*.png").ConfigureAwait(true)) is [var file])
            Icon = _host.Store(file);
    }

    [RelayCommand]
    private async Task ChooseLicenseAsync()
    {
        if (_host.Dialogs is { } dialogs && (await dialogs.PickFilesAsync("Choose the license", many: false, pattern: null).ConfigureAwait(true)) is [var file])
            License = _host.Store(file);
    }

    [RelayCommand]
    private async Task ChooseOutputFolderAsync()
    {
        if (_host.Dialogs is { } dialogs && await dialogs.PickFolderAsync("Where the installers go").ConfigureAwait(true) is { } folder)
            OutputFolder = _host.Store(folder);
    }

    [RelayCommand]
    private void AddPart() => Parts.Add(new PartRow(r => Parts.Remove(r)));

    [RelayCommand]
    private void AddShortcut() => Shortcuts.Add(new ShortcutRow(r => Shortcuts.Remove(r)) { Name = Name.Trim() });

    [RelayCommand]
    private void AddFileType() => FileTypes.Add(new FileTypeRow(r => FileTypes.Remove(r)));

    /// <summary>Raises <see cref="Changed"/> when rows come and go, and when anything in a row changes.</summary>
    private void Watch<T>(ObservableCollection<T> rows) where T : INotifyPropertyChanged
    {
        foreach (var row in rows) row.PropertyChanged += RowChanged;
        rows.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) throw new NotSupportedException("A project's rows are removed one at a time.");
            foreach (var row in e.NewItems?.OfType<T>() ?? []) row.PropertyChanged += RowChanged;
            foreach (var row in e.OldItems?.OfType<T>() ?? []) row.PropertyChanged -= RowChanged;
            Changed?.Invoke();
        };
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke();
}
