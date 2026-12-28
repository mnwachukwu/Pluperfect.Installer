using Pluperfect.Installer.Setup.Localization;
using System.ComponentModel;

namespace Pluperfect.Installer.Setup;

/// <summary>An install or uninstall with no window, for scripts. Problems go to <c>errors</c>, in English.</summary>
public static class QuietSetup
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int Refused = 2;

    public static int Run(AppSetup setup, SetupArguments arguments, TextWriter errors)
    {
        if (!setup.Info.AllowsQuiet)
        {
            errors.WriteLine($"{setup.Info.Name}'s installer does not offer an install without a window.");
            return Refused;
        }

        if (arguments.Problem is { } problem)
        {
            errors.WriteLine(problem);
            return Refused;
        }

        try
        {
            return arguments.Uninstall ? Uninstall(setup, errors) : Install(setup, arguments, errors);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            errors.WriteLine(e.Message);
            return Failed;
        }
    }

    private static int Install(AppSetup setup, SetupArguments arguments, TextWriter errors)
    {
        if (!setup.HasRelease)
        {
            errors.WriteLine("This program carries nothing to install.");
            return Refused;
        }

        if (arguments.Folder is { } folder)
        {
            if (!setup.CanChooseFolder)
            {
                errors.WriteLine($"{SetupArguments.FolderFlag} cannot be used on macOS, where apps go in Applications.");
                return Refused;
            }

            string root = setup.RootIn(Path.GetFullPath(folder));
            if (setup.IsStarted && !PathComparison.SameLocation(root, setup.Root))
            {
                errors.WriteLine($"{setup.Info.Name} is already installed in {setup.Root}. Uninstall it to install it somewhere else.");
                return Refused;
            }

            setup.Choose(root);
        }

        var parts = arguments.Parts ?? setup.ChosenParts;
        if (parts.FirstOrDefault(p => setup.Info.Parts.All(known => known.Id != p)) is { } unknown)
        {
            errors.WriteLine(setup.Info.Parts.Count == 0
                ? $"{setup.Info.Name}'s installer has no parts to choose, so '{unknown}' is not one."
                : $"'{unknown}' is not one of the parts. They are {string.Join(", ", setup.Info.Parts.Select(p => p.Id))}.");
            return Refused;
        }

        var plan = setup.CheckAsync(parts).GetAwaiter().GetResult();
        var choices = new InstallChoices(arguments.MenuShortcut, arguments.DesktopShortcut, arguments.FileTypes, parts,
            setup.Language ?? SetupStrings.ComputerLanguage());
        var kept = setup.InstallAsync(plan, choices).GetAwaiter().GetResult();
        foreach (string aside in kept) errors.WriteLine($"Moved aside, since it was in the way: {aside}");
        if (arguments.Open) setup.Open();
        return Done;
    }

    private static int Uninstall(AppSetup setup, TextWriter errors)
    {
        if (!setup.IsStarted)
        {
            errors.WriteLine($"{setup.Info.Name} is not installed.");
            return Refused;
        }

        if (setup.Uninstall() is { } left) errors.WriteLine($"Files that were added are still in {left}");
        setup.Leave();
        return Done;
    }
}
