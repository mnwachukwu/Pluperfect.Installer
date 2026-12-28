using System.Diagnostics;

namespace Pluperfect.Installer.Setup;

/// <summary>What the installer does to the computer outside the install.</summary>
public interface IDesktop
{
    void Start(string program, params string[] arguments);

    /// <summary>
    /// Adds a shortcut that starts <paramref name="program"/>. <paramref name="root"/> is the install's folder, which holds the uninstaller
    /// and anything the shortcut needs. <paramref name="isApp"/> is whether it starts the app itself, which on macOS is in Applications already.
    /// </summary>
    void AddShortcut(string root, string name, string program, bool isApp, string uninstaller, string version, bool inMenu, bool onDesktop);

    void RemoveShortcut(string root, string name, string program);

    /// <summary>Has <paramref name="program"/> open the file types.</summary>
    void AddFileTypes(string root, IReadOnlyList<SetupFileType> types, string program, string uninstaller);

    void RemoveFileTypes(IReadOnlyList<SetupFileType> types, string program);

    /// <summary>Puts the app in Windows' list of installed apps, or brings its entry up to date.</summary>
    void List(string uninstaller, string version, long size);

    /// <summary>Takes away the entry, and anything else the install put in <paramref name="root"/> for the desktop.</summary>
    void Unlist(string root);

    /// <summary>Deletes a program once it closes, then its folder if nothing else is in it.</summary>
    void DeleteAfterExit(string program);
}

public sealed class Desktop(SetupInfo info) : IDesktop
{
    private const string LinuxIcon = "icon.png";

    private readonly Shortcuts _shortcuts = Shortcuts.ForThisUser();
    private readonly FileTypes _fileTypes = FileTypes.ForThisUser(info.Id, info.Name);

    public void Start(string program, params string[] arguments)
    {
        if (OperatingSystem.IsMacOS() && MacApp.AppOf(program) is { } app)
        {
            var open = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            open.ArgumentList.Add(app);
            if (arguments.Length > 0) open.ArgumentList.Add("--args");
            foreach (string argument in arguments) open.ArgumentList.Add(argument);
            Process.Start(open)?.Dispose();
            return;
        }

        Process.Start(new ProcessStartInfo(program, arguments) { WorkingDirectory = Path.GetDirectoryName(program)!, UseShellExecute = false })?.Dispose();
    }

    public void AddShortcut(string root, string name, string program, bool isApp, string uninstaller, string version, bool inMenu, bool onDesktop)
    {
        if (OperatingSystem.IsMacOS())
        {
            if (isApp || !inMenu) return;
            string plist = MacApp.Plist(MacApp.Template, MacApp.StarterProgram, name, version, $"{info.Identifier}.{Shortcuts.EntryName(name)}");
            string? appIcon = MacApp.AppOf(program) is { } app ? Path.Combine(app, MacApp.Icon) : null;
            using var icon = File.Exists(appIcon) ? File.OpenRead(appIcon) : null;
            MacApp.AddStarter(Applications, name, program, plist, icon);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            _shortcuts.Create(name, program, isApp ? LinuxIconIn(root) : "", info.LinuxCategories, inMenu, onDesktop);
            return;
        }

        // The uninstaller carries the app's icon, which the app's own program may not.
        _shortcuts.Create(name, program, isApp && info.Icon is not null ? uninstaller : "", "", inMenu, onDesktop);
    }

    public void RemoveShortcut(string root, string name, string program)
    {
        _shortcuts.Remove(name, program);
        if (OperatingSystem.IsMacOS()) MacApp.RemoveStarter(Applications, name, program);
    }

    public void AddFileTypes(string root, IReadOnlyList<SetupFileType> types, string program, string uninstaller) =>
        _fileTypes.Add(types, program,
            OperatingSystem.IsWindows() ? (info.Icon is null ? "" : uninstaller) : OperatingSystem.IsLinux() ? LinuxIconIn(root) : "");

    public void RemoveFileTypes(IReadOnlyList<SetupFileType> types, string program) => _fileTypes.Remove(types, program);

    public void List(string uninstaller, string version, long size)
    {
        if (!OperatingSystem.IsWindows()) return;
        string uninstall = $"\"{uninstaller}\" {SetupArguments.UninstallFlag}";
        UninstallEntry.Write(info.Id, info.Name, info.Publisher, version, uninstaller, uninstall,
            info.AllowsQuiet ? $"{uninstall} {SetupArguments.QuietFlag}" : null, size);
    }

    public void Unlist(string root)
    {
        File.Delete(Path.Combine(root, LinuxIcon));
        if (OperatingSystem.IsWindows()) UninstallEntry.Remove(info.Id);
    }

    public void DeleteAfterExit(string program) => ProgramFile.DeleteAfterExit(program);

    /// <summary>The app's icon as a file in the install's folder, for the Linux desktop, or empty when it has none.</summary>
    private string LinuxIconIn(string root)
    {
        if (info.Icon is not { } png) return "";
        string icon = Path.Combine(root, LinuxIcon);
        File.WriteAllBytes(icon, [.. png]);
        return icon;
    }

    private static string Applications => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications");
}
