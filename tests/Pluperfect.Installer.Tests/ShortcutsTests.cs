namespace Pluperfect.Installer.Tests;

[TestFixture]
public class ShortcutsTests
{
    private const string Name = "Sample Gamé";

    private TempFolder _home = null!;

    private string Menu => _home["menu"];
    private string Desktop => _home["desktop"];

    [SetUp]
    public void SetUp() => _home = new TempFolder("shortcuts").Make();

    [TearDown]
    public void TearDown() => _home.Dispose();

    private Shortcuts Shortcuts() => new(Menu, Desktop);

    private string Program(string name)
    {
        _home.Save(name, "");
        return _home[name];
    }

    [Test, Platform("Win")]
    public void OnWindows_TheyStartTheProgram_AndEachIsAChoice([Values] bool inMenu, [Values] bool onDesktop)
    {
        if (!OperatingSystem.IsWindows()) return;
        string program = Program("App.exe");

        Shortcuts().Create(Name, program, "", "", inMenu, onDesktop);

        foreach (var (folder, wanted) in new[] { (Menu, inMenu), (Desktop, onDesktop) })
        {
            string link = Path.Combine(folder, Name + ".lnk");
            Assert.That(File.Exists(link) ? Installer.Shortcuts.TargetOf(link) : null, Is.EqualTo(wanted ? program : null));
        }

        Shortcuts().Remove(Name, program);
        Assert.That(Directory.EnumerateFiles(_home.Path, "*.lnk", SearchOption.AllDirectories), Is.Empty);
    }

    [Test, Platform("Win")]
    public void OnWindows_AnotherProgramsShortcutOfTheSameName_IsLeftAlone()
    {
        if (!OperatingSystem.IsWindows()) return;
        string theirs = Program("Other.exe");
        Shortcuts().Create(Name, theirs, "", "", inMenu: true, onDesktop: false);

        Shortcuts().Create(Name, Program("App.exe"), "", "", inMenu: true, onDesktop: false);
        Shortcuts().Remove(Name, Program("App.exe"));

        Assert.That(Installer.Shortcuts.TargetOf(Path.Combine(Menu, Name + ".lnk")), Is.EqualTo(theirs));
    }

    [Test, Platform("Linux")]
    public void OnLinux_TheAppMenuEntry_QuotesTheProgram_AndNamesItsIconAndCategories()
    {
        string program = Program("the $app 100%");

        Shortcuts().Create(Name, program, "/icons/sample.png", "AudioVideo;Audio", inMenu: true, onDesktop: true);

        string entry = Directory.GetFiles(Menu, "*.desktop").Single();
        Assert.That(File.ReadAllLines(entry), Is.SupersetOf(new[]
        {
            "[Desktop Entry]", $"Name={Name}", "Icon=/icons/sample.png", "Categories=AudioVideo;Audio;", $"Exec=\"{_home.Path}/the \\\\$app 100%%\"",
        }));

        Shortcuts().Remove(Name, program);
        Assert.That(File.Exists(entry), Is.False);
    }
}
