using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer;

/// <summary>A program's shortcuts: the Start menu and the desktop on Windows, and the applications menu on Linux. On macOS, <see cref="MacApp"/> adds one to Applications.</summary>
public sealed partial class Shortcuts(string menuFolder, string desktopFolder)
{
    /// <summary>The folders this user's own shortcuts are in.</summary>
    public static Shortcuts ForThisUser() => OperatingSystem.IsWindows()
        ? new(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))
        : new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "applications"), "");

    /// <summary>
    /// Adds them, leaving alone a shortcut of the same name to some other program. <paramref name="icon"/> is a program or icon file on
    /// Windows and a PNG on Linux, or empty for none. <paramref name="categories"/> are the Linux menu's, separated by semicolons.
    /// </summary>
    public void Create(string name, string program, string icon, string categories, bool inMenu, bool onDesktop)
    {
        if (OperatingSystem.IsWindows())
        {
            if (inMenu) WriteLink(Path.Combine(menuFolder, name + ".lnk"), program, icon);
            if (onDesktop) WriteLink(Path.Combine(desktopFolder, name + ".lnk"), program, icon);
        }
        else if (OperatingSystem.IsLinux() && inMenu)
        {
            string path = EntryOf(name);
            if (File.Exists(path) && ProgramOf(path) is { } target && File.Exists(target) && !PathComparison.SameLocation(target, program)) return;

            Directory.CreateDirectory(menuFolder);
            var entry = new StringBuilder();
            entry.Append("[Desktop Entry]\nType=Application\n");
            entry.Append("Name=").Append(name).Append('\n');
            entry.Append("Exec=").Append(ExecOf(program)).Append('\n');
            if (icon.Length > 0) entry.Append("Icon=").Append(icon).Append('\n');
            if (categories.Length > 0) entry.Append("Categories=").Append(categories.TrimEnd(';')).Append(";\n");
            entry.Append(ProgramKey).Append(program).Append('\n');
            File.WriteAllText(path, entry.ToString());
        }
    }

    /// <summary>Deletes the ones of this name that start <paramref name="program"/>.</summary>
    public void Remove(string name, string program)
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (string link in new[] { Path.Combine(menuFolder, name + ".lnk"), Path.Combine(desktopFolder, name + ".lnk") })
            {
                if (File.Exists(link) && PathComparison.SameLocation(TargetOf(link), program)) File.Delete(link);
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            string path = EntryOf(name);
            if (File.Exists(path) && PathComparison.SameLocation(ProgramOf(path), program)) File.Delete(path);
        }
    }

    /// <summary>A desktop entry's Exec value that starts <paramref name="program"/>, quoted, with <paramref name="arguments"/> after it.</summary>
    internal static string ExecOf(string program, string arguments = "") =>
        $"\"{Special().Replace(program, @"\\$0").Replace("%", "%%", StringComparison.Ordinal)}\"" + (arguments.Length > 0 ? " " + arguments : "");

    /// <summary>The program a desktop entry this class wrote starts, or null.</summary>
    internal static string? ProgramOf(string entry) =>
        File.ReadLines(entry).FirstOrDefault(l => l.StartsWith(ProgramKey, StringComparison.Ordinal))?[ProgramKey.Length..];

    /// <summary>The program a Windows shortcut starts.</summary>
    [SupportedOSPlatform("windows")]
    public static string TargetOf(string link)
    {
        var shell = (IShellLink)new ShellLink();
        ((IPersistFile)shell).Load(link, 0);
        var target = new StringBuilder(1024);
        shell.GetPath(target, target.Capacity, 0, 0);
        return target.ToString();
    }

    [SupportedOSPlatform("windows")]
    private static void WriteLink(string link, string program, string icon)
    {
        if (File.Exists(link) && TargetOf(link) is var target && File.Exists(target) && !PathComparison.SameLocation(target, program)) return;

        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var shell = (IShellLink)new ShellLink();
        shell.SetPath(program);
        shell.SetWorkingDirectory(Path.GetDirectoryName(program)!);
        if (icon.Length > 0) shell.SetIconLocation(icon, 0);
        ((IPersistFile)shell).Save(link, fRemember: true);
    }

    /// <summary>A key of the installer's own in a desktop entry, which the desktop ignores.</summary>
    private const string ProgramKey = "X-Pluperfect-Program=";

    private string EntryOf(string name) => Path.Combine(menuFolder, EntryName(name) + ".desktop");

    /// <summary>A desktop entry's file name: lowercase letters and digits, with a hyphen for anything else.</summary>
    internal static string EntryName(string name) =>
        string.Join('-', NotLetterOrDigit().Split(name.ToLowerInvariant()).Where(s => s.Length > 0)) is { Length: > 0 } clean ? clean : "app";

    /// <summary>What a desktop entry's quoted program name has to escape.</summary>
    [GeneratedRegex("""["`$\\]""")]
    private static partial Regex Special();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotLetterOrDigit();

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    // Every member up to the last one used, in order, since COM calls them by position.
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, nint data, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder icon, int size, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string icon, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(nint window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
