namespace Pluperfect.Installer.Tests;

[TestFixture]
public class ReleaseInstallerTests
{
    private TempFolder _home = null!;
    private FakeSource _source = null!;

    private string App => _home["App"];
    private string State => _home["State"];
    private string Kept => _home["Kept"];

    [SetUp]
    public void SetUp()
    {
        _home = new TempFolder("release").Make();
        _source = new FakeSource();
    }

    [TearDown]
    public void TearDown() => _home.Dispose();

    private ReleaseInstaller Installer() => new(App, State, Kept, _source);

    private async Task<IReadOnlyList<string>> ApplyAsync(ReleaseManifest release, bool repair = false, IProgress<ReleaseProgress>? progress = null)
    {
        var installer = Installer();
        return await installer.ApplyAsync(await installer.CheckAsync(release, repair), progress);
    }

    /// <summary>Does something once, as the first file is put in.</summary>
    private sealed class AtTheStart(Action act) : IProgress<ReleaseProgress>
    {
        private int _done;

        public void Report(ReleaseProgress value)
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) act();
        }
    }

    private void Save(string path, string text) => _home.Save(Path.Combine("App", path), text);

    /// <summary>Every file in the app's folder and what it says, sorted.</summary>
    private string[] Files() =>
    [
        .. Directory.EnumerateFiles(App, "*", SearchOption.AllDirectories)
            .Select(f => $"{Path.GetRelativePath(App, f).Replace('\\', '/')}={File.ReadAllText(f)}").Order(StringComparer.Ordinal),
    ];

    // ── Uninstalling ─────────────────────────────────────────────────────────

    [Test]
    public async Task AnUninstall_DeletesWhatReleasesPutThere_AndNothingElse()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("assets/a.png", "a"), ("settings.json", "as shipped")));
        Save("assets/mine.png", "mine");
        Save("settings.json", "changed by hand");

        Assert.That(Installer().Uninstall(), Is.True);

        Assert.That(Files(), Is.EqualTo(new[] { "assets/mine.png=mine", "settings.json=changed by hand" }));
        Assert.That(Directory.Exists(State), Is.False);
    }

    [Test]
    public async Task AnUninstall_WithNothingOfAPersons_LeavesNoFolder()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("assets/a.png", "a")));

        Assert.That(Installer().Uninstall(), Is.False);
        Assert.That(Directory.Exists(App), Is.False);
    }

    // ── Installing and updating ──────────────────────────────────────────────

    [Test]
    public async Task AnInstall_PutsEveryFileInPlace()
    {
        var release = _source.Release("2026-12-19", ("Sample.exe", "one"), ("assets/tiles/a.png", "a"), ("empty.txt", ""));
        var installer = Installer();
        var plan = await installer.CheckAsync(release);
        Assert.That((plan.Size, plan.IsCurrent), Is.EqualTo((4L, false)));

        await installer.ApplyAsync(plan);

        Assert.That(Files(), Is.EqualTo(new[] { "Sample.exe=one", "assets/tiles/a.png=a", "empty.txt=" }));
        Assert.That(installer.Installed!.Run, Is.EqualTo("Sample.exe"));
        Assert.That(installer.Unfinished, Is.Null);
        Assert.That(Directory.Exists(Path.Combine(State, "unpacked")), Is.False);
        Assert.That((await installer.CheckAsync(release)).IsCurrent, Is.True);
    }

    [Test]
    public async Task AnUpdate_UnpacksOnlyWhatChanged_AndDeletesOnlyWhatAReleasePutThere()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("same.txt", "same"), ("gone/a.txt", "a"), ("shared/b.txt", "b")));
        Save("shared/mine.txt", "mine");
        Save("world/map1.json", "a map");
        _source.Asked.Clear();

        var kept = await ApplyAsync(_source.Release("2026-12-20", ("App.exe", "two"), ("same.txt", "same"), ("new.txt", "new")));

        Assert.That(_source.Asked, Is.EquivalentTo(new[] { "App.exe", "new.txt" }));
        Assert.That(Files(), Is.EqualTo(new[]
        {
            "App.exe=two", "new.txt=new", "same.txt=same", "shared/mine.txt=mine", "world/map1.json=a map",
        }));
        Assert.That(Directory.Exists(Path.Combine(App, "gone")), Is.False);
        Assert.That(kept, Is.Empty);
    }

    [Test]
    public async Task AFileThatBecomesAFolder_AndBack_IsReplaced()
    {
        var first = _source.Release("2026-12-19", ("App.exe", "one"), ("data", "a file"));
        await ApplyAsync(first);

        await ApplyAsync(_source.Release("2026-12-20", ("App.exe", "one"), ("data/inner.txt", "a folder")));
        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "data/inner.txt=a folder" }));

        await ApplyAsync(first);
        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "data=a file" }));
    }

    [Test]
    public async Task TheSameContentInTwoPlaces_IsUnpackedOnce()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("a.dll", "library"), ("sub/a.dll", "library")));

        Assert.That(_source.Asked, Has.Count.EqualTo(2));
        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "a.dll=library", "sub/a.dll=library" }));
    }

    // ── A person's files ─────────────────────────────────────────────────────

    [Test]
    public async Task APersonsFileInTheWay_IsMovedAside()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("lang/en.json", "ours"), ("old.txt", "ours")));
        Save("lang/en.json", "mine");
        Save("old.txt", "mine");
        Save("new.txt", "mine too");
        Save("maps/cave.json", "a map");

        var kept = await ApplyAsync(_source.Release("2026-12-20", ("App.exe", "one"), ("lang/en.json", "ours again"), ("new.txt", "ours"), ("maps", "a file")));

        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "lang/en.json=ours again", "maps=a file", "new.txt=ours", "old.txt=mine" }));
        Assert.That(kept.Select(Path.GetFileName), Is.EquivalentTo(new[] { "en.json", "new.txt", "maps" }));
        Assert.That(Directory.EnumerateFiles(Kept, "*", SearchOption.AllDirectories).Select(File.ReadAllText),
            Is.EquivalentTo(new[] { "mine", "mine too", "a map" }));
    }

    [Test]
    public async Task ARepair_FindsDamageThatLooksUntouched()
    {
        var release = _source.Release("2026-12-19", ("App.exe", "one"), ("a.png", "good"));
        await ApplyAsync(release);
        string damaged = Path.Combine(App, "a.png");
        var written = File.GetLastWriteTimeUtc(damaged);
        File.WriteAllText(damaged, "bad!");
        File.SetLastWriteTimeUtc(damaged, written);

        Assert.That((await Installer().CheckAsync(release)).IsCurrent, Is.True);
        Assert.That((await Installer().CheckAsync(release, repair: true)).Files.Single().Path, Is.EqualTo("a.png"));

        await ApplyAsync(release, repair: true);
        Assert.That(Files(), Does.Contain("a.png=good"));
    }

    // ── Interruptions ────────────────────────────────────────────────────────

    [Test]
    public async Task ADamagedFile_LeavesTheAppAsItWas()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("a.png", "old")));
        var second = _source.Release("2026-12-20", ("App.exe", "two"), ("a.png", "new"));
        _source.Damage("new", "bad");

        Assert.ThrowsAsync<InvalidDataException>(() => ApplyAsync(second));

        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "a.png=old" }));
        Assert.That(Installer().Installed!.Release, Is.EqualTo("2026-12-19"));
    }

    // A file where the kept folder should be stops the second release at b.txt, with a.txt already in place.
    private async Task<ReleaseManifest> StopPartwayAsync()
    {
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one")));
        Save("b.txt", "mine");
        File.WriteAllText(Kept, "");
        var second = _source.Release("2026-12-20", ("App.exe", "one"), ("a.txt", "a"), ("b.txt", "b"), ("c.txt", "c"));
        Assert.That(async () => await ApplyAsync(second), Throws.InstanceOf<IOException>());
        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "a.txt=a", "b.txt=mine" }));
        File.Delete(Kept);
        return second;
    }

    [Test]
    public async Task AnUpdateCutOffPartway_IsFinishedNextTime()
    {
        await StopPartwayAsync();

        var installer = Installer();
        await installer.ApplyAsync(await installer.CheckAsync(installer.Unfinished!));

        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "a.txt=a", "b.txt=b", "c.txt=c" }));
        Assert.That((installer.Installed!.Release, installer.Unfinished), Is.EqualTo(("2026-12-20", (ReleaseManifest?)null)));
    }

    [Test]
    public async Task AnUpdateCutOffPartway_ThenANewerOne_LeavesNothingOfTheFirst()
    {
        await StopPartwayAsync();

        var kept = await ApplyAsync(_source.Release("2026-12-21", ("App.exe", "three"), ("a.txt", "a, changed")));

        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=three", "a.txt=a, changed", "b.txt=mine" }));
        Assert.That(kept, Is.Empty);
    }

    // ── What differs by platform ─────────────────────────────────────────────

    [TestCase("App.exe")]
    [TestCase("Second.exe")]
    [TestCase("Dropped.exe")]
    public async Task WhileAnyOfItsProgramsIsOpen_NothingChanges(string open)
    {
        if (!OperatingSystem.IsWindows()) Assert.Ignore("Only on Windows can an open file stand in for a running program.");
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("a.txt", "a"), ("Second.exe", "one"), ("Dropped.exe", "one")));
        string[] before = Files();
        var second = _source.Release("2026-12-20", ("App.exe", "one"), ("a.txt", "b"), ("Second.exe", "two"));
        _source.Asked.Clear();

        using (File.Open(Path.Combine(App, open), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var refused = Assert.ThrowsAsync<FileInUseException>(() => ApplyAsync(second));
            Assert.That(refused!.Path, Is.EqualTo(open));
            Assert.That(Files(), Is.EqualTo(before));
            Assert.That(_source.Asked, Is.Empty, "It should refuse before unpacking anything.");
        }

        await ApplyAsync(second);
        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "Second.exe=two", "a.txt=b" }));
    }

    [Test]
    public async Task AProgramOpenedWhileUnpacking_ChangesNothing_AndWhatWasUnpackedIsKept()
    {
        if (!OperatingSystem.IsWindows()) Assert.Ignore("Only on Windows can an open file stand in for a running program.");
        await ApplyAsync(_source.Release("2026-12-19", ("App.exe", "one"), ("a.txt", "a"), ("Second.exe", "one")));
        string[] before = Files();
        var second = _source.Release("2026-12-20", ("App.exe", "one"), ("a.txt", "b"), ("Second.exe", "two"));

        FileStream? opened = null;
        var open = new AtTheStart(() => opened = File.Open(Path.Combine(App, "App.exe"), FileMode.Open, FileAccess.Read, FileShare.Read));
        Assert.ThrowsAsync<FileInUseException>(() => ApplyAsync(second, progress: open));
        Assert.That(Files(), Is.EqualTo(before));
        opened!.Dispose();

        _source.Asked.Clear();
        await ApplyAsync(second);
        Assert.That(Files(), Is.EqualTo(new[] { "App.exe=one", "Second.exe=two", "a.txt=b" }));
        Assert.That(_source.Asked, Is.Empty, "What was unpacked before the refusal should still be there.");
    }

    [Test]
    public async Task OffWindows_AProgramIsGivenPermissionToRun()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows has no permission to run.");
            return;
        }

        var release = _source.Release("2026-12-19", ("App", "one"));
        release = release with { Files = [release.Files[0] with { Executable = true }] };
        string program = Path.Combine(App, "App");

        await ApplyAsync(release);
        Assert.That(File.GetUnixFileMode(program).HasFlag(UnixFileMode.UserExecute), Is.True);

        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await ApplyAsync(release);
        Assert.That(File.GetUnixFileMode(program).HasFlag(UnixFileMode.UserExecute), Is.True);
    }
}
