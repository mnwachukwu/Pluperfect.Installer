using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace Pluperfect.Installer;

/// <summary>A .tar.gz that keeps each program's permission to run, which a ZIP made on Windows loses.</summary>
public static class PortableArchive
{
    private static readonly DateTimeOffset Date = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const UnixFileMode Readable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    internal const UnixFileMode Runnable = Readable | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>Everything in <paramref name="folder"/>, under one folder named <paramref name="top"/>.</summary>
    public static int Make(string folder, string top, string to) =>
        Write(to, tar =>
        {
            AddFolder(tar, top);
            return AddContents(tar, folder, top);
        });

    /// <summary>One file, named <paramref name="name"/> in the archive.</summary>
    public static int MakeOne(string file, string name, string to) =>
        Write(to, tar =>
        {
            using var data = File.OpenRead(file);
            AddFile(tar, name, data);
            return 1;
        });

    /// <summary>A macOS app named <paramref name="name"/> that runs <paramref name="program"/>, from a published folder or a single program file. <paramref name="icon"/> is an .icns file, or null.</summary>
    public static int MakeMacApp(string from, string name, string program, string plist, string? icon, string to) =>
        Write(to, tar =>
        {
            string app = name + ".app";
            string programs = $"{app}/{MacApp.Programs}";
            foreach (string folder in new[] { app, $"{app}/Contents", programs, $"{app}/{MacApp.Resources}" })
            {
                AddFolder(tar, folder);
            }

            int count = 1;
            using (var info = new MemoryStream(Encoding.UTF8.GetBytes(plist))) AddFile(tar, $"{app}/{MacApp.Info}", info);
            if (icon is not null)
            {
                using var picture = File.OpenRead(icon);
                AddFile(tar, $"{app}/{MacApp.Icon}", picture);
                count++;
            }

            if (Directory.Exists(from)) return count + AddContents(tar, from, programs);

            using (var data = File.OpenRead(from)) AddFile(tar, $"{programs}/{program}", data);
            return count + 1;
        });

    private static int Write(string to, Func<TarWriter, int> fill)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(to))!);
        string part = to + ".part";
        try
        {
            int count;
            using (var file = File.Create(part))
            using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
            using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
            {
                count = fill(tar);
            }

            File.Move(part, to, overwrite: true);
            return count;
        }
        finally
        {
            File.Delete(part);
        }
    }

    private static int AddContents(TarWriter tar, string folder, string under)
    {
        foreach (string path in Inside(folder, Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)))
        {
            AddFolder(tar, $"{under}/{path}");
        }

        var files = Inside(folder, Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)).ToList();
        foreach (string path in files)
        {
            using var data = File.OpenRead(Path.Combine(folder, path));
            AddFile(tar, $"{under}/{path}", data);
        }

        return files.Count;
    }

    private static IEnumerable<string> Inside(string folder, IEnumerable<string> paths) =>
        paths.Select(p => Path.GetRelativePath(folder, p).Replace('\\', '/')).Order(StringComparer.Ordinal);

    private static void AddFolder(TarWriter tar, string path) =>
        tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, path + "/") { Mode = Runnable, ModificationTime = Date });

    private static void AddFile(TarWriter tar, string path, Stream data)
    {
        Span<byte> start = stackalloc byte[4];
        int read = data.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        data.Position = 0;

        tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path)
        {
            Mode = OfflineInstaller.IsProgram(start[..read]) ? Runnable : Readable,
            ModificationTime = Date,
            DataStream = data,
        });
    }
}
