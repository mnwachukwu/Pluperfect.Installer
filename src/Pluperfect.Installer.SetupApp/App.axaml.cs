using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Pluperfect.Installer.Setup;
using Pluperfect.Installer.Setup.ViewModels;

namespace Pluperfect.Installer.SetupApp;

public sealed partial class App : Application
{
    /// <summary>Set by <see cref="Program"/> before the window opens.</summary>
    internal static SetupViewModel? Setup { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Setup is { } setup)
        {
            RequestedThemeVariant = SetupLook.ThemeOf(setup.Info.Theme);
            SetupLook.Wear(Resources, setup.Info.Accent);
            var window = new SetupWindow { DataContext = setup };
            desktop.MainWindow = window;
            setup.Close = window.Close;
            desktop.Exit += (_, _) => setup.Stop();
            _ = setup.OpenAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
