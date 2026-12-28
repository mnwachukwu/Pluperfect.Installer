using System.Globalization;
using System.Text;

namespace Pluperfect.Installer;

/// <summary>What one platform's installer carries: the program that starts the app, every file, and its shortcuts with their programs found.</summary>
public sealed record PlatformRelease(string Platform, string Run, IReadOnlyList<CarriedFile> Files, IReadOnlyList<SetupShortcut> Shortcuts);

/// <summary>Everything a project's installers are made of, or what stops them being made.</summary>
public sealed record InstallerPlan(IReadOnlyList<PlatformRelease> Releases, SetupInfo Info, string Version, IReadOnlyList<string> Problems);

/// <summary>Makes a project's installers from the setup programs built for each platform.</summary>
public static class InstallerBuilder
{
    /// <summary>The setup program's file in the folder for its platform.</summary>
    public static string SetupProgramName(string platform) => "Pluperfect.Installer.SetupApp" + (IsWindows(platform) ? ".exe" : "");

    /// <summary>Where this program's setup programs are: a folder for each platform, beside it.</summary>
    public static string SetupProgramsBesideThisProgram => Path.Combine(AppContext.BaseDirectory, "setup");

    /// <summary>
    /// Gathers each platform's files and checks the project and everything it names, without reading the files. <paramref name="version"/>
    /// replaces the project's when given; <paramref name="platforms"/> picks among its platforms.
    /// </summary>
    public static InstallerPlan Plan(InstallerProject project, string folder, string? version = null, IReadOnlyCollection<string>? platforms = null)
    {
        version ??= project.App.Version;
        project = project with { App = project.App with { Version = version } };
        var problems = new List<string>(project.Problems());

        byte[]? icon = null;
        if (project.Look.Icon.Length > 0)
        {
            string path = Resolve(folder, project.Look.Icon);
            if (!File.Exists(path)) problems.Add($"The icon {project.Look.Icon} does not exist.");
            else
            {
                icon = File.ReadAllBytes(path);
                try
                {
                    AppIcons.Check(icon);
                }
                catch (InvalidDataException e)
                {
                    problems.Add(e.Message);
                    icon = null;
                }
            }
        }

        string? license = null;
        if (project.License.Length > 0)
        {
            string path = Resolve(folder, project.License);
            if (File.Exists(path)) license = File.ReadAllText(path, Encoding.UTF8);
            else problems.Add($"The license {project.License} does not exist.");
        }

        var info = new SetupInfo(project.App.Id, project.App.Name.Trim(), project.App.Publisher.Trim(), project.App.Identifier)
        {
            Accent = project.Look.Accent,
            Theme = project.Look.Theme,
            OffersOpenWhenFinished = project.OpenWhenFinished,
            AllowsQuiet = project.QuietInstall,
            LinuxCategories = project.LinuxCategories,
            Parts = project.Parts,
            FileTypes = project.FileTypes,
            License = license,
            Icon = icon,
        };

        var releases = new List<PlatformRelease>();
        foreach (var (platform, settings) in project.Platforms)
        {
            if (!InstallerProject.KnownPlatforms.Contains(platform) || (platforms is not null && !platforms.Contains(platform))) continue;
            if (Gather(project, folder, platform, settings, info, version, problems) is { } release) releases.Add(release);
        }

        if (platforms?.FirstOrDefault(p => !project.Platforms.ContainsKey(p)) is { } missing)
            problems.Add($"The project makes no installer for {InstallerProject.PlatformName(missing)}.");

        return new InstallerPlan(releases, info, version, problems);
    }

    /// <summary>Makes the installers and returns their paths. A project with problems throws <see cref="InvalidDataException"/> listing them.</summary>
    public static IReadOnlyList<string> Build(InstallerProject project, string folder, string setupPrograms, string? version = null,
                                              IReadOnlyCollection<string>? platforms = null, Action<string>? log = null, CancellationToken cancel = default)
    {
        var plan = Plan(project, folder, version, platforms);
        if (plan.Problems.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, plan.Problems));

        string output = Resolve(folder, project.Output.Folder);
        var made = new List<string>();
        foreach (var release in plan.Releases)
        {
            cancel.ThrowIfCancellationRequested();
            string platform = release.Platform;
            string setup = Path.Combine(setupPrograms, platform, SetupProgramName(platform));
            if (!File.Exists(setup)) throw new FileNotFoundException($"There is no setup program for {InstallerProject.PlatformName(platform)} at {setup}.", setup);

            log?.Invoke($"Making the {InstallerProject.PlatformName(platform)} installer");
            byte[] program = File.ReadAllBytes(setup);
            if (IsWindows(platform) && plan.Info.Icon is { } png) WindowsIcon.Replace(program, [.. png]);

            var info = plan.Info with { Shortcuts = release.Shortcuts };
            string name = $"{project.FileName}-{plan.Version}-{platform}-Setup";
            string to = Path.Combine(output, name + (IsWindows(platform) ? ".exe" : ".tar.gz"));
            if (IsWindows(platform))
            {
                OfflineInstaller.Make(program, info, platform, plan.Version, release.Run, release.Files, to);
            }
            else
            {
                string work = Directory.CreateTempSubdirectory("pluperfect-installer-").FullName;
                try
                {
                    if (platform == "osx-x64") MakeMac(program, info, release, plan.Version, work, to);
                    else
                    {
                        string carried = Path.Combine(work, project.FileName + "-Setup");
                        OfflineInstaller.Make(program, info, platform, plan.Version, release.Run, release.Files, carried);
                        PortableArchive.MakeOne(carried, Path.GetFileName(carried), to);
                    }
                }
                finally
                {
                    Directory.Delete(work, recursive: true);
                }
            }

            log?.Invoke(string.Create(CultureInfo.InvariantCulture, $"{to}: {new FileInfo(to).Length / 1_000_000.0:N1} MB"));
            made.Add(to);
        }

        return made;
    }

    private static void MakeMac(byte[] program, SetupInfo info, PlatformRelease release, string version, string work, string to)
    {
        string name = PortableFileName.Sanitize(info.Name + " Setup");
        string carried = Path.Combine(work, name);
        OfflineInstaller.Make(program, info, release.Platform, version, release.Run, release.Files, carried);

        string? icns = null;
        if (info.Icon is { } png)
        {
            icns = Path.Combine(work, "AppIcon.icns");
            File.WriteAllBytes(icns, AppIcons.Icns([.. png]));
        }

        string plist = MacApp.Plist(MacApp.Template, name, name, version, info.Identifier + ".setup");
        PortableArchive.MakeMacApp(carried, name, name, plist, icns, to);
    }

    // ── Gathering a platform's files ────────────────────────────────────────

    private static PlatformRelease? Gather(InstallerProject project, string folder, string platform, ProjectPlatform settings, SetupInfo info,
                                           string version, List<string> problems)
    {
        string where = InstallerProject.PlatformName(platform);
        bool mac = platform == "osx-x64";
        var files = new Dictionary<string, (CarriedFile File, string Source)>(StringComparer.OrdinalIgnoreCase);
        string? bundle = null;
        int before = problems.Count;

        foreach (var source in project.Files.Concat(settings.Files))
        {
            if (source.From.Trim().Length == 0) continue;
            string from = Resolve(folder, source.From);
            string? part = source.Part.Length > 0 ? source.Part : null;
            string under = string.Join('/', source.To.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries));

            if (mac && Directory.Exists(from) && from.TrimEnd('/', '\\').EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            {
                if (bundle is not null) problems.Add($"On {where}, {source.From} and {bundle} are both apps. An installer carries one.");
                else if (under.Length > 0) problems.Add($"On {where}, the app {source.From} is the whole install, so it goes in no folder.");
                bundle = source.From;
                foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) Add(Relative(from, file), file, source.From, part);
                continue;
            }

            string prefix = Join(mac ? MacApp.Programs : "", under);
            if (File.Exists(from)) Add(Join(prefix, Path.GetFileName(from)), from, source.From, part);
            else if (Directory.Exists(from))
            {
                foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) Add(Join(prefix, Relative(from, file)), file, source.From, part);
            }
            else problems.Add($"{source.From} does not exist.");
        }

        if (files.Count == 0)
        {
            problems.Add($"The {where} installer has no files.");
            return null;
        }

        string? run = mac ? MacRun(settings, version, files, bundle, problems, info) : Find(settings.Program, "", files, platform);
        if (run is null)
        {
            if (!mac) problems.Add($"On {where}, the program {settings.Program} is not among the files.");
            return null;
        }

        if (files[run].File.Part is not null) problems.Add($"On {where}, the program {run} belongs to a part. It has to be in every install.");
        if (platform == "linux-x64" && !StartsAsProgram(files[run].File)) problems.Add($"On {where}, {run} is not a Linux program.");

        var shortcuts = new List<SetupShortcut>();
        foreach (var shortcut in project.Shortcuts)
        {
            if (Find(shortcut.Program, mac ? MacApp.Programs : "", files, platform) is { } program) shortcuts.Add(shortcut with { Program = program });
            else problems.Add($"On {where}, the shortcut {shortcut.Name}'s program {shortcut.Program} is not among the files.");
        }

        return problems.Count == before ? new PlatformRelease(platform, run, [.. files.Values.Select(f => f.File)], shortcuts) : null;

        void Add(string path, string file, string source, string? part)
        {
            if (path.Split('/').FirstOrDefault(s => !PortableFileName.IsValid(s)) is { } bad)
                problems.Add($"On {where}, '{bad}' in {path} cannot be a file name on every platform.");
            else if (files.TryGetValue(path, out var earlier))
                problems.Add($"On {where}, {path} comes from both {earlier.Source} and {source}.");
            else files[path] = (CarriedFile.OnDisk(path, file, part), source);
        }
    }

    /// <summary>The macOS app's program, with the Info.plist and icon it needs written into the files.</summary>
    private static string? MacRun(ProjectPlatform settings, string version, Dictionary<string, (CarriedFile File, string Source)> files,
                                  string? bundle, List<string> problems, SetupInfo info)
    {
        string plist;
        string program;
        if (bundle is not null)
        {
            if (!files.TryGetValue(MacApp.Info, out var found) || found.File.From is not { } path)
            {
                problems.Add($"The app {bundle} has no {MacApp.Info}.");
                return null;
            }

            plist = File.ReadAllText(path);
            if (MacApp.ExecutableOf(plist) is not { } named)
            {
                problems.Add($"The app {bundle}'s Info.plist names no program.");
                return null;
            }

            program = named;
            if (info.FileTypes.Count == 0) return Program(program, files, problems);
        }
        else
        {
            program = settings.Program.Trim();
            if (program.Contains('/', StringComparison.Ordinal) || program.Contains('\\', StringComparison.Ordinal))
            {
                problems.Add($"On macOS, the program {program} has to be at the top of the app's folder.");
                return null;
            }

            if (files.ContainsKey(MacApp.Info)) problems.Add($"On macOS, the installer writes {MacApp.Info} itself, so no file can go there.");
            plist = MacApp.Plist(MacApp.Template, program, info.Name, version, info.Identifier);
            if (info.Icon is { } png)
            {
                if (files.ContainsKey(MacApp.Icon)) problems.Add($"On macOS, the installer writes {MacApp.Icon} itself, so no file can go there.");
                files[MacApp.Icon] = (CarriedFile.Made(MacApp.Icon, AppIcons.Icns([.. png])), "the icon");
            }
        }

        try
        {
            files[MacApp.Info] = (CarriedFile.Made(MacApp.Info, Encoding.UTF8.GetBytes(MacApp.WithFileTypes(plist, info.FileTypes))), "the app");
        }
        catch (InvalidDataException e)
        {
            problems.Add(e.Message);
            return null;
        }

        return Program(program, files, problems);
    }

    private static string? Program(string program, Dictionary<string, (CarriedFile File, string Source)> files, List<string> problems)
    {
        string run = $"{MacApp.Programs}/{program}";
        if (files.TryGetValue(run, out var found)) return found.File.Path;
        problems.Add($"On macOS, the program {program} is not in {MacApp.Programs}.");
        return null;
    }

    /// <summary>A program named in the project, as its path among the files. On Windows, a name without <c>.exe</c> finds the <c>.exe</c>.</summary>
    private static string? Find(string program, string under, Dictionary<string, (CarriedFile File, string Source)> files, string platform)
    {
        string path = Join(under, string.Join('/', program.Trim().Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)));
        if (path.Length == 0) return null;
        if (files.TryGetValue(path, out var found)) return found.File.Path;
        return IsWindows(platform) && files.TryGetValue(path + ".exe", out var exe) ? exe.File.Path : null;
    }

    private static bool StartsAsProgram(CarriedFile file)
    {
        if (file.From is null) return OfflineInstaller.IsProgram(file.Bytes.Span);
        Span<byte> start = stackalloc byte[4];
        using var data = File.OpenRead(file.From);
        return OfflineInstaller.IsProgram(start[..data.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)]);
    }

    private static string Resolve(string folder, string path) => Path.GetFullPath(path, folder);

    private static string Relative(string folder, string file) => Path.GetRelativePath(folder, file).Replace('\\', '/');

    private static string Join(string folder, string path) => folder.Length == 0 ? path : path.Length == 0 ? folder : $"{folder}/{path}";

    private static bool IsWindows(string platform) => platform.StartsWith("win", StringComparison.Ordinal);
}
