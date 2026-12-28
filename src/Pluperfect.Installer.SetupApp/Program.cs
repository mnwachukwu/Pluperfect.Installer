using Avalonia;
using Pluperfect.Installer.Setup;
using Pluperfect.Installer.Setup.Localization;
using Pluperfect.Installer.Setup.ViewModels;

namespace Pluperfect.Installer.SetupApp;

internal static class Program
{
    /// <summary>An installer that cannot say which app it installs, which the window names Installer.</summary>
    private static readonly SetupInfo Damaged = new("setup", "", "", "dev.pluperfect.installer.setup");

    [STAThread]
    public static int Main(string[] args)
    {
        var arguments = SetupArguments.Parse(args);
        string? program = Environment.ProcessPath;
        using var carried = program is null ? null : CarriedRelease.In(program, ReleaseManifest.ThisPlatform);
        var found = Open(program, carried);

        if (arguments.Quiet)
        {
            if (found is not null) return QuietSetup.Run(found, arguments, Console.Error);
            Console.Error.WriteLine("This installer is damaged, so nothing was installed. Please get a new copy of it.");
            return QuietSetup.Failed;
        }

        ISetup setup = (ISetup?)found ?? new PreviewSetup(Damaged, null);
        SetupStrings.Use(setup.Language ?? SetupStrings.ComputerLanguage());
        using var model = new SetupViewModel(setup, arguments.Uninstall);
        App.Setup = model;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>The install of the app this program carries, or null when it carries nothing it can read.</summary>
    private static AppSetup? Open(string? program, CarriedRelease? carried)
    {
        try
        {
            return carried?.Info is { } info ? new AppSetup(info, SetupPaths.ForThisUser(info), new Desktop(info), program, carried) : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The XAML previewer requires this exact name and signature.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
