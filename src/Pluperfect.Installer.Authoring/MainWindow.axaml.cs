using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Pluperfect.Installer.Authoring.ViewModels;
using Pluperfect.Installer.Setup;

namespace Pluperfect.Installer.Authoring;

public sealed partial class MainWindow : Window, IDialogs
{
    private static readonly FilePickerFileType ProjectType = new("Installer project") { Patterns = ["*" + InstallerProject.Extension] };

    private bool _mayClose;

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        using (var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("icon.png")!) Icon = new WindowIcon(icon);

        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainViewModel main) return;
            main.Dialogs = this;
            main.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.PreviewAccent)) SetupLook.Wear(this.FindControl<ThemeVariantScope>("PreviewScope")!.Resources, main.PreviewAccent);
            };
        };

        Closing += async (_, e) =>
        {
            if (_mayClose || DataContext is not MainViewModel main) return;
            e.Cancel = true;
            if (!await main.MayCloseAsync().ConfigureAwait(true)) return;
            _mayClose = true;
            Close();
        };
    }

    public async Task<string?> OpenProjectAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a project", AllowMultiple = false, FileTypeFilter = [ProjectType],
        }).ConfigureAwait(true);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveProjectAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the project", SuggestedFileName = suggestedName, DefaultExtension = InstallerProject.Extension.TrimStart('.'),
            FileTypeChoices = [ProjectType],
        }).ConfigureAwait(true);
        return file?.TryGetLocalPath();
    }

    public async Task<IReadOnlyList<string>> PickFilesAsync(string title, bool many, string? pattern)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = many, FileTypeFilter = pattern is null ? null : [new FilePickerFileType(pattern) { Patterns = [pattern] }],
        }).ConfigureAwait(true);
        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false }).ConfigureAwait(true);
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<SaveChoice> AskToSaveAsync(string name) =>
        await AskAsync($"Save the changes to {name}?", "Save", "Do not save", "Cancel").ConfigureAwait(true) switch
        {
            0 => SaveChoice.Save,
            1 => SaveChoice.DoNotSave,
            _ => SaveChoice.Cancel,
        };

    public Task TellAsync(string message) => AskAsync(message, "OK");

    /// <summary>Asks a question with these answers, the first one foremost. Closing the window gives the last answer.</summary>
    private async Task<int> AskAsync(string message, params string[] answers)
    {
        var dialog = new Window
        {
            Title = MainViewModel.AppName, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = FontFamily, FontSize = FontSize,
        };
        int chosen = answers.Length - 1;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < answers.Length; i++)
        {
            int answer = i;
            var button = new Button { Content = answers[i], MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = i == 0 };
            if (i == 0) button.Classes.Add("accent");
            button.Click += (_, _) =>
            {
                chosen = answer;
                dialog.Close();
            };
            buttons.Children.Add(button);
        }

        dialog.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(24), Spacing = 20,
            Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }, buttons },
        };
        await dialog.ShowDialog(this).ConfigureAwait(true);
        return chosen;
    }

    private void Exit(object? sender, RoutedEventArgs e) => Close();
}
