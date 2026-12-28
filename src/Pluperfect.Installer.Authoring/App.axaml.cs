using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Pluperfect.Installer.Authoring.ViewModels;

namespace Pluperfect.Installer.Authoring;

public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var main = new MainViewModel();
            desktop.MainWindow = new MainWindow { DataContext = main };
            if (desktop.Args is [var project, ..]) _ = main.OpenAsync(project);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
