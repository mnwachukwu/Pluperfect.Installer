using Pluperfect.Installer.Setup;

namespace Pluperfect.Installer.Tests.Setup;

[TestFixture]
public class QuietSetupTests
{
    private static readonly SetupInfo Quiet = SetupHome.Info with { AllowsQuiet = true };

    private SetupHome _home = null!;
    private CarriedRelease? _carried;
    private StringWriter _errors = null!;

    [SetUp]
    public void SetUp()
    {
        _home = new SetupHome().Carry("1.0.0", ("App.exe", "one"));
        _errors = new StringWriter();
    }

    [TearDown]
    public void TearDown()
    {
        _carried?.Dispose();
        _errors.Dispose();
        _home.Dispose();
    }

    private int Run(SetupInfo info, params string[] args)
    {
        _carried?.Dispose();
        (var setup, _carried) = _home.Open(info);
        return QuietSetup.Run(setup, SetupArguments.Parse(args), _errors);
    }

    [Test]
    public void AnAppThatDoesNotOfferIt_IsNotInstalled()
    {
        Assert.That(Run(SetupHome.Info, "--quiet"), Is.EqualTo(QuietSetup.Refused));
        Assert.That(Directory.Exists(_home.Paths.DefaultRoot), Is.False);
    }

    [Test]
    public void AnInstall_GoesInTheFolderGiven_WithTheShortcutsAskedFor_AndOpensWhenAsked()
    {
        int exit = Run(Quiet, "--quiet", "--folder", _home["D"], "--no-desktop-shortcut", "--open");

        Assert.That((exit, _errors.ToString()), Is.EqualTo((QuietSetup.Done, "")));
        Assert.That(File.Exists(Path.Combine(_home["D"], "Sample App", AppSetup.AppFolderName, "App.exe")), Is.True);
        Assert.That(_home.Desktop.Did[0], Is.EqualTo("shortcut Sample App to App.exe v1.0.0, menu True, desktop False"));
        Assert.That(_home.Desktop.Did[^1], Is.EqualTo("start App.exe"));
    }

    [Test]
    public void ThePartsGiven_AreTheOnesInstalled()
    {
        var info = Quiet with { Parts = [new SetupPart("docs", "Documentation"), new SetupPart("samples", "Samples", Selected: false)] };
        _home.Carry("1.0.0", info, ("App.exe", "one", null), ("docs/a.txt", "a", "docs"), ("samples/b.txt", "b", "samples"));

        Assert.That(Run(info, "--quiet", "--parts", "samples"), Is.EqualTo(QuietSetup.Done));

        string app = Path.Combine(_home.Paths.DefaultRoot, AppSetup.AppFolderName);
        Assert.That((File.Exists(Path.Combine(app, "docs/a.txt")), File.Exists(Path.Combine(app, "samples/b.txt"))), Is.EqualTo((false, true)));
    }

    [Test]
    public void APartTheAppDoesNotHave_IsRefused_NamingTheOnesItDoes()
    {
        var info = Quiet with { Parts = [new SetupPart("docs", "Documentation")] };
        _home.Carry("1.0.0", info, ("App.exe", "one", null), ("docs/a.txt", "a", "docs"));

        Assert.That(Run(info, "--quiet", "--parts", "docs,extras"), Is.EqualTo(QuietSetup.Refused));
        Assert.That(_errors.ToString(), Does.Contain("'extras'").And.Contain("docs"));
        Assert.That(Directory.Exists(_home.Paths.DefaultRoot), Is.False);
    }

    [Test]
    public void NoFileTypes_LeavesThemAlone()
    {
        var info = Quiet with { FileTypes = [new SetupFileType(".smp", "Sample")] };

        Assert.That(Run(info, "--quiet", "--no-file-types"), Is.EqualTo(QuietSetup.Done));
        Assert.That(_home.Desktop.Did, Has.None.StartsWith("file types"));
    }

    [Test]
    public void AnInstallSomewhereElse_IsRefused_WhileTheAppIsInstalled()
    {
        Run(Quiet, "--quiet");

        Assert.That(Run(Quiet, "--quiet", "--folder", _home["D"]), Is.EqualTo(QuietSetup.Refused));
        Assert.That(_errors.ToString(), Does.Contain(_home.Paths.DefaultRoot));
        Assert.That(Run(Quiet, "--quiet", "--folder", Path.GetDirectoryName(_home.Paths.DefaultRoot)!), Is.EqualTo(QuietSetup.Done));
    }

    [Test]
    public void AnUninstall_OfWhatIsNotInstalled_IsRefused() =>
        Assert.That(Run(Quiet, "--quiet", "--uninstall"), Is.EqualTo(QuietSetup.Refused));

    [Test]
    public void AnUninstall_RemovesTheApp()
    {
        Run(Quiet, "--quiet");

        Assert.That(Run(Quiet, "--quiet", "--uninstall"), Is.EqualTo(QuietSetup.Done));
        Assert.That(Directory.Exists(_home.Paths.DefaultRoot), Is.False);
    }

    [Test]
    public void AnOptionItDoesNotKnow_IsRefused_BeforeAnythingHappens()
    {
        Assert.That(Run(Quiet, "--quiet", "--silent"), Is.EqualTo(QuietSetup.Refused));
        Assert.That(_errors.ToString(), Does.Contain("--silent"));
        Assert.That(Directory.Exists(_home.Paths.DefaultRoot), Is.False);
    }
}
