using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pluperfect.Installer.Setup.Localization;
using System.ComponentModel;
using System.Globalization;

#pragma warning disable CA1822 // A binding reads instance properties only.

namespace Pluperfect.Installer.Setup.ViewModels;

public enum SetupPage
{
    Checking,
    License,
    Install,
    Update,
    Installed,
    Working,
    Problem,
    AskUninstall,
    Uninstalling,
    Uninstalled,
}

/// <summary>A part of the app the person can leave out.</summary>
public sealed partial class PartChoice(SetupPart part, string size, bool chosen, Action changed) : ObservableObject
{
    public string Id => part.Id;
    public string Name => part.Name;
    public string Description => part.Description;
    public bool HasDescription => part.Description.Length > 0;
    public string Size => size;

    [ObservableProperty]
    private bool _isChosen = chosen;

    partial void OnIsChosenChanged(bool value) => changed();
}

/// <summary>The installer's window: one message and one main button, both decided by the page.</summary>
/// <param name="askToUninstall">Started from Windows' list of installed apps, to uninstall.</param>
public sealed partial class SetupViewModel : ObservableObject, IDisposable
{
    private readonly ISetup _setup;
    private readonly CancellationTokenSource _closing = new();
    private bool _askToUninstall;
    private bool _licenseRead;
    private ReleasePlan? _plan;
    private InstalledRelease? _installed;

    /// <summary>The message, built again whenever the language changes.</summary>
    private Func<string> _say = () => "";

    public SetupViewModel(ISetup setup, bool askToUninstall = false)
    {
        _setup = setup;
        _askToUninstall = askToUninstall;
        var chosen = setup.ChosenParts;
        var sizes = setup.Release?.Files.Where(f => f.Part is not null).GroupBy(f => f.Part!).ToDictionary(g => g.Key, g => g.Sum(f => f.Size));
        Parts = [.. setup.Info.Parts.Select(p => new PartChoice(p, sizes is null ? "" : SizeOf(sizes.GetValueOrDefault(p.Id)), chosen.Contains(p.Id), PartsChanged))];
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MainLabel), nameof(HasMain), nameof(IsBusy), nameof(ShowsLicense), nameof(ShowsPlace),
        nameof(CanPickFolder), nameof(ShowsParts), nameof(ShowsMenuShortcut), nameof(ShowsDesktopShortcut), nameof(ShowsFileTypes),
        nameof(CanOpenWhenFinished), nameof(CanLookAfter), nameof(CanRepair), nameof(IsAsking), nameof(FolderLabel), nameof(Byline))]
    private SetupPage _page;

    /// <summary>From 0 to 100, or below 0 while there is nothing to measure.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnmeasured))]
    private double _percent = -1;

    [ObservableProperty]
    private bool _wantsMenuShortcut = true;

    [ObservableProperty]
    private bool _wantsDesktopShortcut = true;

    [ObservableProperty]
    private bool _wantsFileTypes = true;

    [ObservableProperty]
    private bool _wantsToOpen = true;

    /// <summary>Asks the person for a folder, starting from the one given.</summary>
    public Func<string, Task<string?>>? PickFolder { get; set; }

    public Action? Close { get; set; }

    public SetupInfo Info => _setup.Info;

    public IReadOnlyList<PartChoice> Parts { get; }

    public IReadOnlyList<LanguageChoice> Languages => SetupStrings.Languages;

    public LanguageChoice Language
    {
        get => SetupStrings.Languages.First(l => l.Code == SetupStrings.Current);
        set
        {
            if (value is null || value.Code == SetupStrings.Current) return;
            SetupStrings.Use(value.Code);
            _setup.RememberLanguage(value.Code);
            Relabel();
        }
    }

    /// <summary>An installer that cannot say which app it installs goes by Installer.</summary>
    public string Title => Info.Name.Length > 0 ? Say(SetupStrings.Window_Title) : AppName;
    public string AppName => Info.Name.Length > 0 ? Info.Name : SetupStrings.Get(SetupStrings.Window_Installer);
    public string LanguageLabel => SetupStrings.Get(SetupStrings.Language_Label);
    public string LicenseHeading => SetupStrings.Get(SetupStrings.License_Heading);
    public string License => Info.License ?? "";
    public string FolderLabel => SetupStrings.Get(_installed is null ? SetupStrings.Install_Folder : SetupStrings.Install_Installed);
    public string PartsLabel => SetupStrings.Get(SetupStrings.Install_Parts);
    public string MenuShortcutLabel => SetupStrings.Get(
        OperatingSystem.IsWindows() ? SetupStrings.Install_MenuShortcut
        : OperatingSystem.IsMacOS() ? SetupStrings.Install_Applications
        : SetupStrings.Install_AppMenu);
    public string DesktopShortcutLabel => SetupStrings.Get(SetupStrings.Install_DesktopShortcut);
    public string FileTypesLabel => SetupStrings.Format(SetupStrings.Install_FileTypes,
        ("Types", string.Join(", ", Info.FileTypes.Select(t => t.Extension))), ("App", AppName));
    public string OpenWhenFinishedLabel => Say(SetupStrings.Install_OpenWhenFinished);
    public string ChangeLabel => SetupStrings.Get(SetupStrings.Button_Change);
    public string RepairLabel => SetupStrings.Get(SetupStrings.Button_Repair);
    public string UninstallLabel => SetupStrings.Get(SetupStrings.Button_Uninstall);
    public string CancelLabel => SetupStrings.Get(SetupStrings.Button_Cancel);
    public string Message => _say();

    /// <summary>The version here, then the one this installer brings while it would change it, then the publisher.</summary>
    public string Byline => string.Join(" · ", new[] { Versions(), Info.Publisher }.Where(s => s.Length > 0));

    public string Folder => _setup.Location;
    public bool IsBusy => Page is SetupPage.Checking or SetupPage.Working or SetupPage.Uninstalling;
    public bool IsUnmeasured => Percent < 0;
    public bool HasMain => !IsBusy;
    public bool ShowsLicense => Page == SetupPage.License;
    public bool ShowsPlace => Page is SetupPage.Install or SetupPage.Update or SetupPage.Installed or SetupPage.Working;
    public bool CanPickFolder => Choosing && _setup.CanChooseFolder;
    public bool ShowsParts => Parts.Count > 0 && _setup.HasRelease && Page is SetupPage.Install or SetupPage.Update or SetupPage.Installed;
    public bool ShowsMenuShortcut => Choosing && Info.Shortcuts.Any(s => s.Menu);
    public bool ShowsDesktopShortcut => Choosing && OperatingSystem.IsWindows() && Info.Shortcuts.Any(s => s.Desktop);
    public bool ShowsFileTypes => Choosing && !OperatingSystem.IsMacOS() && Info.FileTypes.Count > 0;
    public bool CanOpenWhenFinished => Info.OffersOpenWhenFinished && Page is SetupPage.Install or SetupPage.Update;
    public bool CanLookAfter => Page == SetupPage.Installed;
    public bool CanRepair => CanLookAfter && _setup.HasRelease;
    public bool IsAsking => Page == SetupPage.AskUninstall;

    /// <summary>Whether the person has changed which parts an install has.</summary>
    public bool HasChangedParts => _installed is not null && !ChosenParts.ToHashSet().SetEquals(_setup.ChosenParts);

    public string MainLabel => SetupStrings.Get(Page switch
    {
        SetupPage.License => SetupStrings.Button_Continue,
        SetupPage.Install => SetupStrings.Button_Install,
        SetupPage.Update => SetupStrings.Button_Update,
        SetupPage.Installed when HasChangedParts => SetupStrings.Button_Apply,
        SetupPage.Installed => SetupStrings.Button_Open,
        SetupPage.Problem => SetupStrings.Button_TryAgain,
        SetupPage.AskUninstall => SetupStrings.Button_Uninstall,
        _ => SetupStrings.Button_Close,
    });

    /// <summary>Shortcuts and file types are chosen once, before the install is remembered.</summary>
    private bool Choosing => Page is SetupPage.Install or SetupPage.Update && !_setup.IsRemembered;

    private IReadOnlyList<string> ChosenParts => [.. Parts.Where(p => p.IsChosen).Select(p => p.Id)];

    /// <summary>Compares the install with what this installer carries, and offers what there is to do.</summary>
    public Task OpenAsync() => GuardAsync(async () =>
    {
        _installed = await Task.Run(() => _setup.Installed).ConfigureAwait(true);
        if (_askToUninstall && _setup.IsStarted)
        {
            _askToUninstall = false;
            AskToUninstall();
            return;
        }

        if (!_setup.HasRelease)
        {
            if (_setup.IsInstalled) Show(SetupPage.Installed, () => Say(SetupStrings.Status_Installed));
            else Show(SetupPage.Problem, () => SetupStrings.Get(SetupStrings.Problem_DamagedInstaller));
            return;
        }

        Show(SetupPage.Checking, () => SetupStrings.Get(SetupStrings.Status_Checking));
        var parts = ChosenParts;
        _plan = await Task.Run(() => _setup.CheckAsync(parts, cancel: _closing.Token)).ConfigureAwait(true);
        Offer();
    });

    public void AskToUninstall() => Show(SetupPage.AskUninstall, () => Say(SetupStrings.Question_Uninstall));

    /// <summary>Shows a page as it looks partway through, without doing its work, for an installer being made.</summary>
    public void Preview(SetupPage page)
    {
        var release = _setup.Release;
        _installed = page is SetupPage.Installed or SetupPage.Update or SetupPage.AskUninstall && release is not null
            ? new InstalledRelease(release.Release, release.Version, release.Run, [])
            : null;
        _plan = release is null ? null : new ReleasePlan(release, page == SetupPage.Installed ? [] : release.Files, []);
        long total = release?.Files.Sum(f => f.Size) ?? 0;
        Show(page, page switch
        {
            SetupPage.Checking => () => SetupStrings.Get(SetupStrings.Status_Checking),
            SetupPage.License => () => SetupStrings.Get(SetupStrings.Status_License),
            SetupPage.Install => () => SetupStrings.Get(SetupStrings.Status_Ready),
            SetupPage.Update => () => SetupStrings.Get(SetupStrings.Status_Update),
            SetupPage.Installed => () => Say(SetupStrings.Status_Installed),
            SetupPage.Working => () => SetupStrings.Format(SetupStrings.Status_Unpacking, ("Done", SizeOf(total * 2 / 5)), ("Total", SizeOf(total))),
            SetupPage.Problem => () => SetupStrings.Get(SetupStrings.Problem_DamagedInstaller),
            SetupPage.AskUninstall => () => Say(SetupStrings.Question_Uninstall),
            SetupPage.Uninstalling => () => SetupStrings.Get(SetupStrings.Status_Uninstalling),
            _ => () => Say(SetupStrings.Status_Uninstalled),
        });
        if (page == SetupPage.Working) Percent = 40;
        Relabel();
    }

    /// <summary>Reads every label again, after the language changes.</summary>
    public void Relabel() => OnPropertyChanged(string.Empty);

    /// <summary>Stops the work as the window closes.</summary>
    public void Stop()
    {
        _closing.Cancel();
        _setup.Leave();
    }

    public void Dispose() => _closing.Dispose();

    [RelayCommand]
    private Task MainAsync() => GuardAsync(async () =>
    {
        switch (Page)
        {
            case SetupPage.License:
                _licenseRead = true;
                Offer();
                break;
            case SetupPage.Install or SetupPage.Update:
                await InstallAsync().ConfigureAwait(true);
                break;
            case SetupPage.Installed when HasChangedParts:
                await InstallAsync().ConfigureAwait(true);
                break;
            case SetupPage.Installed:
                _setup.Open();
                Close?.Invoke();
                break;
            case SetupPage.Problem:
                await OpenAsync().ConfigureAwait(true);
                break;
            case SetupPage.AskUninstall:
                await UninstallAsync().ConfigureAwait(true);
                break;
            default:
                Close?.Invoke();
                break;
        }
    });

    [RelayCommand]
    private async Task ChangeFolderAsync()
    {
        if (PickFolder is null || await PickFolder(_setup.Root).ConfigureAwait(true) is not { } picked) return;
        _setup.Choose(picked);
        OnPropertyChanged(nameof(Folder));
        await OpenAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private Task RepairAsync() => GuardAsync(async () =>
    {
        Show(SetupPage.Working, () => SetupStrings.Format(SetupStrings.Status_Inspecting, ("Percent", 0)));
        var reading = Report(p => () => SetupStrings.Format(SetupStrings.Status_Inspecting, ("Percent", 100 * p.Done / Math.Max(1, p.Total))));
        var parts = _setup.ChosenParts;
        var plan = await Task.Run(() => _setup.CheckAsync(parts, repair: true, reading, _closing.Token)).ConfigureAwait(true);
        if (plan.IsCurrent)
        {
            Show(SetupPage.Installed, () => SetupStrings.Get(SetupStrings.Status_NothingToRepair));
            return;
        }

        int count = plan.Files.Count + plan.Removed.Count;
        var kept = await PutInPlaceAsync(plan, parts).ConfigureAwait(true);
        Show(SetupPage.Installed, kept.Count > 0 ? KeptAside() : () => SetupStrings.Format(SetupStrings.Status_Repaired, ("Count", count)));
    });

    [RelayCommand]
    private void Uninstall() => AskToUninstall();

    [RelayCommand]
    private Task CancelAsync() => OpenAsync();

    // ── The work ─────────────────────────────────────────────────────────────

    /// <summary>A first install shows the license before anything else, when the app has one.</summary>
    private void Offer()
    {
        if (!_setup.IsStarted && Info.License is not null && !_licenseRead)
            Show(SetupPage.License, () => SetupStrings.Get(SetupStrings.Status_License));
        else if (_setup.IsInstalled && _plan!.IsCurrent)
            Show(SetupPage.Installed, () => Say(SetupStrings.Status_Installed));
        else if (_setup.IsStarted && !_setup.IsRemembered)
            Show(SetupPage.Update, () => Say(SetupStrings.Status_Found));
        else if (_setup.IsStarted)
            Show(SetupPage.Update, () => SetupStrings.Get(SetupStrings.Status_Update));
        else
            Show(SetupPage.Install, () => SetupStrings.Get(SetupStrings.Status_Ready));
    }

    private void PartsChanged()
    {
        OnPropertyChanged(nameof(HasChangedParts));
        OnPropertyChanged(nameof(MainLabel));
        if (Page != SetupPage.Installed) return;
        Show(SetupPage.Installed, HasChangedParts ? () => SetupStrings.Get(SetupStrings.Status_Changed) : () => Say(SetupStrings.Status_Installed));
    }

    private async Task InstallAsync()
    {
        bool applying = Page == SetupPage.Installed;
        var parts = ChosenParts;
        var plan = _plan is { } checkedPlan && checkedPlan.Manifest.Files.Select(f => f.Part).OfType<string>().ToHashSet().SetEquals(parts)
            ? checkedPlan
            : await Task.Run(() => _setup.CheckAsync(parts, cancel: _closing.Token)).ConfigureAwait(true);
        var kept = await PutInPlaceAsync(plan, parts).ConfigureAwait(true);
        _plan = plan with { Files = [], Removed = [] };
        if (kept.Count == 0 && Info.OffersOpenWhenFinished && WantsToOpen && !applying)
        {
            _setup.Open();
            Close?.Invoke();
            return;
        }

        Show(SetupPage.Installed, kept.Count > 0 ? KeptAside() : () => Say(SetupStrings.Status_Installed));
        OnPropertyChanged(nameof(HasChangedParts));
        OnPropertyChanged(nameof(MainLabel));
    }

    private async Task<IReadOnlyList<string>> PutInPlaceAsync(ReleasePlan plan, IReadOnlyList<string> parts)
    {
        Show(SetupPage.Working, () => SetupStrings.Get(SetupStrings.Status_Finishing));
        var progress = Report(p => p.Done < p.Total
            ? () => SetupStrings.Format(SetupStrings.Status_Unpacking, ("Done", SizeOf(p.Done)), ("Total", SizeOf(p.Total)))
            : () => SetupStrings.Get(SetupStrings.Status_Finishing));
        var choices = new InstallChoices(WantsMenuShortcut, WantsDesktopShortcut, WantsFileTypes, parts, SetupStrings.Current);
        var kept = await Task.Run(() => _setup.InstallAsync(plan, choices, progress, _closing.Token)).ConfigureAwait(true);
        _installed = _setup.Installed;
        return kept;
    }

    private async Task UninstallAsync()
    {
        Show(SetupPage.Uninstalling, () => SetupStrings.Get(SetupStrings.Status_Uninstalling));
        string? left = await Task.Run(_setup.Uninstall).ConfigureAwait(true);
        _installed = null;
        Show(SetupPage.Uninstalled, left is null
            ? () => Say(SetupStrings.Status_Uninstalled)
            : () => SetupStrings.Format(SetupStrings.Status_LeftBehind, ("App", AppName), ("Folder", left)));
    }

    // ── Telling the person ───────────────────────────────────────────────────

    private void Show(SetupPage page, Func<string> say)
    {
        Percent = -1;
        _say = say;
        Page = page;
        OnPropertyChanged(nameof(Message));
    }

    private Func<string> KeptAside() => () => SetupStrings.Format(SetupStrings.Status_KeptAside, ("Folder", _setup.KeptFolder));

    /// <summary>A line that names the app.</summary>
    private string Say(string key) => SetupStrings.Format(key, ("App", AppName));

    private string Versions()
    {
        string? here = _installed is { } now ? "v" + now.Version : null;
        string? coming = Page is SetupPage.Install or SetupPage.Update or SetupPage.Working && _setup.HasRelease && _plan is { IsCurrent: false }
            ? "v" + _plan.Manifest.Version
            : null;
        return string.Join(" → ", new[] { here, coming }.OfType<string>().Distinct());
    }

    private Progress<ReleaseProgress> Report(Func<ReleaseProgress, Func<string>> describe) => new(p =>
    {
        // A report can arrive after the work it is about.
        if (!IsBusy) return;
        Percent = p.Done < p.Total ? 100.0 * p.Done / p.Total : -1;
        _say = describe(p);
        OnPropertyChanged(nameof(Message));
    });

    private static string SizeOf(long bytes) => bytes switch
    {
        < 1_000_000 => (bytes / 1e6).ToString("N1", CultureInfo.CurrentCulture) + " MB",
        < 1_000_000_000 => (bytes / 1e6).ToString("N0", CultureInfo.CurrentCulture) + " MB",
        _ => (bytes / 1e9).ToString("N2", CultureInfo.CurrentCulture) + " GB",
    };

    private async Task GuardAsync(Func<Task> act)
    {
        try
        {
            await act().ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            Show(SetupPage.Problem, () => Explain(e));
        }
    }

    private string Explain(Exception e) => e switch
    {
        InvalidDataException => SetupStrings.Get(SetupStrings.Problem_DamagedInstaller),
        NotEnoughSpaceException full => SetupStrings.Format(SetupStrings.Problem_NoSpace,
            ("Folder", _setup.Root), ("Needed", SizeOf(full.Needed)), ("Free", SizeOf(full.Free))),
        FileInUseException open when open.Path == _plan?.Manifest.Run => Say(SetupStrings.Problem_AppOpen),
        FileInUseException open => SetupStrings.Format(SetupStrings.Problem_FileOpen, ("File", open.Path)),
        UnauthorizedAccessException => SetupStrings.Format(SetupStrings.Problem_NoPermission, ("Folder", _setup.Root)),
        _ => SetupStrings.Format(SetupStrings.Problem_Other, ("Details", e.Message)),
    };
}
