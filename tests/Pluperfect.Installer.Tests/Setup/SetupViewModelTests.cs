using Pluperfect.Installer.Setup;
using Pluperfect.Installer.Setup.Localization;
using Pluperfect.Installer.Setup.ViewModels;

namespace Pluperfect.Installer.Tests.Setup;

[TestFixture]
public class SetupViewModelTests
{
    private static readonly SetupInfo WithParts = SetupHome.Info with
    {
        Parts = [new SetupPart("docs", "Documentation", "The manual"), new SetupPart("samples", "Samples", Selected: false)],
    };

    private SetupHome _home = null!;
    private readonly List<IDisposable> _opened = [];

    [SetUp]
    public void SetUp()
    {
        SetupStrings.Use("en");
        _home = new SetupHome().Carry("1.0.0", ("App.exe", "one"));
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var opened in _opened) opened.Dispose();
        _opened.Clear();
        SetupStrings.Use("en");
        _home.Dispose();
    }

    private async Task<SetupViewModel> OpenAsync(SetupInfo? info = null, bool askToUninstall = false)
    {
        var (setup, carried) = _home.Open(info);
        if (carried is not null) _opened.Add(carried);
        return await OpenAsync(setup, askToUninstall);
    }

    private async Task<SetupViewModel> OpenAsync(ISetup setup, bool askToUninstall = false)
    {
        var window = new SetupViewModel(setup, askToUninstall);
        _opened.Add(window);
        await window.OpenAsync();
        return window;
    }

    [Test]
    public async Task AFirstInstall_ShowsTheLicenseFirst()
    {
        var window = await OpenAsync(SetupHome.Info with { License = "The terms." });
        Assert.That((window.Page, window.MainLabel, window.License), Is.EqualTo((SetupPage.License, "Continue", "The terms.")));

        await window.MainCommand.ExecuteAsync(null);

        Assert.That((window.Page, window.MainLabel, window.Message), Is.EqualTo((SetupPage.Install, "Install", "Ready to install")));
    }

    [Test]
    public async Task AnInstall_EndsOnTheInstalledPage_OrOpensTheApp()
    {
        var window = await OpenAsync();
        bool closed = false;
        window.Close = () => closed = true;

        await window.MainCommand.ExecuteAsync(null);

        Assert.That((window.Page, window.Message, closed), Is.EqualTo((SetupPage.Installed, "Sample App is installed.", false)));
    }

    [Test]
    public async Task OpenWhenFinished_OpensTheAppAndCloses()
    {
        var window = await OpenAsync(SetupHome.Info with { OffersOpenWhenFinished = true });
        bool closed = false;
        window.Close = () => closed = true;
        Assert.That(window.CanOpenWhenFinished, Is.True);

        await window.MainCommand.ExecuteAsync(null);

        Assert.That((closed, _home.Desktop.Did[^1]), Is.EqualTo((true, "start App.exe")));
    }

    [Test]
    public async Task TheLicense_IsNotShownAgain_ForAnUpdate()
    {
        var first = await OpenAsync();
        await first.MainCommand.ExecuteAsync(null);
        _home.Carry("2.0.0", ("App.exe", "two"));

        var update = await OpenAsync(SetupHome.Info with { License = "The terms." });

        Assert.That((update.Page, update.MainLabel, update.Byline), Is.EqualTo((SetupPage.Update, "Update", "v1.0.0 → v2.0.0 · Pluperfect")));
    }

    [Test]
    public async Task ChangingTheLanguage_SaysEverythingAgainInIt()
    {
        var window = await OpenAsync();

        window.Language = SetupStrings.Languages.Single(l => l.Code == "es");

        Assert.That((window.Message, window.MainLabel, window.Title), Is.EqualTo(("Todo listo para instalar", "Instalar", "Instalación de Sample App")));
    }

    [Test]
    public async Task AnInstallerThatCannotSayWhatItInstalls_SaysItIsDamaged_UnderAPlainName()
    {
        var window = await OpenAsync(new PreviewSetup(new SetupInfo("setup", "", "", "dev.pluperfect.installer.setup"), null));

        Assert.That((window.Page, window.Message, window.Title, window.AppName),
            Is.EqualTo((SetupPage.Problem, SetupStrings.Get(SetupStrings.Problem_DamagedInstaller), "Installer", "Installer")));
    }

    [Test]
    public async Task TheUninstaller_AsksFirst_AndCancellingGoesBack()
    {
        var first = await OpenAsync();
        await first.MainCommand.ExecuteAsync(null);

        var window = await OpenAsync(askToUninstall: true);
        Assert.That((window.Page, window.MainLabel), Is.EqualTo((SetupPage.AskUninstall, "Uninstall")));

        await window.CancelCommand.ExecuteAsync(null);
        Assert.That(window.Page, Is.EqualTo(SetupPage.Installed));

        window.UninstallCommand.Execute(null);
        await window.MainCommand.ExecuteAsync(null);
        Assert.That((window.Page, window.Message), Is.EqualTo((SetupPage.Uninstalled, "Sample App is uninstalled.")));
    }

    [Test]
    public async Task Parts_AreOffered_WithTheirSizes_AsTheyStartChosen()
    {
        _home.Carry("1.0.0", WithParts, ("App.exe", "one", null), ("docs/a.txt", "manual", "docs"), ("samples/b.txt", "b", "samples"));

        var window = await OpenAsync();

        Assert.That(window.ShowsParts, Is.True);
        Assert.That(window.Parts.Select(p => (p.Id, p.IsChosen, p.HasDescription)), Is.EqualTo(new[] { ("docs", true, true), ("samples", false, false) }));
        Assert.That(window.Parts[0].Size, Does.EndWith(" MB"));
    }

    [Test]
    public async Task ChangingAPart_OnceInstalled_OffersToApply_AndApplyingInstallsIt()
    {
        _home.Carry("1.0.0", WithParts, ("App.exe", "one", null), ("docs/a.txt", "manual", "docs"), ("samples/b.txt", "b", "samples"));
        var window = await OpenAsync();
        await window.MainCommand.ExecuteAsync(null);
        Assert.That(window.MainLabel, Is.EqualTo("Open"));

        window.Parts[1].IsChosen = true;
        Assert.That((window.Page, window.MainLabel, window.Message), Is.EqualTo((SetupPage.Installed, "Apply", "Your changes are ready to apply.")));

        await window.MainCommand.ExecuteAsync(null);

        Assert.That((window.Page, window.MainLabel), Is.EqualTo((SetupPage.Installed, "Open")));
        Assert.That(File.Exists(Path.Combine(_home.Paths.DefaultRoot, AppSetup.AppFolderName, "samples/b.txt")), Is.True);
    }

    [Test]
    public async Task ShortcutAndFileTypeChoices_ShowOnlyWhatTheAppHas()
    {
        var bare = await OpenAsync(SetupHome.Info with { Shortcuts = [] });
        Assert.That((bare.ShowsMenuShortcut, bare.ShowsDesktopShortcut, bare.ShowsFileTypes), Is.EqualTo((false, false, false)));

        var typed = await OpenAsync(SetupHome.Info with { FileTypes = [new SetupFileType(".smp", "Sample"), new SetupFileType(".smpx", "Sample")] });
        Assert.That(typed.ShowsMenuShortcut, Is.True);
        Assert.That(typed.ShowsFileTypes, Is.EqualTo(!OperatingSystem.IsMacOS()));
        Assert.That(typed.FileTypesLabel, Is.EqualTo("Open .smp, .smpx files with Sample App"));
    }

    [Test]
    public void APreview_ShowsAPage_WithoutDoingItsWork()
    {
        var release = new ReleaseManifest("sample", ReleaseManifest.ThisPlatform, "2026-12-28", "1.0.0", "App.exe", [FakeSource.Listed("App.exe", "one")]);
        var window = new SetupViewModel(new PreviewSetup(SetupHome.Info, release));
        _opened.Add(window);

        window.Preview(SetupPage.Working);
        Assert.That((window.Page, window.IsBusy, window.Percent), Is.EqualTo((SetupPage.Working, true, 40.0)));

        window.Preview(SetupPage.Installed);
        Assert.That((window.Page, window.MainLabel, window.FolderLabel, window.Message),
            Is.EqualTo((SetupPage.Installed, "Open", "Installed in", "Sample App is installed.")));
        Assert.That(_home.Desktop.Did, Is.Empty);
    }
}
