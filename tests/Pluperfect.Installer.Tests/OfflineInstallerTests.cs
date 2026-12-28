using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class OfflineInstallerTests
{
    private static readonly SetupInfo Info = new("sample", "Sample App", "Pluperfect", "dev.pluperfect.sample");

    private static readonly byte[] Program = Encoding.UTF8.GetBytes("MZ a program");

    private TempFolder _home = null!;

    private string Installer => _home["Setup.exe"];

    [SetUp]
    public void SetUp() => _home = new TempFolder("offline").Make();

    [TearDown]
    public void TearDown() => _home.Dispose();

    private ReleaseInstaller InstallerFrom(IReleaseSource source) => new(_home["App"], _home["State"], _home["Kept"], source);

    /// <summary>Publishes an app, and returns what makes an offline installer of it. The first file is the app's program.</summary>
    private Func<ReleaseManifest> Publish(string platform, params (string Path, string Text)[] files)
    {
        foreach (var (path, text) in files) _home.Save(Path.Combine("dist", path), text);
        var carried = files.Select(f => CarriedFile.OnDisk(f.Path, _home[Path.Combine("dist", f.Path)])).ToList();
        return () => OfflineInstaller.Make(Program, Info, platform, "1.0.0", files[0].Path, carried, Installer);
    }

    [Test]
    public async Task AnInstallerMadeFromAPublishedFolder_InstallsIt()
    {
        string text = string.Concat(Enumerable.Repeat("a line\n", 20));
        Publish("win-x64", ("App.exe", "one"), ("copy.txt", "one"), ("empty.txt", ""), ("sheets/Gamé.txt", text))();

        using (var zip = ZipFile.OpenRead(Installer)) Assert.That(zip.Entries, Has.Count.EqualTo(5), "the settings, a manifest, and each content once");
        using var carried = CarriedRelease.In(Installer, "win-x64")!;
        var installer = InstallerFrom(carried);
        await installer.ApplyAsync(await installer.CheckAsync(carried.Manifest));

        Assert.That(CarriedRelease.ProgramSize(Installer), Is.EqualTo(Program.Length));
        Assert.That((installer.Installed!.Version, installer.Installed.Run), Is.EqualTo(("1.0.0", "App.exe")));
        string[] texts = [.. new[] { "App.exe", "copy.txt", "empty.txt", "sheets/Gamé.txt" }.Select(f => File.ReadAllText(Path.Combine(_home["App"], f)))];
        Assert.That(texts, Is.EqualTo(new[] { "one", "one", "", text }));
    }

    [Test]
    public void TheSettings_TravelWithTheInstaller()
    {
        var info = Info with
        {
            Accent = "#7C4DFF",
            Theme = "Dark",
            AllowsQuiet = true,
            Parts = [new SetupPart("docs", "Documentation")],
            Shortcuts = [new SetupShortcut("Sample App", "App.exe", Desktop: false)],
            FileTypes = [new SetupFileType(".smp", "Sample")],
            License = "The terms.",
            Icon = [1, 2, 3],
        };
        OfflineInstaller.Make(Program, info, "win-x64", "1.0.0", "App.exe", [CarriedFile.Made("App.exe", [1])], Installer);

        using var carried = CarriedRelease.In(Installer, "win-x64")!;

        var read = carried.Info;
        Assert.Multiple(() =>
        {
            Assert.That(read with { Parts = info.Parts, Shortcuts = info.Shortcuts, FileTypes = info.FileTypes, Icon = info.Icon }, Is.EqualTo(info));
            Assert.That(read.Parts, Is.EqualTo(info.Parts));
            Assert.That(read.Shortcuts, Is.EqualTo(info.Shortcuts));
            Assert.That(read.FileTypes, Is.EqualTo(info.FileTypes));
            Assert.That(read.Icon, Is.EqualTo(info.Icon));
        });
    }

    [Test]
    public void AnUninstaller_IsTheProgramAndTheSettings_WithoutTheRelease()
    {
        Publish("win-x64", ("App.exe", "one"))();

        OfflineInstaller.MakeUninstaller(Installer, _home["Uninstall.exe"]);

        using var carried = CarriedRelease.In(_home["Uninstall.exe"], "win-x64")!;
        Assert.That((carried.Info.Name, carried.HasRelease, CarriedRelease.ProgramSize(_home["Uninstall.exe"])), Is.EqualTo(("Sample App", false, (long)Program.Length)));
        Assert.Throws<InvalidDataException>(() => _ = carried.Manifest);
    }

    [Test]
    public void APartsFiles_AreListedWithIt_AndLeftOutWithoutIt()
    {
        OfflineInstaller.Make(Program, Info, "win-x64", "1.0.0", "App.exe",
            [CarriedFile.Made("App.exe", [1]), CarriedFile.Made("docs/a.txt", [2]) with { Part = "docs" }], Installer);

        using var carried = CarriedRelease.In(Installer, "win-x64")!;

        Assert.That(carried.Manifest.Files.Select(f => (f.Path, f.Part)), Is.EqualTo(new[] { ("App.exe", (string?)null), ("docs/a.txt", "docs") }));
        Assert.That(carried.Manifest.With([]).Files.Select(f => f.Path), Is.EqualTo(new[] { "App.exe" }));
    }

    [Test]
    public void AProgramThatIsOnlyInAPart_IsRefused() =>
        Assert.Throws<InvalidDataException>(() => OfflineInstaller.Make(Program, Info, "win-x64", "1.0.0", "App.exe",
            [CarriedFile.Made("App.exe", [1]) with { Part = "docs" }], Installer));

    [Test]
    public void AnInstallerThatCannotBeMade_LeavesTheLastOne()
    {
        Publish("win-x64", ("App.exe", "one"))();
        byte[] last = File.ReadAllBytes(Installer);

        Assert.Throws<InvalidDataException>(() => OfflineInstaller.Make(Program, Info, "win-x64", "1.0.0", "App.exe", [CarriedFile.Made("a.txt", [1])], Installer));

        Assert.That(File.ReadAllBytes(Installer), Is.EqualTo(last));
        Assert.That(Directory.GetFiles(_home.Path), Is.EqualTo(new[] { Installer }));
    }

    [Test]
    public void OffWindows_TheProgramsAreMarkedToRun()
    {
        var made = Publish("linux-x64", ("App.exe", "\u007fELF"), ("run.sh", "#!/bin/sh"), ("a.txt", "a"), ("b", ""))();

        Assert.That(made.Files.Where(f => f.Executable).Select(f => f.Path), Is.EqualTo(new[] { "App.exe", "run.sh" }));
    }

    [TestCase("")]
    [TestCase("a program")]
    [TestCase("a program whose last bytes only look like it: carried-after:0000009999")]
    public void AProgramAlone_CarriesNothing(string program)
    {
        File.WriteAllText(Installer, program);

        Assert.That(CarriedRelease.ProgramSize(Installer), Is.EqualTo(program.Length));
        Assert.That(CarriedRelease.In(Installer, "win-x64"), Is.Null);
    }

    [Test]
    public void AnInstallerForAnotherPlatform_IsRefused()
    {
        Publish("win-x64", ("App.exe", "one"))();

        using var carried = CarriedRelease.In(Installer, "linux-x64")!;

        Assert.Throws<InvalidDataException>(() => _ = carried.Manifest);
    }

    [Test]
    public void AManifestForAnotherApp_IsRefused()
    {
        Publish("win-x64", ("App.exe", "one"))();
        WriteManifest(ReadManifest() with { App = "other" });

        using var carried = CarriedRelease.In(Installer, "win-x64")!;

        Assert.Throws<InvalidDataException>(() => _ = carried.Manifest);
    }

    [Test]
    public async Task AFileThatDoesNotMatchItsFingerprint_InstallsNothing()
    {
        Publish("win-x64", ("App.exe", "one"), ("a.txt", "a"))();
        Tamper("files/a.txt", "b");
        using var carried = CarriedRelease.In(Installer, "win-x64")!;
        var installer = InstallerFrom(carried);
        var plan = await installer.CheckAsync(carried.Manifest);

        Assert.ThrowsAsync<InvalidDataException>(() => installer.ApplyAsync(plan));

        Assert.That((installer.Installed, Directory.Exists(_home["App"])), Is.EqualTo(((InstalledRelease?)null, false)));
    }

    [TestCase("../outside.txt")]
    [TestCase("a.txt\0")]
    [TestCase("CON")]
    public void AManifestThatWouldWriteOutsideTheApp_IsRefused(string path)
    {
        Publish("win-x64", ("App.exe", "one"))();
        var manifest = ReadManifest();
        WriteManifest(manifest with { Files = [.. manifest.Files, FakeSource.Listed(path, "x")] });

        using var carried = CarriedRelease.In(Installer, "win-x64")!;

        Assert.Throws<InvalidDataException>(() => _ = carried.Manifest);
    }

    private void Tamper(string entry, string text)
    {
        using var zip = ZipFile.Open(Installer, ZipArchiveMode.Update);
        zip.GetEntry(entry)!.Delete();
        using var into = zip.CreateEntry(entry).Open();
        into.Write(Encoding.UTF8.GetBytes(text));
    }

    private ReleaseManifest ReadManifest()
    {
        using var zip = ZipFile.OpenRead(Installer);
        using var from = zip.GetEntry("manifest.json")!.Open();
        return JsonSerializer.Deserialize<ReleaseManifest>(from, JsonSerializerOptions.Web)!;
    }

    private void WriteManifest(ReleaseManifest manifest) => Tamper("manifest.json", JsonSerializer.Serialize(manifest, JsonSerializerOptions.Web));
}
