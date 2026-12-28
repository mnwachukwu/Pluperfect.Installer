using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Pluperfect.Installer;

/// <summary>What it takes to turn the app's folder into a release: files to put in place, and files an earlier release put there that this one does not have.</summary>
public sealed record ReleasePlan(ReleaseManifest Manifest, IReadOnlyList<ReleaseFile> Files, IReadOnlyList<string> Removed)
{
    /// <summary>The bytes to unpack, counting files with the same content once.</summary>
    public long Size => Files.DistinctBy(f => f.Sha256).Sum(f => f.Size);

    /// <summary>Whether the folder already holds the release.</summary>
    public bool IsCurrent => Files.Count == 0 && Removed.Count == 0;
}

/// <summary>How far a check or an install has got, in bytes.</summary>
public readonly record struct ReleaseProgress(long Done, long Total);

/// <summary>A file a release put in the app's folder, and when, so an untouched one need not be read again.</summary>
public sealed record InstalledFile(string Path, long Size, string Sha256, DateTime WrittenUtc);

/// <summary>The release in the app's folder.</summary>
public sealed record InstalledRelease(string Release, string Version, string Run, IReadOnlyList<InstalledFile> Files);

/// <summary>The drive does not have room for the release.</summary>
public sealed class NotEnoughSpaceException(long needed, long free) : IOException($"{needed} bytes are needed and {free} are free.")
{
    public long Needed => needed;
    public long Free => free;
}

/// <summary>A program has one of the app's files open, so none of them were changed.</summary>
public sealed class FileInUseException(string path, Exception cause) : IOException($"'{path}' is in use.", cause)
{
    /// <summary>The file, as its release lists it.</summary>
    public string Path => path;
}

/// <summary>
/// Installs, updates, and repairs an app in <paramref name="folder"/>. It deletes only files a release put there, and moves a
/// person's file that is in a release's way to <paramref name="keptFolder"/>. <paramref name="stateFolder"/> holds its records
/// and unpacked files, outside the app's folder and on the same drive.
/// </summary>
public sealed class ReleaseInstaller(string folder, string stateFolder, string keptFolder, IReleaseSource source)
{
    private const string InstalledName = "installed.json";
    private const string UpdatingName = "updating.json";
    private const int FetchesAtOnce = 4;
    private const int ReadsAtOnce = 4;

    private readonly string _folder = Path.GetFullPath(folder);
    private readonly string _unpacked = Path.Combine(stateFolder, "unpacked");

    /// <summary>Whether a folder holds the records of an install, finished or not.</summary>
    public static bool HasRecords(string stateFolder) =>
        File.Exists(Path.Combine(stateFolder, InstalledName)) || File.Exists(Path.Combine(stateFolder, UpdatingName));

    /// <summary>The release in the folder, or null before the first install. With <see cref="Unfinished"/> set, the folder is partway to another.</summary>
    public InstalledRelease? Installed => ReadState<InstalledRelease>(InstalledName);

    /// <summary>A release cut off while its files were going in place. They are all unpacked, so applying it again finishes it.</summary>
    public ReleaseManifest? Unfinished => ReadState<ReleaseManifest>(UpdatingName);

    /// <summary>Compares the folder with a release. A repair reads every file; otherwise one unchanged since it was installed is trusted.</summary>
    public async Task<ReleasePlan> CheckAsync(ReleaseManifest wanted, bool repair = false,
                                              IProgress<ReleaseProgress>? progress = null, CancellationToken cancel = default)
    {
        var records = (Installed?.Files ?? []).ToLookup(f => f.Path, PathComparison.Comparer);
        var ours = FromReleases();
        var needed = new ConcurrentDictionary<ReleaseFile, bool>();
        var counter = new Counter(progress, wanted.Files.Sum(f => f.Size));
        await Parallel.ForEachAsync(wanted.Files, Limit(ReadsAtOnce, cancel), async (file, token) =>
        {
            // Off Windows, a program that lost its permission to run is as broken as one with the wrong bytes.
            var place = new FileInfo(PlaceOf(file.Path));
            bool trusted = !repair && records[file.Path].Any(r => r.Sha256 == file.Sha256 && IsUntouched(r));
            bool same = trusted || (place.Exists && place.Length == file.Size
                                    && await FingerprintAsync(place.FullName, token).ConfigureAwait(false) == file.Sha256);
            bool runs = OperatingSystem.IsWindows() || !file.Executable || !place.Exists
                        || place.UnixFileMode.HasFlag(UnixFileMode.UserExecute);
            if (!same || !runs) needed[file] = true;
            counter.Add(file.Size);
        }).ConfigureAwait(false);

        var shipped = wanted.Files.Select(f => f.Path).ToHashSet(PathComparison.Comparer);
        return new ReleasePlan(wanted,
            [.. wanted.Files.Where(needed.ContainsKey)],
            [.. ours.Select(g => g.Key).Where(p => !shipped.Contains(p) && File.Exists(PlaceOf(p)))]);
    }

    /// <summary>Unpacks everything first, then puts it in place, so a damaged installer leaves the app as it was. Returns where any of a person's files went.</summary>
    public async Task<IReadOnlyList<string>> ApplyAsync(ReleasePlan plan, IProgress<ReleaseProgress>? progress = null,
                                                        CancellationToken cancel = default)
    {
        RequireClosed(Touched(plan));
        RequireSpace(plan);
        Directory.CreateDirectory(_unpacked);
        var missing = Missing(plan);

        var counter = new Counter(progress, plan.Size);
        counter.Add(plan.Size - missing.Sum(f => f.Size));
        await Parallel.ForEachAsync(missing, Limit(FetchesAtOnce, cancel), async (file, token) =>
            await source.FetchAsync(file, UnpackedOf(file), counter.Add, token).ConfigureAwait(false)).ConfigureAwait(false);

        return await Task.Run(() => PutInPlace(plan), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Deletes what releases put in the app's folder, then the records. Returns whether a person's files are still there.</summary>
    public bool Uninstall()
    {
        var ours = FromReleases();
        var untouched = (Installed?.Files ?? []).Where(IsUntouched).Select(f => f.Path).ToHashSet(PathComparison.Comparer);
        var paths = ours.Select(g => g.Key).Where(p => File.Exists(PlaceOf(p))).ToList();
        RequireClosed(paths);
        foreach (string path in paths.Where(p => untouched.Contains(p) || IsOurs(p, ours)))
        {
            File.Delete(PlaceOf(path));
            DeleteEmptyFoldersAbove(PlaceOf(path));
        }

        if (Directory.Exists(stateFolder)) Directory.Delete(stateFolder, recursive: true);
        if (!Directory.Exists(_folder)) return false;
        if (Directory.EnumerateFileSystemEntries(_folder).Any()) return true;
        Directory.Delete(_folder);
        return false;
    }

    /// <summary>Throws when the drive does not have room for what is left to unpack.</summary>
    public void RequireSpace(ReleasePlan plan)
    {
        long needed = Missing(plan).Sum(f => f.Size);
        string place = Path.GetFullPath(stateFolder);
        while (!Directory.Exists(place) && Path.GetDirectoryName(place) is { } above) place = above;

        long free;
        try
        {
            free = new DriveInfo(place).AvailableFreeSpace;
        }
        catch (ArgumentException)
        {
            // A network share, which has no drive to ask.
            return;
        }

        if (free < needed) throw new NotEnoughSpaceException(needed, free);
    }

    /// <summary>The SHA-256 of a file, in lowercase hex.</summary>
    internal static async Task<string> FingerprintAsync(string path, CancellationToken cancel)
    {
        var file = File.OpenRead(path);
        await using (file.ConfigureAwait(false))
        {
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancel).ConfigureAwait(false));
        }
    }

    // ── Putting files in place ────────────────────────────────────────────────

    private List<string> PutInPlace(ReleasePlan plan)
    {
        var wanted = plan.Manifest;
        RequireClosed(Touched(plan));
        var ours = FromReleases();

        // The record of an abandoned release moves in with the installed one's, or its files would pass for a person's.
        if (Unfinished is { } abandoned && abandoned.Release != wanted.Release)
        {
            var installed = Installed ?? new InstalledRelease(abandoned.Release, abandoned.Version, abandoned.Run, []);
            WriteState(InstalledName, installed with
            {
                Files = [.. installed.Files, .. abandoned.Files.Select(f => new InstalledFile(f.Path, f.Size, f.Sha256, default))],
            });
        }
        WriteState(UpdatingName, wanted);

        var kept = new List<string>();
        string keptNow = Path.Combine(keptFolder, DateTime.Now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture));
        var uses = plan.Files.CountBy(f => f.Sha256).ToDictionary();

        // Deletions come first, since a release may have a folder where the last one had a file.
        foreach (string path in plan.Removed.Where(p => File.Exists(PlaceOf(p)) && IsOurs(p, ours)))
        {
            File.Delete(PlaceOf(path));
            DeleteEmptyFoldersAbove(PlaceOf(path));
        }

        foreach (var file in plan.Files)
        {
            string to = PlaceOf(file.Path);
            bool folderInTheWay = Directory.Exists(to);
            if (folderInTheWay || (File.Exists(to) && !IsOurs(file.Path, ours)))
            {
                string aside = Path.GetFullPath(file.Path, Path.GetFullPath(keptNow));
                Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
                if (folderInTheWay) Directory.Move(to, aside);
                else File.Move(to, aside);
                kept.Add(aside);
            }

            string from = UnpackedOf(file);
            if (--uses[file.Sha256] > 0)
            {
                File.Copy(from, from + ".copy", overwrite: true);
                from += ".copy";
            }

            if (file.Executable && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(from, File.GetUnixFileMode(from)
                    | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to, overwrite: true);
        }

        WriteState(InstalledName, new InstalledRelease(wanted.Release, wanted.Version, wanted.Run,
            [.. wanted.Files.Select(f => new InstalledFile(f.Path, f.Size, f.Sha256, File.GetLastWriteTimeUtc(PlaceOf(f.Path))))]));
        File.Delete(Path.Combine(stateFolder, UpdatingName));
        Directory.Delete(_unpacked, recursive: true);
        return kept;
    }

    /// <summary>Every fingerprint a release has put at each path.</summary>
    private ILookup<string, string> FromReleases() =>
        (Installed?.Files ?? []).Select(f => (f.Path, f.Sha256))
            .Concat((Unfinished?.Files ?? []).Select(f => (f.Path, f.Sha256)))
            .ToLookup(f => f.Path, f => f.Sha256, PathComparison.Comparer);

    private bool IsOurs(string path, ILookup<string, string> ours)
    {
        if (!ours.Contains(path)) return false;
        using var file = File.OpenRead(PlaceOf(path));
        return ours[path].Contains(Convert.ToHexStringLower(SHA256.HashData(file)));
    }

    private static IEnumerable<string> Touched(ReleasePlan plan) => [plan.Manifest.Run, .. plan.Files.Select(f => f.Path), .. plan.Removed];

    private void RequireClosed(IEnumerable<string> paths)
    {
        if (OperatingSystem.IsMacOS() && ProgramFile.Running(p => PathComparison.IsInside(p, _folder)) is { } running)
            throw new FileInUseException(Path.GetRelativePath(_folder, running), new IOException("The program is running."));

        foreach (string path in paths.Where(p => File.Exists(PlaceOf(p))))
        {
            if (ProgramFile.WhyInUse(PlaceOf(path)) is { } cause) throw new FileInUseException(path, cause);
        }
    }

    private void DeleteEmptyFoldersAbove(string path)
    {
        for (string? above = Path.GetDirectoryName(path);
             above is not null && !PathComparison.SameLocation(above, _folder) && !Directory.EnumerateFileSystemEntries(above).Any();
             above = Path.GetDirectoryName(above))
        {
            Directory.Delete(above);
        }
    }

    private string PlaceOf(string path) => Path.GetFullPath(path, _folder);

    private string UnpackedOf(ReleaseFile file) => Path.Combine(_unpacked, file.Sha256);

    private List<ReleaseFile> Missing(ReleasePlan plan) =>
        [.. plan.Files.DistinctBy(f => f.Sha256).Where(f => !File.Exists(UnpackedOf(f)))];

    private bool IsUntouched(InstalledFile record)
    {
        var place = new FileInfo(PlaceOf(record.Path));
        return place.Exists && place.Length == record.Size && place.LastWriteTimeUtc == record.WrittenUtc;
    }

    private static ParallelOptions Limit(int atOnce, CancellationToken cancel) =>
        new() { MaxDegreeOfParallelism = atOnce, CancellationToken = cancel };

    // ── Records ───────────────────────────────────────────────────────────────

    private T? ReadState<T>(string name) where T : class
    {
        string path = Path.Combine(stateFolder, name);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), ReleaseManifest.Json) : null;
        }
        catch (JsonException)
        {
            // Without its record every file is read again, and one that does not match counts as a person's.
            return null;
        }
    }

    private void WriteState<T>(string name, T state)
    {
        string path = Path.Combine(stateFolder, name);
        using (var file = File.Create(path + ".new"))
        {
            JsonSerializer.Serialize(file, state, ReleaseManifest.Json);
            file.Flush(flushToDisk: true);
        }

        File.Move(path + ".new", path, overwrite: true);
    }

    /// <summary>Adds up bytes from several threads, and reports at most ten times a second and at the end.</summary>
    private sealed class Counter(IProgress<ReleaseProgress>? progress, long total)
    {
        private long _done;
        private long _reported = long.MinValue;

        public void Add(long bytes)
        {
            long done = Interlocked.Add(ref _done, bytes);
            long now = Environment.TickCount64;
            long last = Interlocked.Read(ref _reported);
            if (done >= total || (now - 100 >= last && Interlocked.CompareExchange(ref _reported, now, last) == last))
                progress?.Report(new ReleaseProgress(done, total));
        }
    }
}
