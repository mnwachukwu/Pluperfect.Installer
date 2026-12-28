using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Pluperfect.Installer.Setup.ViewModels;

namespace Pluperfect.Installer.Setup.Views;

/// <summary>Everything inside the installer's window, which the authoring app also shows as its preview.</summary>
public sealed partial class SetupView : UserControl
{
    public SetupView()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not SetupViewModel setup) return;
            setup.PickFolder = PickFolderAsync;
            var image = this.FindControl<Image>("AppIcon")!;
            image.IsVisible = setup.Info.Icon is not null;
            if (setup.Info.Icon is not { } png) return;
            using var picture = new MemoryStream([.. png]);
            image.Source = new Bitmap(picture);
        };
    }

    /// <summary>The folder may not exist yet, so the picker starts in the one it will be made in.</summary>
    private async Task<string?> PickFolderAsync(string from)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var start = await storage.TryGetFolderFromPathAsync(Path.GetDirectoryName(from) ?? from);
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, SuggestedStartLocation = start });
        return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
    }
}
