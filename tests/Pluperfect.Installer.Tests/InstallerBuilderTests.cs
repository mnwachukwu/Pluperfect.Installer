using System.Formats.Tar;
using System.IO.Compression;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class InstallerBuilderTests
{
    private static readonly byte[] Icon = AppIconsTests.Png(256, 256);

    private static readonly InstallerProject Project = new()
    {
        App = new ProjectApp { Id = "sample", Name = "Sample App", Publisher = "Pluperfect", Identifier = "dev.pluperfect.sample" },
        Look = new ProjectLook { Icon = "icon.png" },
        License = "LICENSE",
        Files = [new ProjectSource { From = "docs", To = "docs", Part = "docs" }],
        Platforms = new Dictionary<string, ProjectPlatform>
        {
            ["win-x64"] = new() { Program = "App", Files = [new() { From = "win" }] },
            ["linux-x64"] = new() { Program = "App", Files = [new() { From = "linux" }] },
            ["osx-x64"] = new() { Program = "App", Files = [new() { From = "mac" }] },
        },
        Parts = [new SetupPart("docs", "Documentation")],
        Shortcuts = [new SetupShortcut("Sample App", "App")],
    };

    private TempFolder _home = null!;
    private readonly List<IDisposable> _opened = [];

    private string Setups => _home["setup"];

    [SetUp]
    public void SetUp()
    {
        _home = new TempFolder("builder").Make();
        _home.Save("win/App.exe", "MZ app");
        _home.Save("win/lang/en.json", "{}");
        _home.Save("linux/App", "\u007fELF app");
        _home.Save("mac/App", "mac app");
        _home.Save("docs/readme.txt", "read me");
        _home.Save("LICENSE", "The terms.");
        File.WriteAllBytes(_home["icon.png"], Icon);

        Directory.CreateDirectory(_home["setup/win-x64"]);
        File.WriteAllBytes(_home["setup/win-x64/" + InstallerBuilder.SetupProgramName("win-x64")], WindowsIconTests.Program());
        _home.Save("setup/linux-x64/" + InstallerBuilder.SetupProgramName("linux-x64"), "\u007fELF setup");
        _home.Save("setup/osx-x64/" + InstallerBuilder.SetupProgramName("osx-x64"), "mac setup");
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var opened in _opened) opened.Dispose();
        _opened.Clear();
        _home.Dispose();
    }

    private IReadOnlyList<string> Build(string platform, InstallerProject? project = null, string? version = null) =>
        InstallerBuilder.Build(project ?? Project, _home.Path, Setups, version, [platform]);

    private CarriedRelease Open(string program, string platform)
    {
        var carried = CarriedRelease.In(program, platform)!;
        _opened.Add(carried);
        return carried;
    }

    /// <summary>Unpacks an archive the builder made into a folder beside it.</summary>
    private static string Unpack(string archive)
    {
        string to = archive + ".unpacked";
        Directory.CreateDirectory(to);
        using var gzip = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress);
        TarFile.ExtractToDirectory(gzip, to, overwriteFiles: false);
        return to;
    }

    [Test]
    public void TheWindowsInstaller_IsTheSetupProgramWithTheAppsIcon_CarryingTheSettingsAndFiles()
    {
        var made = Build("win-x64");

        Assert.That(made, Is.EqualTo(new[] { _home[Path.Combine("dist", "sample-1.0.0-win-x64-Setup.exe")] }));
        var carried = Open(made[0], "win-x64");
        byte[] program = File.ReadAllBytes(made[0]).AsSpan(0, (int)CarriedRelease.ProgramSize(made[0])).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(program, Has.Length.EqualTo(WindowsIconTests.Program().Length));
            Assert.That(program.AsSpan().IndexOf(Icon), Is.GreaterThan(0), "the icon in place of the setup program's own");
            Assert.That((carried.Manifest.Run, carried.Manifest.Version), Is.EqualTo(("App.exe", "1.0.0")));
            Assert.That(carried.Manifest.Files.Select(f => (f.Path, f.Part)),
                Is.EqualTo(new[] { ("App.exe", null), ("docs/readme.txt", "docs"), ("lang/en.json", (string?)null) }));
            Assert.That((carried.Info.Name, carried.Info.Publisher, carried.Info.License), Is.EqualTo(("Sample App", "Pluperfect", "The terms.")));
            Assert.That(carried.Info.Icon, Is.EqualTo(Icon));
            Assert.That(carried.Info.Parts, Is.EqualTo(Project.Parts));
            Assert.That(carried.Info.Shortcuts, Is.EqualTo(new[] { new SetupShortcut("Sample App", "App.exe") }), "the program found as the file it is");
        });
    }

    [Test]
    public void TheVersionGiven_ReplacesTheProjects()
    {
        var made = Build("win-x64", version: "2.0.0-beta");

        Assert.That(Path.GetFileName(made[0]), Is.EqualTo("sample-2.0.0-beta-win-x64-Setup.exe"));
        Assert.That(Open(made[0], "win-x64").Manifest.Version, Is.EqualTo("2.0.0-beta"));
    }

    [Test]
    public void TheOutputsName_ComesFromTheProject_WhenItHasOne()
    {
        var made = Build("win-x64", Project with { Output = new ProjectOutput { Folder = "out", FileName = "Sample" } });

        Assert.That(made, Is.EqualTo(new[] { _home[Path.Combine("out", "Sample-1.0.0-win-x64-Setup.exe")] }));
    }

    [Test]
    public void TheLinuxInstaller_IsAnArchiveOfOneProgram()
    {
        var made = Build("linux-x64");

        Assert.That(made, Is.EqualTo(new[] { _home[Path.Combine("dist", "sample-1.0.0-linux-x64-Setup.tar.gz")] }));
        string setup = Path.Combine(Unpack(made[0]), "sample-Setup");
        var carried = Open(setup, "linux-x64");
        Assert.That(carried.Manifest.Files.Select(f => (f.Path, f.Executable)), Is.EqualTo(new[] { ("App", true), ("docs/readme.txt", false) }));
        Assert.That(carried.Manifest.Run, Is.EqualTo("App"));
    }

    [Test]
    public void TheMacInstaller_IsASetupApp_CarryingAnAppMadeOfTheFiles()
    {
        var made = Build("osx-x64");

        Assert.That(made, Is.EqualTo(new[] { _home[Path.Combine("dist", "sample-1.0.0-osx-x64-Setup.tar.gz")] }));
        string app = Path.Combine(Unpack(made[0]), "Sample App Setup.app");
        var carried = Open(Path.Combine(app, MacApp.Programs, "Sample App Setup"), "osx-x64");
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(Path.Combine(app, MacApp.Info)), Does.Contain("<string>dev.pluperfect.sample.setup</string>"));
            Assert.That(carried.Manifest.Files.Select(f => f.Path),
                Is.EqualTo(new[] { MacApp.Info, "Contents/MacOS/App", "Contents/MacOS/docs/readme.txt", MacApp.Icon }));
            Assert.That(carried.Manifest.Run, Is.EqualTo("Contents/MacOS/App"));
            Assert.That(carried.Info.Shortcuts.Single().Program, Is.EqualTo("Contents/MacOS/App"));
        });
    }

    [Test]
    public void AMacAppFolder_IsCarriedAsItIs_WithTheProgramItsPlistNames()
    {
        _home.Save("Sample.app/" + MacApp.Info, MacApp.Plist(MacApp.Template, "Sample", "Sample", "1.0.0", "dev.pluperfect.sample"));
        _home.Save("Sample.app/Contents/MacOS/Sample", "mac app");
        var project = Project with
        {
            Files = [],
            Parts = [],
            Shortcuts = [new SetupShortcut("Sample App", "Sample")],
            Platforms = new Dictionary<string, ProjectPlatform> { ["osx-x64"] = new() { Files = [new() { From = "Sample.app" }] } },
        };

        var plan = InstallerBuilder.Plan(project, _home.Path);

        Assert.That(plan.Problems, Is.Empty);
        var release = plan.Releases.Single();
        Assert.That((release.Run, release.Shortcuts.Single().Program), Is.EqualTo(("Contents/MacOS/Sample", "Contents/MacOS/Sample")));
        Assert.That(release.Files.Select(f => (f.Path, f.From)), Is.EquivalentTo(new[]
        {
            (MacApp.Info, Path.GetFullPath(_home["Sample.app/" + MacApp.Info])),
            ("Contents/MacOS/Sample", Path.GetFullPath(_home["Sample.app/Contents/MacOS/Sample"])),
        }));
    }

    [Test]
    public void AMacAppFolder_TakesTheFileTypes_IntoItsPlist()
    {
        _home.Save("Sample.app/" + MacApp.Info, MacApp.Plist(MacApp.Template, "Sample", "Sample", "1.0.0", "dev.pluperfect.sample"));
        _home.Save("Sample.app/Contents/MacOS/Sample", "mac app");
        var project = Project with
        {
            Files = [],
            Parts = [],
            Shortcuts = [],
            FileTypes = [new SetupFileType(".smp", "Sample")],
            Platforms = new Dictionary<string, ProjectPlatform> { ["osx-x64"] = new() { Files = [new() { From = "Sample.app" }] } },
        };

        var plist = InstallerBuilder.Plan(project, _home.Path).Releases.Single().Files.Single(f => f.Path == MacApp.Info);

        Assert.That(plist.From, Is.Null, "made rather than copied");
        Assert.That(System.Text.Encoding.UTF8.GetString(plist.Bytes.Span), Does.Contain("<string>smp</string>"));
    }

    private static IEnumerable<TestCaseData> Broken()
    {
        static TestCaseData Case(string name, Func<InstallerProject, InstallerProject> change, string problem) =>
            new TestCaseData(change, problem).SetName(name);

        yield return Case("AProgramNotAmongTheFiles", p => p with { Platforms = Only("win-x64", new() { Program = "Missing", Files = [new() { From = "win" }] }) },
            "On Windows, the program Missing is not among the files.");
        yield return Case("ASourceThatDoesNotExist", p => p with { Files = [.. p.Files, new ProjectSource { From = "nowhere" }] }, "nowhere does not exist.");
        yield return Case("TwoSourcesForOnePath", p => p with { Files = [.. p.Files, new ProjectSource { From = "win/lang", To = "lang" }] },
            "lang/en.json comes from both");
        yield return Case("AProgramInAPart", p => p with { Platforms = Only("win-x64", new() { Program = "App", Files = [new() { From = "win", Part = "docs" }] }) },
            "belongs to a part. It has to be in every install.");
        yield return Case("ALinuxProgramThatIsNotOne", p => p with { Platforms = Only("linux-x64", new() { Program = "readme.txt", Files = [new() { From = "docs" }] }) },
            "On Linux, readme.txt is not a Linux program.");
        yield return Case("AShortcutToNothing", p => p with { Shortcuts = [new SetupShortcut("Manual", "Manual")] },
            "the shortcut Manual's program Manual is not among the files.");
        yield return Case("AnIconThatIsNotAnIcon", p => p with { Look = new ProjectLook { Icon = "LICENSE" } }, "The icon is not a PNG.");
        yield return Case("AnIconThatDoesNotExist", p => p with { Look = new ProjectLook { Icon = "missing.png" } }, "The icon missing.png does not exist.");
        yield return Case("ALicenseThatDoesNotExist", p => p with { License = "missing.txt" }, "The license missing.txt does not exist.");
        yield return Case("AMacProgramInAFolder", p => p with { Platforms = Only("osx-x64", new() { Program = "docs/readme.txt", Files = [new() { From = "mac" }] }) },
            "has to be at the top of the app's folder");

        static Dictionary<string, ProjectPlatform> Only(string platform, ProjectPlatform settings) => new() { [platform] = settings };
    }

    [TestCaseSource(nameof(Broken))]
    public void AProblem_IsNamed_AndNothingIsMade(Func<InstallerProject, InstallerProject> change, string problem)
    {
        var project = change(Project);

        Assert.That(InstallerBuilder.Plan(project, _home.Path).Problems, Has.Some.Contains(problem));
        Assert.Throws<InvalidDataException>(() => InstallerBuilder.Build(project, _home.Path, Setups));
        Assert.That(Directory.Exists(_home["dist"]), Is.False);
    }

    [Test]
    public void APlatformTheProjectHasNot_IsAProblem() =>
        Assert.That(InstallerBuilder.Plan(Project with { Platforms = new Dictionary<string, ProjectPlatform> { ["win-x64"] = Project.Platforms["win-x64"] } },
            _home.Path, platforms: ["linux-x64"]).Problems, Is.EqualTo(new[] { "The project makes no installer for Linux." }));

    [Test]
    public void AMissingSetupProgram_SaysWhereItWasLookedFor()
    {
        File.Delete(_home["setup/linux-x64/" + InstallerBuilder.SetupProgramName("linux-x64")]);

        var missing = Assert.Throws<FileNotFoundException>(() => Build("linux-x64"));

        Assert.That(missing!.FileName, Is.EqualTo(Path.Combine(Setups, "linux-x64", InstallerBuilder.SetupProgramName("linux-x64"))));
    }
}
