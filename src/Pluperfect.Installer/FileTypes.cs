using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Text;

namespace Pluperfect.Installer;

/// <summary>
/// Opening types of file with an installed program, for this user only. A type gets the program as a choice, and as what opens it
/// only where nothing else does. On macOS the app's Info.plist lists its types, and this tells the system to read it again.
/// </summary>
/// <param name="dataFolder">On Linux, the folder holding <c>applications</c> and <c>mime</c>.</param>
public sealed class FileTypes(string appId, string appName, string dataFolder)
{
    private const string LsRegister = "/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister";

    public static FileTypes ForThisUser(string appId, string appName) =>
        new(appId, appName, Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set
            ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"));

    /// <summary>The name of the Linux desktop entry that opens the files.</summary>
    public string HandlerName => $"{appId}-files.desktop";

    /// <summary><paramref name="icon"/> is a program or icon file on Windows and a PNG on Linux, or empty for the program's own.</summary>
    public void Add(IReadOnlyList<SetupFileType> types, string program, string icon)
    {
        if (types.Count == 0) return;
        if (OperatingSystem.IsWindows()) AddOnWindows(types, program, icon);
        else if (OperatingSystem.IsLinux()) AddOnLinux(types, program, icon);
        else if (OperatingSystem.IsMacOS() && MacApp.AppOf(program) is { } app) Run(LsRegister, "-f", app);
    }

    public void Remove(IReadOnlyList<SetupFileType> types, string program)
    {
        if (types.Count == 0) return;
        if (OperatingSystem.IsWindows()) RemoveOnWindows(types);
        else if (OperatingSystem.IsLinux()) RemoveOnLinux();
        else if (OperatingSystem.IsMacOS() && MacApp.AppOf(program) is { } app) Run(LsRegister, "-u", app);
    }

    /// <summary>The name Windows keeps a type's program under.</summary>
    public string ProgIdOf(SetupFileType type) => $"{appId}.{type.Extension.TrimStart('.').ToLowerInvariant()}";

    // ── Windows ──────────────────────────────────────────────────────────────

    [SupportedOSPlatform("windows")]
    private void AddOnWindows(IReadOnlyList<SetupFileType> types, string program, string icon)
    {
        using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
        foreach (var type in types)
        {
            string progId = ProgIdOf(type);
            using (var handler = classes.CreateSubKey(progId))
            {
                handler.SetValue("", type.Description);
                using (var picture = handler.CreateSubKey("DefaultIcon")) picture.SetValue("", (icon.Length > 0 ? icon : program) + ",0");
                using (var command = handler.CreateSubKey(@"shell\open\command")) command.SetValue("", $"\"{program}\" \"%1\"");
            }

            using var extension = classes.CreateSubKey(type.Extension);
            using (var choices = extension.CreateSubKey("OpenWithProgids")) choices.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
            if (!HasDefault(extension, type.Extension)) extension.SetValue("", progId);
        }

        NativeMethods.SHChangeNotify(NativeMethods.AssociationsChanged, 0, 0, 0);
    }

    [SupportedOSPlatform("windows")]
    private void RemoveOnWindows(IReadOnlyList<SetupFileType> types)
    {
        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true);
        if (classes is null) return;
        foreach (var type in types)
        {
            string progId = ProgIdOf(type);
            classes.DeleteSubKeyTree(progId, throwOnMissingSubKey: false);
            using var extension = classes.OpenSubKey(type.Extension, writable: true);
            if (extension is null) continue;
            using (var choices = extension.OpenSubKey("OpenWithProgids", writable: true)) choices?.DeleteValue(progId, throwOnMissingValue: false);
            if (extension.GetValue("") as string == progId) extension.DeleteValue("", throwOnMissingValue: false);
        }

        NativeMethods.SHChangeNotify(NativeMethods.AssociationsChanged, 0, 0, 0);
    }

    /// <summary>Whether this user, or the computer, already opens the type with something.</summary>
    [SupportedOSPlatform("windows")]
    private static bool HasDefault(RegistryKey extension, string name)
    {
        if (extension.GetValue("") is string { Length: > 0 }) return true;
        using var everyone = Registry.LocalMachine.OpenSubKey(@"Software\Classes\" + name);
        return everyone?.GetValue("") is string { Length: > 0 };
    }

    private static class NativeMethods
    {
        public const int AssociationsChanged = 0x0800_0000;

        [DllImport("shell32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern void SHChangeNotify(int eventId, uint flags, nint first, nint second);
    }

    // ── Linux ────────────────────────────────────────────────────────────────

    private string Applications => Path.Combine(dataFolder, "applications");
    private string MimeFolder => Path.Combine(dataFolder, "mime");
    private string MimePackage => Path.Combine(MimeFolder, "packages", appId + ".xml");

    private void AddOnLinux(IReadOnlyList<SetupFileType> types, string program, string icon)
    {
        // Only a type the app makes up needs describing; the system knows the rest already.
        var madeUp = types.Where(t => t.MimeType.Length == 0).ToList();
        if (madeUp.Count > 0)
        {
            var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<mime-info xmlns=\"http://www.freedesktop.org/standards/shared-mime-info\">\n");
            foreach (var type in madeUp)
            {
                xml.Append("  <mime-type type=\"").Append(SecurityElement.Escape(type.MimeTypeFor(appId))).Append("\">\n")
                    .Append("    <comment>").Append(SecurityElement.Escape(type.Description)).Append("</comment>\n")
                    .Append("    <glob pattern=\"*").Append(SecurityElement.Escape(type.Extension.ToLowerInvariant())).Append("\"/>\n")
                    .Append("  </mime-type>\n");
            }

            xml.Append("</mime-info>\n");
            Directory.CreateDirectory(Path.GetDirectoryName(MimePackage)!);
            File.WriteAllText(MimePackage, xml.ToString());
            Run("update-mime-database", MimeFolder);
        }

        var mimeTypes = types.Select(t => t.MimeTypeFor(appId)).Distinct().ToList();
        var entry = new StringBuilder("[Desktop Entry]\nType=Application\nNoDisplay=true\n");
        entry.Append("Name=").Append(appName).Append('\n');
        entry.Append("Exec=").Append(Shortcuts.ExecOf(program, "%f")).Append('\n');
        if (icon.Length > 0) entry.Append("Icon=").Append(icon).Append('\n');
        entry.Append("MimeType=").Append(string.Join(';', mimeTypes)).Append(";\n");
        Directory.CreateDirectory(Applications);
        File.WriteAllText(Path.Combine(Applications, HandlerName), entry.ToString());
        Run("update-desktop-database", Applications);

        foreach (string mimeType in mimeTypes.Where(m => Output("xdg-mime", "query", "default", m).Length == 0))
        {
            Run("xdg-mime", "default", HandlerName, mimeType);
        }
    }

    private void RemoveOnLinux()
    {
        File.Delete(Path.Combine(Applications, HandlerName));
        if (File.Exists(MimePackage))
        {
            File.Delete(MimePackage);
            Run("update-mime-database", MimeFolder);
        }

        Run("update-desktop-database", Applications);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>Runs a tool the system may not have, waiting up to ten seconds. Its failure changes nothing the install needs.</summary>
    private static void Run(string tool, params string[] arguments) => Output(tool, arguments);

    private static string Output(string tool, params string[] arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(tool, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null) return "";
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (process.WaitForExit(10_000)) return output.GetAwaiter().GetResult().Trim();

            process.Kill();
            return "";
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return "";
        }
    }
}
