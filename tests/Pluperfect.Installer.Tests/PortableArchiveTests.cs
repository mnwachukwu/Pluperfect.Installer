using System.Formats.Tar;
using System.IO.Compression;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class PortableArchiveTests
{
    private const UnixFileMode Run = (UnixFileMode)0b111_101_101;
    private const UnixFileMode Read = (UnixFileMode)0b110_100_100;

    private TempFolder _home = null!;

    [SetUp]
    public void SetUp() => _home = new TempFolder("archive").Make();

    [TearDown]
    public void TearDown() => _home.Dispose();

    [Test]
    public void EveryFileGoesUnderOneFolder_AndOnlyProgramsAreMarkedToRun()
    {
        _home.Save("app/lang/en.json", "{}");
        File.WriteAllBytes(_home["app/Gamé"], [0x7f, 0x45, 0x4c, 0x46, 1, 2]);
        string to = _home["Gamé-Portable.tar.gz"];

        int count = PortableArchive.Make(_home["app"], "Gamé-Portable", to);

        var entries = EntriesOf(to);
        Assert.Multiple(() =>
        {
            Assert.That(count, Is.EqualTo(2));
            Assert.That(entries.Select(e => (e.Name, e.Type, e.Mode)), Is.EqualTo(new[]
            {
                ("Gamé-Portable/", TarEntryType.Directory, Run),
                ("Gamé-Portable/lang/", TarEntryType.Directory, Run),
                ("Gamé-Portable/Gamé", TarEntryType.RegularFile, Run),
                ("Gamé-Portable/lang/en.json", TarEntryType.RegularFile, Read),
            }));
            Assert.That(entries[^1].Text, Is.EqualTo("{}"));
            Assert.That(File.Exists(to + ".part"), Is.False);
        });
    }

    [Test]
    public void OneFile_KeepsItsPermissionToRun_UnderTheNameGiven()
    {
        File.WriteAllBytes(_home["setup"], [0x7f, 0x45, 0x4c, 0x46, 1, 2]);
        string to = _home["sample-1.0.0-linux-x64-Setup.tar.gz"];

        Assert.That(PortableArchive.MakeOne(_home["setup"], "sample-Setup", to), Is.EqualTo(1));

        Assert.That(EntriesOf(to).Select(e => (e.Name, e.Type, e.Mode)), Is.EqualTo(new[] { ("sample-Setup", TarEntryType.RegularFile, Run) }));
    }

    [Test]
    public void AMacApp_HoldsTheProgram_ItsInfo_AndItsIcon()
    {
        string program = _home["Sample Setup"];
        File.WriteAllBytes(program, [0xcf, 0xfa, 0xed, 0xfe, 7, 0]);
        _home.Save("icon.icns", "icon");
        string to = _home["Sample.tar.gz"];

        int count = PortableArchive.MakeMacApp(program, "Sample Setup", "Sample Setup", "<plist/>", _home["icon.icns"], to);

        var entries = EntriesOf(to);
        Assert.Multiple(() =>
        {
            Assert.That(count, Is.EqualTo(3));
            Assert.That(entries.Select(e => (e.Name, e.Type, e.Mode)), Is.EqualTo(new[]
            {
                ("Sample Setup.app/", TarEntryType.Directory, Run),
                ("Sample Setup.app/Contents/", TarEntryType.Directory, Run),
                ("Sample Setup.app/Contents/MacOS/", TarEntryType.Directory, Run),
                ("Sample Setup.app/Contents/Resources/", TarEntryType.Directory, Run),
                ("Sample Setup.app/Contents/Info.plist", TarEntryType.RegularFile, Read),
                ("Sample Setup.app/Contents/Resources/AppIcon.icns", TarEntryType.RegularFile, Read),
                ("Sample Setup.app/Contents/MacOS/Sample Setup", TarEntryType.RegularFile, Run),
            }));
            Assert.That(entries[4].Text, Is.EqualTo("<plist/>"));
            Assert.That(entries[5].Text, Is.EqualTo("icon"));
        });
    }

    [Test]
    public void AMacAppWithNoIcon_HasNone()
    {
        File.WriteAllBytes(_home["Sample Setup"], [0xcf, 0xfa, 0xed, 0xfe, 7, 0]);

        int count = PortableArchive.MakeMacApp(_home["Sample Setup"], "Sample Setup", "Sample Setup", "<plist/>", null, _home["Sample.tar.gz"]);

        Assert.That(count, Is.EqualTo(2));
        Assert.That(EntriesOf(_home["Sample.tar.gz"]).Select(e => e.Name), Has.None.Contains("AppIcon"));
    }

    private static List<(string Name, TarEntryType Type, UnixFileMode Mode, string Text)> EntriesOf(string archive)
    {
        var entries = new List<(string Name, TarEntryType Type, UnixFileMode Mode, string Text)>();
        using var gzip = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            string text = entry.DataStream is null ? "" : new StreamReader(entry.DataStream).ReadToEnd();
            entries.Add((entry.Name, entry.EntryType, entry.Mode, text));
        }

        return entries;
    }
}
