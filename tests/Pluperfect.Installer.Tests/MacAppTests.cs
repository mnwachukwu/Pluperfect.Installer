namespace Pluperfect.Installer.Tests;

[TestFixture]
public class MacAppTests
{
    private const string Name = "Sample & Gamé";

    private TempFolder _home = null!;

    private string App => _home[Name + ".app"];

    [SetUp]
    public void SetUp() => _home = new TempFolder("mac-app").Make();

    [TearDown]
    public void TearDown() => _home.Dispose();

    private string Program(string name)
    {
        _home.Save(name, "");
        return _home[name];
    }

    private void Add(string program) =>
        MacApp.AddStarter(_home.Path, Name, program, MacApp.Plist(MacApp.Template, MacApp.StarterProgram, Name, "1.0.0", "dev.example.sample"),
            new MemoryStream("icon"u8.ToArray()));

    [Test]
    public void ThePlist_NamesTheProgramTheAppAndItsVersion_Escaped()
    {
        string plist = MacApp.Plist(MacApp.Template, "run me", Name, "1.2.3", "dev.example.sample");

        Assert.That(plist, Does.Contain("<string>run me</string>")
            .And.Contain("<string>Sample &amp; Gamé</string>")
            .And.Contain("<string>1.2.3</string>")
            .And.Contain("<string>dev.example.sample</string>")
            .And.Not.Contain("@"));
    }

    [Test]
    public void AStarter_StartsTheProgram_AndGoesWithIt()
    {
        string program = Program("it's the app");

        Add(program);

        string starter = Path.Combine(App, MacApp.Programs, MacApp.StarterProgram);
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(Path.Combine(App, MacApp.Info)), Does.Contain($"<string>{MacApp.StarterProgram}</string>"));
            Assert.That(File.ReadAllText(Path.Combine(App, MacApp.Icon)), Is.EqualTo("icon"));
            Assert.That(File.ReadAllText(starter), Is.EqualTo($"#!/bin/sh\nexec '{program.Replace("'", @"'\''", StringComparison.Ordinal)}' \"$@\"\n"));
            Assert.That(MacApp.TargetOf(App), Is.EqualTo(program));
            if (!OperatingSystem.IsWindows()) Assert.That(File.GetUnixFileMode(starter), Is.EqualTo((UnixFileMode)0b111_101_101));
        });

        MacApp.RemoveStarter(_home.Path, Name, program);
        Assert.That(Directory.Exists(App), Is.False);
    }

    [Test]
    public void AnotherAppOfTheSameName_IsLeftAlone_UnlessItStartsAProgramThatIsGone()
    {
        string theirs = Program("other");
        Add(theirs);

        Add(Program("app"));
        MacApp.RemoveStarter(_home.Path, Name, Program("app"));
        Assert.That(MacApp.TargetOf(App), Is.EqualTo(theirs));

        File.Delete(theirs);
        Add(Program("app"));
        Assert.That(MacApp.TargetOf(App), Is.EqualTo(Program("app")));

        Directory.Delete(App, recursive: true);
        Directory.CreateDirectory(Path.Combine(App, MacApp.Programs));
        Add(Program("app"));
        Assert.That(Directory.EnumerateFiles(App, "*", SearchOption.AllDirectories), Is.Empty);
    }
}
