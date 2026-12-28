using System.Text;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class InstallerProjectTests
{
    private static readonly InstallerProject Good = new()
    {
        App = new ProjectApp { Id = "sample", Name = "Sample App", Publisher = "Pluperfect", Identifier = "dev.pluperfect.sample" },
        Files = [new ProjectSource { From = "docs", To = "docs", Part = "docs" }],
        Platforms = new Dictionary<string, ProjectPlatform> { ["win-x64"] = new() { Program = "App", Files = [new() { From = "win" }] } },
        Parts = [new SetupPart("docs", "Documentation")],
        Shortcuts = [new SetupShortcut("Sample App", "App")],
        FileTypes = [new SetupFileType(".smp", "Sample")],
    };

    [Test]
    public void AProjectFile_IsRead_WithItsCommentsAndTrailingCommas()
    {
        const string json = """
            {
              // The app.
              "app": { "id": "sample", "name": "Sample App", "identifier": "dev.pluperfect.sample" },
              "platforms": { "linux-x64": { "program": "App", "files": [ { "from": "linux" } ] } },
              "parts": [ { "id": "docs", "name": "Documentation", "selected": false } ],
              "shortcuts": [ { "name": "Sample App", "program": "App", "desktop": false } ],
              "fileTypes": [ { "extension": ".smp", "description": "Sample" } ],
            }
            """;

        var project = InstallerProject.Read(Encoding.UTF8.GetBytes(json));

        Assert.Multiple(() =>
        {
            Assert.That((project.App.Id, project.App.Version, project.Look.Theme, project.Output.Folder), Is.EqualTo(("sample", "1.0.0", "Computer", "dist")));
            Assert.That(project.Platforms["linux-x64"].Files.Single().From, Is.EqualTo("linux"));
            Assert.That(project.Parts.Single(), Is.EqualTo(new SetupPart("docs", "Documentation", Selected: false)));
            Assert.That(project.Shortcuts.Single(), Is.EqualTo(new SetupShortcut("Sample App", "App", Desktop: false)));
            Assert.That(project.FileTypes.Single(), Is.EqualTo(new SetupFileType(".smp", "Sample")));
            Assert.That(project.FileName, Is.EqualTo("sample"));
            Assert.That(project.Problems(), Is.Empty);
        });
    }

    [TestCase("""{ "app": { "id": "sample" }, "platfroms": {} }""", TestName = "AFieldItDoesNotKnow_IsRefused")]
    [TestCase("""{ "parts": [ { "name": "Documentation" } ] }""", TestName = "APartWithNoId_IsRefused")]
    [TestCase("""{ "app": """, TestName = "AnUnfinishedFile_IsRefused")]
    [TestCase("null", TestName = "AnEmptyFile_IsRefused")]
    public void WhatIsNotAProject_IsRefused(string json) =>
        Assert.Throws<InvalidDataException>(() => InstallerProject.Read(Encoding.UTF8.GetBytes(json)));

    [Test]
    public void AProject_ReadsBackAsItWasSaved()
    {
        using var home = new TempFolder("project").Make();
        string path = home["Sample.installer"];

        Good.Save(path);

        Assert.That(InstallerProject.Load(path).ToJson(), Is.EqualTo(Good.ToJson()));
        Assert.That(Directory.GetFiles(home.Path), Is.EqualTo(new[] { path }));
    }

    [Test]
    public void AGoodProject_HasNoProblems() => Assert.That(Good.Problems(), Is.Empty);

    [Test]
    public void AMacAppFolder_NeedsNoProgram() =>
        Assert.That((Good with { Platforms = new Dictionary<string, ProjectPlatform> { ["osx-x64"] = new() { Files = [new() { From = "Sample.app" }] } } }).Problems(),
            Is.Empty);

    private static IEnumerable<TestCaseData> Broken()
    {
        static TestCaseData Case(string name, Func<InstallerProject, InstallerProject> change, string problem) =>
            new TestCaseData(change, problem).SetName(name);

        yield return Case("AnIdWithCapitalsOrSpaces", p => p with { App = p.App with { Id = "Sample App" } }, "The app's id");
        yield return Case("NoName", p => p with { App = p.App with { Name = " " } }, "The app needs a name.");
        yield return Case("AnIdentifierThatIsNotReverseDomain", p => p with { App = p.App with { Identifier = "sample" } }, "reverse-domain name");
        yield return Case("NoVersion", p => p with { App = p.App with { Version = "" } }, "The version");
        yield return Case("AnAccentThatIsNotAColor", p => p with { Look = new ProjectLook { Accent = "blue" } }, "The accent");
        yield return Case("AnUnknownTheme", p => p with { Look = new ProjectLook { Theme = "Blue" } }, "The theme");
        yield return Case("AFileNameWithASlash", p => p with { Output = new ProjectOutput { FileName = "a/b" } }, "cannot start a file name");
        yield return Case("NoPlatforms", p => p with { Platforms = new Dictionary<string, ProjectPlatform>() }, "at least one platform");
        yield return Case("AnUnknownPlatform", p => p with { Platforms = new Dictionary<string, ProjectPlatform> { ["win-arm64"] = new() { Program = "App" } } },
            "'win-arm64' is not a platform");
        yield return Case("NoProgram", p => p with { Platforms = new Dictionary<string, ProjectPlatform> { ["linux-x64"] = new() } },
            "Name the program that starts the app on Linux.");
        yield return Case("TwoPartsWithOneId", p => p with { Parts = [.. p.Parts, new SetupPart("docs", "Docs")] }, "Two parts have the id 'docs'.");
        yield return Case("APartIdWithCapitals", p => p with { Parts = [new SetupPart("Docs", "Docs")], Files = [] }, "The part id 'Docs'");
        yield return Case("AFileInAPartThereIsNoneOf", p => p with { Files = [new ProjectSource { From = "a", Part = "extras" }] }, "the part 'extras'");
        yield return Case("AFileWithNoPath", p => p with { Files = [new ProjectSource()] }, "has no path");
        yield return Case("AFolderOutsideTheApp", p => p with { Files = [new ProjectSource { From = "a", To = "../up" }] }, "not a folder inside the app's folder");
        yield return Case("AShortcutGoingNowhere", p => p with { Shortcuts = [new SetupShortcut("Sample App", "App", Menu: false, Desktop: false)] },
            "neither in the menu nor on the desktop");
        yield return Case("AShortcutWithNoProgram", p => p with { Shortcuts = [new SetupShortcut("Sample App", "")] }, "starts no program");
        yield return Case("AnExtensionWithNoDot", p => p with { FileTypes = [new SetupFileType("smp", "Sample")] }, "is not a file extension");
        yield return Case("AnExtensionTwice", p => p with { FileTypes = [.. p.FileTypes, new SetupFileType(".SMP", "Sample")] }, "is listed twice");
        yield return Case("AFileTypeWithNoDescription", p => p with { FileTypes = [new SetupFileType(".smp", "")] }, "need a description");
        yield return Case("AMimeTypeThatIsNotOne", p => p with { FileTypes = [new SetupFileType(".smp", "Sample", "sample")] }, "is not a MIME type");
    }

    [TestCaseSource(nameof(Broken))]
    public void AProblem_IsNamed(Func<InstallerProject, InstallerProject> change, string problem) =>
        Assert.That(change(Good).Problems(), Has.Some.Contains(problem));
}
