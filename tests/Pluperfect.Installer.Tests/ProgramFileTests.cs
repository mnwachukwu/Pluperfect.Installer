using System.Diagnostics;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class ProgramFileTests
{
    private TempFolder _home = null!;

    private string Program => _home["App.exe"];
    private string Fresh => _home["fresh"];

    [SetUp]
    public void SetUp() => _home = new TempFolder("program").Make();

    [TearDown]
    public void TearDown() => _home.Dispose();

    [Test]
    public void Replace_PutsTheNewProgramInPlace_WithOrWithoutOneThere([Values] bool installed)
    {
        if (installed) File.WriteAllText(Program, "old");
        File.WriteAllText(Fresh, "new");

        ProgramFile.Replace(Fresh, Program, TimeSpan.Zero);

        Assert.That(File.ReadAllText(Program), Is.EqualTo("new"));
        Assert.That(Directory.GetFiles(_home.Path), Is.EqualTo(new[] { Program }));
        if (!OperatingSystem.IsWindows()) Assert.That(File.GetUnixFileMode(Program).HasFlag(UnixFileMode.UserExecute), Is.True);
    }

    [Test, Platform("Win")]
    public async Task Replace_LeavesARunningProgramAlone_AndWaitsForItToClose()
    {
        string ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        File.Copy(ping, Program);
        File.WriteAllText(Fresh, "new");
        using var running = Process.Start(new ProcessStartInfo(Program, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            Assert.That(() => ProgramFile.Replace(Fresh, Program, TimeSpan.Zero), Throws.InstanceOf<FileInUseException>());
            Assert.That(File.ReadAllBytes(Program), Is.EqualTo(File.ReadAllBytes(ping)));

            var replacing = Task.Run(() => ProgramFile.Replace(Fresh, Program, TimeSpan.FromSeconds(20)));
            running.Kill();
            await replacing;
        }
        finally
        {
            running.Kill();
            await running.WaitForExitAsync();
        }

        Assert.That(File.ReadAllText(Program), Is.EqualTo("new"));
        Assert.That(Directory.GetFiles(_home.Path), Is.EqualTo(new[] { Program }));
    }

    [Test]
    public void DeleteAfterExit_TakesTheFolderOnlyWhenNothingElseIsInIt([Values] bool holdsMore)
    {
        File.WriteAllText(Program, "program");
        string mine = _home["mine.txt"];
        if (holdsMore) File.WriteAllText(mine, "mine");

        ProgramFile.DeleteAfterExit(Program);

        Assert.That(() => File.Exists(Program), Is.False.After(20_000, 50));
        if (holdsMore) Assert.That(File.Exists(mine), Is.True);
        else Assert.That(() => Directory.Exists(_home.Path), Is.False.After(20_000, 50));
    }
}
