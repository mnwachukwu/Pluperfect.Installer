using Pluperfect.Installer.Setup;

namespace Pluperfect.Installer.Tests.Setup;

[TestFixture]
public class SetupArgumentsTests
{
    [Test]
    public void NoArguments_OpenTheWindow_WithBothShortcutsAndTheFileTypes()
    {
        var parsed = SetupArguments.Parse([]);

        Assert.That(parsed, Is.EqualTo(new SetupArguments()));
        Assert.That((parsed.Quiet, parsed.MenuShortcut, parsed.DesktopShortcut, parsed.FileTypes, parsed.Parts, parsed.Problem),
            Is.EqualTo((false, true, true, true, (IReadOnlyList<string>?)null, (string?)null)));
    }

    [Test]
    public void EveryOption_IsRead()
    {
        var parsed = SetupArguments.Parse(["--quiet", "--folder", @"D:\Apps", "--no-menu-shortcut", "--no-desktop-shortcut", "--no-file-types", "--open"]);

        Assert.That(parsed, Is.EqualTo(new SetupArguments
        {
            Quiet = true, Folder = @"D:\Apps", MenuShortcut = false, DesktopShortcut = false, FileTypes = false, Open = true,
        }));
    }

    [Test]
    public void AFolder_CanFollowAnEqualsSign() =>
        Assert.That(SetupArguments.Parse(["--folder=/opt/my apps"]).Folder, Is.EqualTo("/opt/my apps"));

    [TestCase("--parts", "docs, samples")]
    [TestCase("--parts=docs,samples", null)]
    public void Parts_AreSeparatedByCommas(string option, string? value) =>
        Assert.That(SetupArguments.Parse(value is null ? [option] : [option, value]).Parts, Is.EqualTo(new[] { "docs", "samples" }));

    [Test]
    public void NoParts_AfterTheOption_IsAnEmptyChoice() =>
        Assert.That(SetupArguments.Parse(["--parts="]).Parts, Is.Empty);

    [Test]
    public void TheUninstaller_IsAskedToUninstall() =>
        Assert.That(SetupArguments.Parse(["--uninstall", "--quiet"]), Is.EqualTo(new SetupArguments { Uninstall = true, Quiet = true }));

    [TestCase("--folder")]
    [TestCase("--folder=")]
    public void AFolderOptionWithNoFolder_IsAProblem(string arg) =>
        Assert.That(SetupArguments.Parse([arg]).Problem, Does.Contain("--folder"));

    [Test]
    public void APartsOptionWithNothingAfterIt_IsAProblem() =>
        Assert.That(SetupArguments.Parse(["--parts"]).Problem, Does.Contain("--parts"));

    [Test]
    public void AnUnknownOption_IsAProblem_NamingIt() =>
        Assert.That(SetupArguments.Parse(["--silent"]).Problem, Does.Contain("--silent"));

    [Test]
    public void TheNumberMacOSOncePassed_IsIgnored() =>
        Assert.That(SetupArguments.Parse(["-psn_0_12345"]), Is.EqualTo(new SetupArguments()));
}
