using Pluperfect.Installer.Setup;

namespace Pluperfect.Installer.Tests.Setup;

[TestFixture]
public class AppSetupTests
{
    private static readonly SetupInfo WithDocs = SetupHome.Info with
    {
        Parts = [new SetupPart("docs", "Documentation"), new SetupPart("samples", "Samples", Selected: false)],
        Shortcuts = [new SetupShortcut("Sample App", "App.exe"), new SetupShortcut("Manual", "docs/Manual.exe", Desktop: false)],
    };

    private static readonly SetupInfo WithTypes = SetupHome.Info with { FileTypes = [new SetupFileType(".smp", "Sample")] };

    private SetupHome _home = null!;
    private readonly List<IDisposable> _opened = [];

    private string Root => _home.Paths.DefaultRoot;
    private string Uninstaller => Path.Combine(Root, AppSetup.UninstallerName);
    private string AppFolder => Path.Combine(Root, AppSetup.AppFolderName);

    [SetUp]
    public void SetUp() => _home = new SetupHome().Carry("1.0.0", ("App.exe", "one"), ("lang/en.json", "{}"));

    [TearDown]
    public void TearDown()
    {
        foreach (var opened in _opened) opened.Dispose();
        _home.Dispose();
    }

    private AppSetup Open(string? program = null)
    {
        var (setup, carried) = _home.Open(program: program);
        if (carried is not null) _opened.Add(carried);
        return setup;
    }

    private static async Task<IReadOnlyList<string>> InstallAsync(AppSetup setup, bool inMenu = true, bool onDesktop = true, bool fileTypes = true,
                                                                  string language = "en", IReadOnlyList<string>? parts = null)
    {
        parts ??= setup.ChosenParts;
        return await setup.InstallAsync(await setup.CheckAsync(parts), new InstallChoices(inMenu, onDesktop, fileTypes, parts, language));
    }

    [Test]
    public async Task AnInstall_PutsTheAppAndTheUninstallerInTheirOwnFolder_AndTellsTheComputer()
    {
        var setup = Open();
        Assert.That((setup.Root, setup.IsStarted, setup.HasRelease), Is.EqualTo((Root, false, true)));

        await InstallAsync(setup, inMenu: true, onDesktop: false);

        using var uninstaller = CarriedRelease.In(Uninstaller, ReleaseManifest.ThisPlatform)!;
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(Path.Combine(AppFolder, "App.exe")), Is.EqualTo("one"));
            Assert.That(CarriedRelease.ProgramSize(Uninstaller), Is.EqualTo(SetupHome.ProgramBytes.Length), "the setup program");
            Assert.That((uninstaller.Info.Name, uninstaller.HasRelease), Is.EqualTo(("Sample App", false)), "with the app's settings and no release");
            Assert.That(_home.Desktop.Did, Is.EqualTo(new[]
            {
                "shortcut Sample App to App.exe v1.0.0, menu True, desktop False",
                "list " + AppSetup.UninstallerName + " v1.0.0, 5 bytes",
            }));
            Assert.That((setup.IsInstalled, setup.IsRemembered, setup.Language), Is.EqualTo((true, true, "en")));
        });
    }

    [Test]
    public void APickedFolder_GetsAFolderOfTheAppsOwn_UnlessItIsOne()
    {
        var setup = Open();

        setup.Choose(_home["D"]);
        Assert.That(setup.Root, Is.EqualTo(Path.Combine(_home["D"], "Sample App")));

        setup.Choose(Path.Combine(_home["D"], "Sample App"));
        Assert.That(setup.Root, Is.EqualTo(Path.Combine(_home["D"], "Sample App")));
    }

    [Test]
    public void AFixedAppFolder_CannotBeChosen()
    {
        var paths = _home.Paths with { App = _home["Applications/Sample App.app"] };
        using var carried = CarriedRelease.In(_home.Installer, ReleaseManifest.ThisPlatform)!;
        var setup = new AppSetup(SetupHome.Info, paths, _home.Desktop, _home.Installer, carried);

        Assert.That((setup.CanChooseFolder, setup.Location), Is.EqualTo((false, _home["Applications/Sample App.app"])));
        Assert.Throws<InvalidOperationException>(() => setup.Choose(_home["D"]));
    }

    [Test]
    public async Task TheNextInstaller_FindsTheInstallWhereverItWent_AndKeepsItsShortcuts()
    {
        var first = Open();
        first.Choose(_home["D"]);
        await InstallAsync(first, inMenu: false, onDesktop: true, language: "fr");
        _home.Carry("2.0.0", ("App.exe", "two"), ("lang/en.json", "{}"));
        _home.Desktop.Did.Clear();

        var next = Open();
        Assert.That((next.Root, next.Installed!.Version, next.Language), Is.EqualTo((first.Root, "1.0.0", "fr")));
        var plan = await next.CheckAsync([]);
        Assert.That(plan.Files.Select(f => f.Path), Is.EqualTo(new[] { "App.exe" }));
        await next.InstallAsync(plan, new InstallChoices(true, false, true, [], "es"));

        Assert.That(_home.Desktop.Did[0], Is.EqualTo("shortcut Sample App to App.exe v2.0.0, menu False, desktop True"));
        Assert.That(next.Language, Is.EqualTo("es"));
    }

    [Test]
    public async Task AShortcutTheNextVersionDropped_IsRemoved()
    {
        await InstallAsync(Open());
        _home.Carry("2.0.0", SetupHome.Info with { Shortcuts = [new SetupShortcut("Sample", "App.exe")] }, ("App.exe", "two", null));
        _home.Desktop.Did.Clear();

        await InstallAsync(Open());

        Assert.That(_home.Desktop.Did.Take(2), Is.EqualTo(new[]
        {
            "remove shortcut Sample App to App.exe",
            "shortcut Sample to App.exe v2.0.0, menu True, desktop True",
        }));
    }

    [Test]
    public async Task APartLeftOut_IsNotInstalled_NorAreItsShortcuts_AndIsRemembered()
    {
        _home.Carry("1.0.0", WithDocs, ("App.exe", "one", null), ("docs/Manual.exe", "manual", "docs"), ("samples/a.smp", "a", "samples"));
        var setup = Open();
        Assert.That(setup.ChosenParts, Is.EqualTo(new[] { "docs" }));

        await InstallAsync(setup, parts: ["samples"]);

        Assert.Multiple(() =>
        {
            Assert.That(Directory.GetFiles(AppFolder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(AppFolder, f).Replace('\\', '/')),
                Is.EquivalentTo(new[] { "App.exe", "samples/a.smp" }));
            Assert.That(_home.Desktop.Did, Has.None.StartsWith("shortcut Manual"));
            Assert.That(Open().ChosenParts, Is.EqualTo(new[] { "samples" }));
        });
    }

    [Test]
    public async Task APartChosenLater_IsAdded_AndOneLeftOutLater_IsTakenAway()
    {
        _home.Carry("1.0.0", WithDocs, ("App.exe", "one", null), ("docs/Manual.exe", "manual", "docs"), ("samples/a.smp", "a", "samples"));
        await InstallAsync(Open());
        _home.Desktop.Did.Clear();

        await InstallAsync(Open(), parts: ["samples"]);

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(Path.Combine(AppFolder, "samples/a.smp")), Is.True);
            Assert.That(File.Exists(Path.Combine(AppFolder, "docs/Manual.exe")), Is.False);
            Assert.That(_home.Desktop.Did, Has.Member("remove shortcut Manual to Manual.exe"));
        });
    }

    [Test]
    public async Task FileTypes_OpenTheApp_UnlessThePersonSaysNot_AndGoWithTheUninstall()
    {
        _home.Carry("1.0.0", WithTypes, ("App.exe", "one", null));
        var setup = Open();
        await InstallAsync(setup);
        Assert.That(_home.Desktop.Did, Has.Member("file types .smp open App.exe"));

        _home.Desktop.Did.Clear();
        setup.Uninstall();
        Assert.That(_home.Desktop.Did, Has.Member("file types .smp no longer open App.exe"));

        _home.Desktop.Did.Clear();
        await InstallAsync(Open(), fileTypes: false);
        Assert.That(_home.Desktop.Did, Has.None.StartsWith("file types"));
    }

    [Test]
    public async Task AnInstallThisComputerDoesNotRemember_IsFoundOnlyInItsFolder()
    {
        var setup = Open();
        await InstallAsync(setup);
        File.Delete(_home.Paths.Remembered);

        var next = Open();
        Assert.That((next.IsStarted, next.IsRemembered), Is.EqualTo((true, false)));
    }

    [Test]
    public async Task AnUninstall_TakesEverything_AndTheEmptyFolder()
    {
        var setup = Open();
        await InstallAsync(setup);
        _home.Desktop.Did.Clear();

        Assert.That(setup.Uninstall(), Is.Null);
        setup.Leave();

        Assert.That(_home.Desktop.Did, Is.EqualTo(new[] { "remove shortcut Sample App to App.exe", "unlist" }));
        Assert.That((Directory.Exists(Root), File.Exists(_home.Paths.Remembered)), Is.EqualTo((false, false)));
    }

    [Test]
    public async Task AnUninstall_LeavesWhatAPersonAdded_AndSaysWhere()
    {
        var setup = Open();
        await InstallAsync(setup);
        File.WriteAllText(Path.Combine(AppFolder, "mine.txt"), "mine");

        Assert.That(setup.Uninstall(), Is.EqualTo(Root));
        setup.Leave();

        Assert.That(Directory.GetFiles(Root, "*", SearchOption.AllDirectories), Is.EqualTo(new[] { Path.Combine(AppFolder, "mine.txt") }));
    }

    [Test]
    public async Task TheUninstaller_KnowsItsInstall_AndIsDeletedOnceItCloses()
    {
        await InstallAsync(Open());
        _home.Desktop.Did.Clear();

        var uninstaller = Open(program: Uninstaller);
        Assert.That((uninstaller.Root, uninstaller.HasRelease, uninstaller.IsInstalled), Is.EqualTo((Root, false, true)));
        uninstaller.Uninstall();
        uninstaller.Leave();

        Assert.That(_home.Desktop.Did, Is.EqualTo(new[] { "remove shortcut Sample App to App.exe", "unlist", $"delete {AppSetup.UninstallerName} after exit" }));
        Assert.That(File.Exists(Uninstaller), Is.True, "it is still running");
    }

    [Test]
    public async Task Open_StartsTheInstalledApp()
    {
        var setup = Open();
        await InstallAsync(setup);

        setup.Open();

        Assert.That(_home.Desktop.Did[^1], Is.EqualTo("start App.exe"));
    }
}
