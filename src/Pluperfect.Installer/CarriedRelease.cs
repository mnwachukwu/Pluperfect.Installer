using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer;

/// <summary>
/// What an installer carries in its own file, which <see cref="OfflineInstaller"/> makes: the program, then a ZIP with the app's
/// settings, and in an installer the release's manifest and each different content once under <c>files/</c>. The ZIP's comment
/// says where the program ends. An uninstaller carries the settings alone.
/// </summary>
public sealed partial class CarriedRelease : IReleaseSource, IDisposable
{
    internal const string SettingsName = "setup.json";
    internal const string LicenseName = "license.txt";
    internal const string IconName = "icon.png";
    internal const string ManifestName = "manifest.json";
    internal const string FilesFolder = "files/";

    private const int CommentLength = 24;

    private sealed record Opened(ZipArchive Zip, SetupInfo Info, ReleaseManifest? Manifest, Dictionary<string, ZipArchiveEntry> Contents);

    private readonly Lazy<Opened> _opened;

    // A ZIP gives out one file at a time.
    private readonly SemaphoreSlim _turn = new(1);

    private CarriedRelease(string installer, string platform) =>
        _opened = new Lazy<Opened>(() => Open(installer, platform));

    /// <summary>What <paramref name="installer"/> carries for <paramref name="platform"/>, or null for a program that carries nothing. Nothing is read from it yet.</summary>
    public static CarriedRelease? In(string installer, string platform) =>
        ProgramSize(installer) < new FileInfo(installer).Length ? new CarriedRelease(installer, platform) : null;

    /// <summary>How many of a file's bytes are the program itself: all of them, unless it carries something.</summary>
    public static long ProgramSize(string installer)
    {
        using var file = File.OpenRead(installer);
        if (file.Length <= CommentLength) return file.Length;

        byte[] tail = new byte[CommentLength];
        file.Seek(-CommentLength, SeekOrigin.End);
        file.ReadExactly(tail);
        return Comment().Match(Encoding.Latin1.GetString(tail)) is { Success: true } found
               && long.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) is var size && size < file.Length
            ? size
            : file.Length;
    }

    /// <summary>The app and its install's options; an <see cref="InvalidDataException"/> when the file is damaged.</summary>
    public SetupInfo Info => _opened.Value.Info;

    /// <summary>Whether it carries a release, which an uninstaller does not.</summary>
    public bool HasRelease => _opened.Value.Manifest is not null;

    /// <summary>Its manifest; an <see cref="InvalidDataException"/> when the file is damaged, carries another app, or carries no release.</summary>
    public ReleaseManifest Manifest => _opened.Value.Manifest ?? throw new InvalidDataException("The program carries no release.");

    public async Task FetchAsync(ReleaseFile file, string path, Action<long> received, CancellationToken cancel)
    {
        if (!_opened.Value.Contents.TryGetValue(file.Sha256, out var content))
            throw new InvalidDataException($"The installer does not hold '{file.Path}'.");

        string part = path + ".part";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var from = await content.OpenAsync(cancel).ConfigureAwait(false);
            await using (from.ConfigureAwait(false))
            {
                var into = File.Create(part);
                await using (into.ConfigureAwait(false))
                {
                    byte[] buffer = new byte[1 << 17];
                    while (await from.ReadAsync(buffer, cancel).ConfigureAwait(false) is > 0 and var read)
                    {
                        hash.AppendData(buffer, 0, read);
                        await into.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                        received(read);
                    }
                }
            }
        }
        finally
        {
            _turn.Release();
        }

        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256)
        {
            File.Delete(part);
            throw new InvalidDataException($"'{file.Path}' is damaged.");
        }

        File.Move(part, path, overwrite: true);
    }

    public void Dispose()
    {
        if (_opened.IsValueCreated) _opened.Value.Zip.Dispose();
        _turn.Dispose();
    }

    /// <summary>The settings entries as they are stored, for an uninstaller to carry.</summary>
    internal static IEnumerable<ZipArchiveEntry> SettingsEntries(ZipArchive zip) =>
        new[] { SettingsName, LicenseName, IconName }.Select(zip.GetEntry).OfType<ZipArchiveEntry>();

    private static Opened Open(string installer, string platform)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(installer);
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException("The program's attached data cannot be read.", e);
        }

        try
        {
            var info = Settings(Read(SettingsName) ?? throw new InvalidDataException($"The program has no {SettingsName}.")) with
            {
                License = Read(LicenseName) is { } license ? Encoding.UTF8.GetString(license) : null,
                Icon = Read(IconName),
            };

            if (Read(ManifestName) is not { } json) return new Opened(zip, info, null, []);

            var manifest = ReleaseManifest.Read(json);
            if ((manifest.App, manifest.Platform) != (info.Id, platform))
                throw new InvalidDataException($"The installer carries {manifest.App} {manifest.Platform}.");

            // Each content is stored once, at the first path that has it.
            var contents = new Dictionary<string, ZipArchiveEntry>();
            foreach (var file in manifest.Files.DistinctBy(f => f.Sha256))
            {
                if (zip.GetEntry(FilesFolder + file.Path) is { } entry) contents[file.Sha256] = entry;
            }

            return new Opened(zip, info, manifest, contents);
        }
        catch
        {
            zip.Dispose();
            throw;
        }

        byte[]? Read(string name)
        {
            if (zip.GetEntry(name) is not { } entry) return null;
            using var from = entry.Open();
            using var bytes = new MemoryStream();
            from.CopyTo(bytes);
            return bytes.ToArray();
        }
    }

    private static SetupInfo Settings(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize<SetupInfo>(json, ReleaseManifest.Json) ?? throw new InvalidDataException($"{SettingsName} is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{SettingsName} cannot be read.", e);
        }
    }

    /// <summary>The ZIP's comment after a program of this many bytes.</summary>
    internal static string CommentFor(long programSize) => string.Create(CultureInfo.InvariantCulture, $"carried-after:{programSize:D10}");

    [GeneratedRegex(@"^carried-after:(\d{10})\z")]
    private static partial Regex Comment();
}
