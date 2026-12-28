using Microsoft.Win32;
using System.Globalization;
using System.Runtime.Versioning;

namespace Pluperfect.Installer;

/// <summary>An app's line in Windows' list of installed apps, for this user only, so it needs no administrator.</summary>
public static class UninstallEntry
{
    private const string Apps = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    /// <summary>Writes the entry under <paramref name="key"/>. <paramref name="quiet"/> is the uninstall without a window, or null when the app offers none.</summary>
    [SupportedOSPlatform("windows")]
    public static void Write(string key, string name, string publisher, string version, string uninstaller, string uninstall, string? quiet, long size)
    {
        using var entry = Registry.CurrentUser.CreateSubKey(Apps + key);
        entry.SetValue("DisplayName", name);
        entry.SetValue("DisplayIcon", uninstaller);
        entry.SetValue("DisplayVersion", version);
        if (publisher.Length > 0) entry.SetValue("Publisher", publisher);
        entry.SetValue("InstallLocation", Path.GetDirectoryName(uninstaller)!);
        entry.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        entry.SetValue("UninstallString", uninstall);
        if (quiet is not null) entry.SetValue("QuietUninstallString", quiet);
        else entry.DeleteValue("QuietUninstallString", throwOnMissingValue: false);
        entry.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
        entry.SetValue("NoModify", 1, RegistryValueKind.DWord);
        entry.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    [SupportedOSPlatform("windows")]
    public static void Remove(string key) => Registry.CurrentUser.DeleteSubKeyTree(Apps + key, throwOnMissingSubKey: false);
}
