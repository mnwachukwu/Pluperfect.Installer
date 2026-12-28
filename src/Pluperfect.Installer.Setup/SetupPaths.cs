namespace Pluperfect.Installer.Setup;

/// <summary>
/// Where an app installs unless the person picks somewhere, and where the installer remembers the install. <paramref name="App"/> is
/// where the app itself goes when that is fixed, as it is on macOS, or null for a folder inside the install's.
/// </summary>
public sealed record SetupPaths(string DefaultRoot, string Remembered, string? App = null)
{
    /// <summary>This user's own folders, so an install needs no administrator.</summary>
    public static SetupPaths ForThisUser(SetupInfo info)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string folder = PortableFileName.Sanitize(info.Name);
        if (OperatingSystem.IsWindows())
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new(Path.Combine(local, "Programs", folder), Path.Combine(local, "Pluperfect.Installer", info.Id + ".json"));
        }

        if (OperatingSystem.IsMacOS())
        {
            string support = Path.Combine(home, "Library", "Application Support");
            return new(Path.Combine(support, folder), Path.Combine(support, "Pluperfect.Installer", info.Id + ".json"),
                Path.Combine(home, "Applications", folder + ".app"));
        }

        string data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".local", "share");
        return new(Path.Combine(data, info.Id), Path.Combine(data, "pluperfect-installer", info.Id + ".json"));
    }
}
