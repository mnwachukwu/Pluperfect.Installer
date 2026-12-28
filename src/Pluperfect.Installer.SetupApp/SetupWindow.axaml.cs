using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Pluperfect.Installer.Setup.ViewModels;

namespace Pluperfect.Installer.SetupApp;

public sealed partial class SetupWindow : Window
{
    public SetupWindow()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not SetupViewModel { Info.Icon: { } png }) return;
            using var picture = new MemoryStream([.. png]);
            Icon = new WindowIcon(picture);
        };
    }
}
