using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer;

/// <summary>
/// One file of a release: where it goes, with forward slashes, and its fingerprint in lowercase hex. <paramref name="Part"/> is the
/// <see cref="SetupPart"/> it belongs to, or null for a file every install has.
/// </summary>
public sealed record ReleaseFile(string Path, long Size, string Sha256, bool Executable = false, string? Part = null);

/// <summary>Every file in one release of an app for one platform. <paramref name="Run"/> is the file that starts the app.</summary>
public sealed partial record ReleaseManifest(
    string App, string Platform, string Release, string Version, string Run, IReadOnlyList<ReleaseFile> Files)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The platform this program runs on, named the way a release names its own.</summary>
    public static string ThisPlatform
    {
        get
        {
            string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
            string chip = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            return $"{os}-{chip}";
        }
    }

    /// <summary>Reads a manifest; one that could not be installed safely throws <see cref="InvalidDataException"/>.</summary>
    public static ReleaseManifest Read(byte[] json)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<ReleaseManifest>(json, Json)
                           ?? throw new InvalidDataException("The manifest is empty.");
            manifest.Check();
            return manifest;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The manifest cannot be read.", e);
        }
    }

    /// <summary>Throws <see cref="InvalidDataException"/> for a release that could not be installed safely.</summary>
    internal void Check()
    {
        if (!ReleaseName().IsMatch(Release)) throw new InvalidDataException($"'{Release}' is not a release name.");

        // Ignoring case on every platform, since the same release may go to one that does.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Files)
        {
            if (!file.Path.Split('/').All(PortableFileName.IsValid))
                throw new InvalidDataException($"'{file.Path}' is not a place inside the app's folder.");
            if (!seen.Add(file.Path)) throw new InvalidDataException($"'{file.Path}' is listed twice.");
            if (file.Size < 0 || !Fingerprint().IsMatch(file.Sha256))
                throw new InvalidDataException($"'{file.Path}' has no usable fingerprint.");
        }

        if (!Files.Any(f => f.Path == Run && f.Part is null)) throw new InvalidDataException($"The release does not hold '{Run}' in every install.");
    }

    /// <summary>The release without the files of parts that were not chosen.</summary>
    public ReleaseManifest With(IReadOnlyCollection<string> parts) =>
        this with { Files = [.. Files.Where(f => f.Part is null || parts.Contains(f.Part))] };

    /// <summary>The day it was made, then a number from its content.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}(-\d{1,3})?\z")]
    private static partial Regex ReleaseName();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex Fingerprint();
}
