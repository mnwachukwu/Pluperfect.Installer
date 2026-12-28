using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pluperfect.Installer;

/// <summary>A file a release carries: where it goes in the app's folder, the file it comes from or its bytes, and its part, or null for every install.</summary>
public sealed record CarriedFile(string Path, string? From, ReadOnlyMemory<byte> Bytes, string? Part)
{
    public static CarriedFile OnDisk(string path, string from, string? part = null) => new(path, from, default, part);

    public static CarriedFile Made(string path, byte[] bytes) => new(path, null, bytes, null);

    internal byte[] Read() => From is null ? Bytes.ToArray() : File.ReadAllBytes(From);
}

/// <summary>Makes an offline installer, a setup program with an app's settings and files after it, which <see cref="CarriedRelease"/> reads.</summary>
public static class OfflineInstaller
{
    /// <summary>Windows does not start a program of 4 GB or more.</summary>
    private const long MostBytes = uint.MaxValue;

    /// <summary>The first day a ZIP can say, so that the same app always makes the same file.</summary>
    private static readonly DateTimeOffset Date = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Puts the settings and <paramref name="files"/> after <paramref name="program"/>. <paramref name="to"/> holds what it did before until the new one is whole.</summary>
    public static ReleaseManifest Make(byte[] program, SetupInfo info, string platform, string version, string run,
                                       IReadOnlyList<CarriedFile> files, string to)
    {
        ReleaseManifest manifest = null!;
        Write(to, program, zip =>
        {
            AddSettings(zip, info);
            manifest = Pack(zip, info.Id, platform, version, run, files);
        });
        return manifest;
    }

    /// <summary>The program an installer starts with and the settings it carries, without the release: what an install keeps as its uninstaller.</summary>
    public static void MakeUninstaller(string installer, string to)
    {
        long size = CarriedRelease.ProgramSize(installer);
        byte[] program = new byte[size];
        using (var from = File.OpenRead(installer)) from.ReadExactly(program);

        using var source = ZipFile.OpenRead(installer);
        Write(to, program, zip =>
        {
            foreach (var entry in CarriedRelease.SettingsEntries(source))
            {
                using var bytes = new MemoryStream();
                using (var from = entry.Open()) from.CopyTo(bytes);
                Add(zip, entry.FullName, bytes.ToArray());
            }
        });
    }

    private static void Write(string to, byte[] program, Action<ZipArchive> fill)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(to))!);
        string part = to + ".part";
        try
        {
            using (var file = File.Create(part))
            {
                file.Write(program);
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                {
                    zip.Comment = CarriedRelease.CommentFor(file.Position);
                    fill(zip);
                }

                if (file.Length >= MostBytes) throw new InvalidDataException("The installer would be 4 GB or more, which Windows cannot start.");
            }

            File.Move(part, to, overwrite: true);
        }
        finally
        {
            File.Delete(part);
        }
    }

    private static void AddSettings(ZipArchive zip, SetupInfo info)
    {
        Add(zip, CarriedRelease.SettingsName, JsonSerializer.SerializeToUtf8Bytes(info, ReleaseManifest.Json));
        if (info.License is { } license) Add(zip, CarriedRelease.LicenseName, Encoding.UTF8.GetBytes(license));
        if (info.Icon is { } icon) Add(zip, CarriedRelease.IconName, [.. icon]);
    }

    private static ReleaseManifest Pack(ZipArchive zip, string app, string platform, string version, string run, IReadOnlyList<CarriedFile> carried)
    {
        var files = new List<ReleaseFile>();
        var packed = new HashSet<string>();
        foreach (var file in carried.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            byte[] bytes = file.Read();
            string sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
            bool executable = !platform.StartsWith("win", StringComparison.Ordinal) && IsProgram(bytes);
            files.Add(new ReleaseFile(file.Path, bytes.Length, sha256, executable, file.Part));
            if (packed.Add(sha256)) Add(zip, CarriedRelease.FilesFolder + file.Path, bytes);
        }

        var manifest = new ReleaseManifest(app, platform, NameFor(files), version, run, files);
        manifest.Check();
        Add(zip, CarriedRelease.ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, ReleaseManifest.Json));
        return manifest;
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = Date;
        using var into = entry.Open();
        into.Write(bytes);
    }

    /// <summary>Today, then a number from the content, so the same release always has the same name.</summary>
    private static string NameFor(List<ReleaseFile> files)
    {
        uint number = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(files, ReleaseManifest.Json)));
        return string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:yyyy-MM-dd}-{1 + (number % 999)}");
    }

    /// <summary>Whether a file is a Linux or macOS program or library, or a script with a #! line.</summary>
    internal static bool IsProgram(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith((ReadOnlySpan<byte>)[0x7f, 0x45, 0x4c, 0x46])
        || bytes.StartsWith((ReadOnlySpan<byte>)[0xcf, 0xfa, 0xed, 0xfe])
        || bytes.StartsWith((ReadOnlySpan<byte>)[0xca, 0xfe, 0xba, 0xbe])
        || bytes.StartsWith("#!"u8);
}
