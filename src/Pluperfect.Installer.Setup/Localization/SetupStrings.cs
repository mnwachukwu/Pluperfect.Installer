using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pluperfect.Installer.Setup.Localization;

/// <summary>A language the installer speaks, by its code and its own name for itself.</summary>
public sealed record LanguageChoice(string Code, string Name);

/// <summary>Every string the installer shows, keyed by <c>nameof</c>, in the language picked.</summary>
public static partial class SetupStrings
{
#pragma warning disable CA1707 // Each name is its key in lang/*.json.
    public const string Window_Title = nameof(Window_Title);
    public const string Window_Installer = nameof(Window_Installer);
    public const string Language_Label = nameof(Language_Label);
    public const string License_Heading = nameof(License_Heading);
    public const string Button_Continue = nameof(Button_Continue);
    public const string Button_Install = nameof(Button_Install);
    public const string Button_Update = nameof(Button_Update);
    public const string Button_Open = nameof(Button_Open);
    public const string Button_TryAgain = nameof(Button_TryAgain);
    public const string Button_Change = nameof(Button_Change);
    public const string Button_Repair = nameof(Button_Repair);
    public const string Button_Uninstall = nameof(Button_Uninstall);
    public const string Button_Cancel = nameof(Button_Cancel);
    public const string Button_Close = nameof(Button_Close);
    public const string Button_Apply = nameof(Button_Apply);
    public const string Install_Folder = nameof(Install_Folder);
    public const string Install_Installed = nameof(Install_Installed);
    public const string Install_MenuShortcut = nameof(Install_MenuShortcut);
    public const string Install_DesktopShortcut = nameof(Install_DesktopShortcut);
    public const string Install_AppMenu = nameof(Install_AppMenu);
    public const string Install_Applications = nameof(Install_Applications);
    public const string Install_OpenWhenFinished = nameof(Install_OpenWhenFinished);
    public const string Install_Parts = nameof(Install_Parts);
    public const string Install_FileTypes = nameof(Install_FileTypes);
    public const string Status_Checking = nameof(Status_Checking);
    public const string Status_License = nameof(Status_License);
    public const string Status_Ready = nameof(Status_Ready);
    public const string Status_Update = nameof(Status_Update);
    public const string Status_Found = nameof(Status_Found);
    public const string Status_Installed = nameof(Status_Installed);
    public const string Status_Unpacking = nameof(Status_Unpacking);
    public const string Status_Finishing = nameof(Status_Finishing);
    public const string Status_Inspecting = nameof(Status_Inspecting);
    public const string Status_NothingToRepair = nameof(Status_NothingToRepair);
    public const string Status_Repaired = nameof(Status_Repaired);
    public const string Status_Uninstalling = nameof(Status_Uninstalling);
    public const string Status_Uninstalled = nameof(Status_Uninstalled);
    public const string Status_LeftBehind = nameof(Status_LeftBehind);
    public const string Status_KeptAside = nameof(Status_KeptAside);
    public const string Status_Changed = nameof(Status_Changed);
    public const string Question_Uninstall = nameof(Question_Uninstall);
    public const string Problem_DamagedInstaller = nameof(Problem_DamagedInstaller);
    public const string Problem_NoSpace = nameof(Problem_NoSpace);
    public const string Problem_AppOpen = nameof(Problem_AppOpen);
    public const string Problem_FileOpen = nameof(Problem_FileOpen);
    public const string Problem_NoPermission = nameof(Problem_NoPermission);
    public const string Problem_Other = nameof(Problem_Other);
#pragma warning restore CA1707

    public static readonly IReadOnlyList<LanguageChoice> Languages =
    [
        new("en", "English"),
        new("es", "Español"),
        new("fr", "Français"),
        new("pt", "Português"),
    ];

    private static Dictionary<string, string> _current = Load("en");

    /// <summary>The code of the language in use.</summary>
    public static string Current { get; private set; } = "en";

    /// <summary>The computer's language when the installer speaks it, and English otherwise.</summary>
    public static string ComputerLanguage()
    {
        string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Any(l => l.Code == language) ? language : "en";
    }

    /// <summary>Speaks <paramref name="code"/> from now on, or English for a language the installer does not have.</summary>
    public static void Use(string code)
    {
        Current = Languages.Any(l => l.Code == code) ? code : "en";
        _current = Load(Current);
    }

    /// <summary>A language's strings, in the order its file gives them.</summary>
    public static Dictionary<string, string> Load(string code)
    {
        using var file = typeof(SetupStrings).Assembly.GetManifestResourceStream($"lang/{code}.json")
                         ?? throw new InvalidOperationException($"There is no lang/{code}.json.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(file) ?? throw new InvalidOperationException($"lang/{code}.json is empty.");
    }

    public static string Get(string key) => _current[key];

    /// <summary>A string with each <c>{Name}</c> replaced by its value.</summary>
    public static string Format(string key, params (string Name, object Value)[] values) =>
        Placeholder().Replace(Get(key), m =>
        {
            string name = m.Groups[1].Value;
            foreach (var (n, v) in values)
            {
                if (n == name) return Convert.ToString(v, CultureInfo.CurrentCulture) ?? "";
            }

            return m.Value;
        });

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
