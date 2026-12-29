using Pluperfect.Installer.Setup;
using System.Text;

namespace Pluperfect.Installer.Tests.Setup;

/// <summary>A computer with nothing installed: an installer that carries an app, and folders for the install.</summary>
internal sealed class SetupHome : IDisposable
{
    public static readonly SetupInfo Info = new("sample", "Sample App", "Pluperfect", "dev.pluperfect.sample")
    {
        Shortcuts = [new SetupShortcut("Sample App", "App.exe")],
    };

    private readonly TempFolder _home = new TempFolder("setup").Make();

    private int _carried;

    public SetupHome() => Paths = new SetupPaths(_home[Path.Combine("Programs", "Sample App")], _home[Path.Combine("remembered", "sample.json")]);

    public SetupPaths Paths { get; }

    public FakeDesktop Desktop { get; } = new();

    /// <summary>The installer last carried. Each is a new file, since Windows cannot replace one that is open.</summary>
    public string Installer => _home[$"Sample-Setup-{_carried}.exe"];

    public const string ProgramBytes = "MZ the setup program";

    public string this[string relative] => _home[relative];

    /// <summary>Makes the installer carry these files, in every install. The first is the app's program.</summary>
    public SetupHome Carry(string version, params (string Path, string Text)[] files) =>
        Carry(version, Info, [.. files.Select(f => (f.Path, f.Text, (string?)null))]);

    /// <summary>Makes the installer carry <paramref name="info"/> and these files, each in a part or in every install. The first is the app's program.</summary>
    public SetupHome Carry(string version, SetupInfo info, params (string Path, string Text, string? Part)[] files)
    {
        var carried = files.Select(f => CarriedFile.Made(f.Path, Encoding.UTF8.GetBytes(f.Text)) with { Part = f.Part }).ToList();
        _carried++;
        OfflineInstaller.Make(Encoding.UTF8.GetBytes(ProgramBytes), info, ReleaseManifest.ThisPlatform, version, files[0].Path, carried, Installer);
        return this;
    }

    /// <summary>The installer as it opens, run from <paramref name="program"/>, or from the installer this home made.</summary>
    public (AppSetup Setup, CarriedRelease? Carried) Open(SetupInfo? info = null, string? program = null)
    {
        program ??= Installer;
        var carried = CarriedRelease.In(program, ReleaseManifest.ThisPlatform);
        return (new AppSetup(info ?? carried?.Info ?? Info, Paths, Desktop, program, carried), carried);
    }

    public void Dispose() => _home.Dispose();
}

internal sealed class FakeDesktop : IDesktop
{
    public readonly List<string> Did = [];

    public void Start(string program, params string[] arguments) => Did.Add($"start {Path.GetFileName(program)}");

    public void AddShortcut(string root, string name, string program, bool isApp, string uninstaller, string version, bool inMenu, bool onDesktop) =>
        Did.Add($"shortcut {name} to {Path.GetFileName(program)} v{version}, menu {inMenu}, desktop {onDesktop}");

    public void RemoveShortcut(string root, string name, string program) => Did.Add($"remove shortcut {name} to {Path.GetFileName(program)}");

    public void AddFileTypes(string root, IReadOnlyList<SetupFileType> types, string program, string uninstaller) =>
        Did.Add($"file types {string.Join(" ", types.Select(t => t.Extension))} open {Path.GetFileName(program)}");

    public void RemoveFileTypes(IReadOnlyList<SetupFileType> types, string program) =>
        Did.Add($"file types {string.Join(" ", types.Select(t => t.Extension))} no longer open {Path.GetFileName(program)}");

    public void List(string uninstaller, string version, long size) => Did.Add($"list {Path.GetFileName(uninstaller)} v{version}, {size} bytes");

    public void Unlist(string root) => Did.Add("unlist");

    public void DeleteAfterExit(string program) => Did.Add($"delete {Path.GetFileName(program)} after exit");
}
