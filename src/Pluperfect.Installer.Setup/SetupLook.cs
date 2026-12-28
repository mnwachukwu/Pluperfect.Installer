using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Pluperfect.Installer.Setup;

/// <summary>The app's theme and accent color, put on the whole installer or on the preview of one.</summary>
public static class SetupLook
{
    private static readonly string[] BackgroundKeys = ["AccentButtonBackground", "CheckBoxCheckBackgroundFillChecked", "SystemControlHighlightAccentBrush"];

    private static readonly string[] PointerOverKeys = ["AccentButtonBackgroundPointerOver", "CheckBoxCheckBackgroundFillCheckedPointerOver"];

    private static readonly string[] PressedKeys = ["AccentButtonBackgroundPressed", "CheckBoxCheckBackgroundFillCheckedPressed"];

    private static readonly string[] ForegroundKeys =
    [
        "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed",
        "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed",
    ];

    private static readonly string[] ColorKeys =
    [
        "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
        "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3",
    ];

    public static ThemeVariant ThemeOf(string theme) => theme switch
    {
        "Light" => ThemeVariant.Light,
        "Dark" => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>Puts <paramref name="accent"/>, such as <c>#4FC3F7</c>, in <paramref name="resources"/>, or takes it out when it is empty or not a color.</summary>
    public static void Wear(IResourceDictionary resources, string accent)
    {
        foreach (string key in BackgroundKeys.Concat(PointerOverKeys).Concat(PressedKeys).Concat(ForegroundKeys).Concat(ColorKeys)) resources.Remove(key);
        if (!Color.TryParse(accent, out var color)) return;

        var colors = new[] { color, Mix(color, Colors.White, 0.15), Mix(color, Colors.White, 0.3), Mix(color, Colors.White, 0.45),
                             Mix(color, Colors.Black, 0.15), Mix(color, Colors.Black, 0.3), Mix(color, Colors.Black, 0.45) };
        for (int i = 0; i < ColorKeys.Length; i++) resources[ColorKeys[i]] = colors[i];

        foreach (string key in BackgroundKeys) resources[key] = new SolidColorBrush(color);
        foreach (string key in PointerOverKeys) resources[key] = new SolidColorBrush(colors[1]);
        foreach (string key in PressedKeys) resources[key] = new SolidColorBrush(colors[4]);
        var text = Lightness(color) > 0.6 ? Colors.Black : Colors.White;
        foreach (string key in ForegroundKeys) resources[key] = new SolidColorBrush(text);
    }

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * amount), (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));

    private static double Lightness(Color color) => (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255;
}
