using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer;

public sealed record ProjectApp
{
    /// <summary>A short lowercase name, which names the install's records and the app's entry in Windows' list of installed apps.</summary>
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public string Publisher { get; init; } = "";

    /// <summary>A reverse-domain name, which macOS goes by.</summary>
    public string Identifier { get; init; } = "";

    public string Version { get; init; } = "1.0.0";
}

public sealed record ProjectLook
{
    /// <summary>A 256 by 256 PNG, or empty for none.</summary>
    public string Icon { get; init; } = "";

    /// <summary>A color such as <c>#4FC3F7</c>, or empty for the computer's own.</summary>
    public string Accent { get; init; } = "";

    /// <summary><c>Computer</c>, <c>Light</c>, or <c>Dark</c>.</summary>
    public string Theme { get; init; } = "Computer";
}

/// <summary>A file, or a folder whose contents go in, and the folder in the app's folder it goes to.</summary>
public sealed record ProjectSource
{
    public string From { get; init; } = "";

    /// <summary>A folder in the app's folder, with forward slashes, or empty for the app's folder itself.</summary>
    public string To { get; init; } = "";

    /// <summary>The id of the part it belongs to, or empty for every install.</summary>
    public string Part { get; init; } = "";
}

public sealed record ProjectPlatform
{
    /// <summary>The program that starts the app: a path in its folder, which on Windows may leave out <c>.exe</c>.</summary>
    public string Program { get; init; } = "";

    public IReadOnlyList<ProjectSource> Files { get; init; } = [];
}

public sealed record ProjectOutput
{
    /// <summary>Where the installers go, from the project's folder.</summary>
    public string Folder { get; init; } = "dist";

    /// <summary>What the installers' names start with, or empty for the app's id.</summary>
    public string FileName { get; init; } = "";
}

/// <summary>
/// Everything an app's installers are made from, saved as JSON in a <see cref="Extension"/> file. Paths are from the project's
/// folder, with forward slashes.
/// </summary>
public sealed partial record InstallerProject
{
    public const string Extension = ".installer";

    public static readonly IReadOnlyList<string> KnownPlatforms = ["win-x64", "osx-x64", "linux-x64"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public ProjectApp App { get; init; } = new();

    public ProjectLook Look { get; init; } = new();

    /// <summary>A text file shown before a first install, or empty for none.</summary>
    public string License { get; init; } = "";

    public bool OpenWhenFinished { get; init; }

    /// <summary>Whether the installer installs and uninstalls with no window when asked to on its command line.</summary>
    public bool QuietInstall { get; init; }

    /// <summary>The Linux applications menu's categories, separated by semicolons.</summary>
    public string LinuxCategories { get; init; } = "";

    /// <summary>Files every platform's installer carries.</summary>
    public IReadOnlyList<ProjectSource> Files { get; init; } = [];

    /// <summary>The platforms to make installers for, by name, with the files only that platform's carries.</summary>
    public IReadOnlyDictionary<string, ProjectPlatform> Platforms { get; init; } = new Dictionary<string, ProjectPlatform>();

    public IReadOnlyList<SetupPart> Parts { get; init; } = [];

    /// <summary>Each shortcut's program is a path in the app's folder, which on Windows may leave out <c>.exe</c>.</summary>
    public IReadOnlyList<SetupShortcut> Shortcuts { get; init; } = [];

    public IReadOnlyList<SetupFileType> FileTypes { get; init; } = [];

    public ProjectOutput Output { get; init; } = new();

    /// <summary>What the installers' names start with.</summary>
    [JsonIgnore]
    public string FileName => Output.FileName.Length > 0 ? Output.FileName : App.Id;

    /// <summary>The name people know a platform by.</summary>
    public static string PlatformName(string platform) => platform switch
    {
        "win-x64" => "Windows",
        "osx-x64" => "macOS",
        "linux-x64" => "Linux",
        _ => platform,
    };

    /// <summary>Reads a project; one that cannot be read throws <see cref="InvalidDataException"/>.</summary>
    public static InstallerProject Read(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize<InstallerProject>(json, Json) ?? throw new InvalidDataException("The project is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"The project cannot be read: {e.Message}", e);
        }
    }

    public static InstallerProject Load(string path) => Read(File.ReadAllBytes(path));

    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    /// <summary>Writes the project beside <paramref name="path"/> first, so a failed save leaves the last one whole.</summary>
    public void Save(string path)
    {
        string part = path + ".part";
        try
        {
            File.WriteAllBytes(part, ToJson());
            File.Move(part, path, overwrite: true);
        }
        finally
        {
            File.Delete(part);
        }
    }

    /// <summary>What is wrong with the project's own values. <see cref="InstallerBuilder.Plan"/> also checks the files they name.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (!AppId().IsMatch(App.Id))
            problems.Add("The app's id has to start with a lowercase letter and hold only lowercase letters, digits, and hyphens, such as myapp.");
        if (App.Name.Trim().Length == 0) problems.Add("The app needs a name.");
        if (!Identifier().IsMatch(App.Identifier))
            problems.Add("The app's identifier has to be a reverse-domain name, such as com.example.myapp.");
        if (!Version().IsMatch(App.Version))
            problems.Add("The version has to start with a letter or digit, and hold only letters, digits, dots, hyphens, and plus signs, such as 1.0.0.");
        if (Look.Accent.Length > 0 && !Accent().IsMatch(Look.Accent)) problems.Add("The accent has to be a color such as #4FC3F7.");
        if (Look.Theme is not ("Computer" or "Light" or "Dark")) problems.Add("The theme has to be Computer, Light, or Dark.");
        if (Output.FileName.Length > 0 && !PortableFileName.IsValid(Output.FileName))
            problems.Add($"'{Output.FileName}' cannot start a file name on every platform.");

        if (Platforms.Count == 0) problems.Add("Choose at least one platform to make an installer for.");
        foreach (var (platform, settings) in Platforms)
        {
            if (!KnownPlatforms.Contains(platform))
            {
                problems.Add($"'{platform}' is not a platform. The platforms are win-x64, osx-x64, and linux-x64.");
                continue;
            }

            bool macApp = platform == "osx-x64" && settings.Files.Concat(Files).Any(f => f.From.EndsWith(".app", StringComparison.OrdinalIgnoreCase));
            if (settings.Program.Trim().Length == 0 && !macApp) problems.Add($"Name the program that starts the app on {PlatformName(platform)}.");
        }

        var parts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in Parts)
        {
            if (!PartId().IsMatch(part.Id)) problems.Add($"The part id '{part.Id}' has to hold only lowercase letters, digits, and hyphens.");
            else if (!parts.Add(part.Id)) problems.Add($"Two parts have the id '{part.Id}'.");
            if (part.Name.Trim().Length == 0) problems.Add($"The part '{part.Id}' needs a name.");
        }

        foreach (var source in Files.Concat(Platforms.Values.SelectMany(p => p.Files)))
        {
            if (source.From.Trim().Length == 0) problems.Add("A file or folder to install has no path.");
            if (source.Part.Length > 0 && !parts.Contains(source.Part)) problems.Add($"{source.From} belongs to the part '{source.Part}', which there is none of.");
            if (source.To.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Any(s => !PortableFileName.IsValid(s)))
                problems.Add($"'{source.To}' is not a folder inside the app's folder.");
        }

        foreach (var shortcut in Shortcuts)
        {
            if (!PortableFileName.IsValid(shortcut.Name)) problems.Add($"'{shortcut.Name}' cannot be a shortcut's name on every platform.");
            if (shortcut.Program.Trim().Length == 0) problems.Add($"The shortcut '{shortcut.Name}' starts no program.");
            if (!shortcut.Menu && !shortcut.Desktop) problems.Add($"The shortcut '{shortcut.Name}' goes neither in the menu nor on the desktop.");
        }

        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in FileTypes)
        {
            if (!FileExtension().IsMatch(type.Extension)) problems.Add($"'{type.Extension}' is not a file extension such as .ogg.");
            else if (!extensions.Add(type.Extension)) problems.Add($"{type.Extension} is listed twice.");
            if (type.Description.Trim().Length == 0) problems.Add($"{type.Extension} files need a description, such as Ogg audio.");
            if (type.MimeType.Length > 0 && !MimeType().IsMatch(type.MimeType)) problems.Add($"'{type.MimeType}' is not a MIME type such as audio/ogg.");
        }

        return problems;
    }

    [GeneratedRegex("^[a-z][a-z0-9-]*\\z")]
    private static partial Regex AppId();

    [GeneratedRegex("^[A-Za-z0-9-]+(\\.[A-Za-z0-9-]+)+\\z")]
    private static partial Regex Identifier();

    [GeneratedRegex("^[0-9A-Za-z][0-9A-Za-z.+-]*\\z")]
    private static partial Regex Version();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}\\z")]
    private static partial Regex Accent();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*\\z")]
    private static partial Regex PartId();

    [GeneratedRegex("^\\.[A-Za-z0-9][A-Za-z0-9_-]*\\z")]
    private static partial Regex FileExtension();

    [GeneratedRegex("^[a-z]+/[A-Za-z0-9.+-]+\\z")]
    private static partial Regex MimeType();
}
