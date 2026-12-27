// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.About;
using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Saves;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Settings page. A changed setting is saved at once; there is no Save button.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly ISettingsStore _store;
    private readonly IUserDefaultsStore _userDefaults;
    private readonly ISteamService _steam;
    private readonly JitFlow _jit;
    private readonly DiagnosticsSources _diagnostics;
    private readonly INavigator _navigator;
    private readonly IInputCheckSource? _inputCheck;
    private readonly SteamLibraryServices? _steamLibrary;
    private readonly SteamFollower? _follower;
    private AppSettings _settings = AppSettings.Default;

    // What the page shows of the settings that the user's defaults hold.
    private string _locale = AppSettings.Default.Locale;
    private TouchMouseMode _touch = TouchMouseMode.Direct;
    private HeatPreset _heat = HeatPreset.Balanced;

    // What the user chose here and no save has written yet. Only that is written, because a value that
    // nobody touched must give way to a reviewed one (C-0008 section 1).
    private PlaySettings _chosenPlay = new();
    private HeatPreset? _chosenHeat;
    private bool _choseHeatPoints;

    /// <summary>Creates the page.</summary>
    /// <param name="store">The settings store, which keeps the numbers of the custom heat preset.</param>
    /// <param name="userDefaults">The user's defaults, which keep the language, the touch mode and the heat preset.</param>
    /// <param name="steam">The Steam service, whose sign-in state the page shows.</param>
    /// <param name="jit">The JIT flow, whose state the page shows.</param>
    /// <param name="diagnostics">What the JIT setup page reads besides the flow.</param>
    /// <param name="navigator">Opens the JIT setup page.</param>
    /// <param name="log">The log.</param>
    /// <param name="steamLibrary">The Steam library, which the sign-in and sign-out buttons use, or null where there is none.</param>
    /// <param name="about">What the About section reads; by default a version that is not known and no notices.</param>
    /// <param name="saveExporter">Makes the exports of the Game saves section, or null where the head has none.</param>
    /// <param name="inputCheck">What the Input check page reads, or null where the head has none.</param>
    public SettingsViewModel(
        ISettingsStore store,
        IUserDefaultsStore userDefaults,
        ISteamService steam,
        JitFlow jit,
        DiagnosticsSources diagnostics,
        INavigator navigator,
        ILog log,
        SteamLibraryServices? steamLibrary = null,
        AboutSources? about = null,
        ISaveExporter? saveExporter = null,
        IInputCheckSource? inputCheck = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(userDefaults);
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentNullException.ThrowIfNull(jit);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(navigator);
        _store = store;
        _userDefaults = userDefaults;
        _steam = steam;
        _jit = jit;
        _diagnostics = diagnostics;
        _navigator = navigator;
        _steamLibrary = steamLibrary;
        _inputCheck = inputCheck;
        if (steamLibrary is not null)
        {
            _follower = new SteamFollower(steamLibrary.Dispatcher, ShowSteamAccount);
        }

        JitStateText = JitTexts.State(jit.Status);
        About = new AboutSection(about ?? AboutSources.None, navigator, log);
        Saves = new SavesSection(saveExporter, log);
    }

    /// <summary>Gets the About section.</summary>
    public AboutSection About { get; }

    /// <summary>Gets the Game saves section: the notice that saves are not backed up, and the export.</summary>
    public SavesSection Saves { get; }

    /// <summary>Gets the page's heading.</summary>
    public override string Header => SettingsTexts.Header;

    /// <summary>Gets the locales to choose from.</summary>
    public IReadOnlyList<LocaleOption> Locales { get; } = LocaleOption.Supported;

    /// <summary>
    /// Gets or sets the locale that game sessions hand to Wine. Setting it saves the settings,
    /// except while the page loads, when the view also keeps the choice disabled. It is null until
    /// the page has loaded, or when the saved locale is not one of <see cref="Locales"/>.
    /// </summary>
    [ObservableProperty]
    public partial LocaleOption? SelectedLocale { get; set; }

    /// <summary>Gets the ways of turning touches on the game into mouse input to choose from.</summary>
    public IReadOnlyList<TouchModeOption> TouchModes { get; } = TouchModeOption.Supported;

    /// <summary>
    /// Gets or sets how touches on the game become mouse input (docs/design/input.md section 9).
    /// Setting it saves the settings, except while the page loads. It is null until the page has loaded.
    /// </summary>
    [ObservableProperty]
    public partial TouchModeOption? SelectedTouchMode { get; set; }

    /// <summary>Gets the presets of the frame rate caps to choose from.</summary>
    public IReadOnlyList<HeatPresetOption> HeatPresets { get; } = HeatPresetOption.Supported;

    /// <summary>
    /// Gets or sets which frame rate cap applies in each thermal state (docs/design/memory.md section 4).
    /// Setting it saves the settings, except while the page loads. It is null until the page has loaded.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomHeat))]
    public partial HeatPresetOption? SelectedHeatPreset { get; set; }

    /// <summary>Gets whether the two numbers of Custom are shown.</summary>
    public bool IsCustomHeat => SelectedHeatPreset?.Preset == HeatPreset.Custom;

    /// <summary>
    /// Gets or sets the frame rate of Custom when the phone is cool. A lower one than the hot rate lowers
    /// that too.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomNormalText))]
    public partial int CustomNormalRate { get; set; } = HeatPoints.Default.Normal;

    /// <summary>
    /// Gets or sets the frame rate of Custom when the phone is hot. A higher one than the cool rate raises
    /// that too.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomHighText))]
    public partial int CustomHighRate { get; set; } = HeatPoints.Default.High;

    /// <summary>Gets what the page says of <see cref="CustomNormalRate"/>.</summary>
    public string CustomNormalText => SettingsTexts.WhenCool(CustomNormalRate);

    /// <summary>Gets what the page says of <see cref="CustomHighRate"/>.</summary>
    public string CustomHighText => SettingsTexts.WhenHot(CustomHighRate);

    /// <summary>
    /// Gets a message for the user when the latest save failed; otherwise null. The next save that
    /// works clears it (docs/design/ios-app-head.md section 5).
    /// </summary>
    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    /// <summary>Gets whether the page offers the Input check page.</summary>
    public bool OffersInputCheck => _inputCheck is not null;

    /// <summary>Gets whether the user is signed in to Steam, as text.</summary>
    public string SteamAccountText => _steam.SignInState == SteamSignInState.SignedIn ? SettingsTexts.SignedIn : SettingsTexts.SignedOut;

    // The native page also tells a kept sign-in whose session is on its way from none.
    internal SteamSessionStatus SteamStatus => _steam.Status;

    /// <summary>Gets whether the page offers the Steam sign-in and sign-out, which needs the Steam library.</summary>
    public bool HasSteamLibrary => _steamLibrary is not null;

    /// <summary>Gets whether the user is signed in to Steam.</summary>
    public bool IsSignedIn => _steam.SignInState == SteamSignInState.SignedIn;

    /// <summary>
    /// Gets whether the page offers the sign-out: while the user is signed in, while a sign-in is
    /// saved, as without a connection or after a sign-out that could not delete it, and after a
    /// sign-out that has to be repeated.
    /// </summary>
    public bool OffersSignOut => IsSignedIn || _steam.Status.SignInSaved == true || SignOutProblem.Length > 0;

    /// <summary>Gets whether the page waits for the user to confirm the sign-out.</summary>
    [ObservableProperty]
    public partial bool ConfirmsSignOut { get; private set; }

    /// <summary>Gets what the sign-out question says.</summary>
    public string SignOutQuestion { get; } = SettingsTexts.SignOutQuestion;

    /// <summary>Gets what a failed sign-out says, or an empty text.</summary>
    [ObservableProperty]
    public partial string SignOutProblem { get; private set; } = string.Empty;

    /// <summary>Gets the JIT state in plain words with the contract's name; it follows the JIT flow while the page is shown.</summary>
    [ObservableProperty]
    public partial string JitStateText { get; private set; }

    /// <inheritdoc />
    protected override void OnShown()
    {
        _jit.Changed += OnJitChanged;
        JitStateText = JitTexts.State(_jit.Status);
        if (_follower is not null)
        {
            _follower.Activate();
            _steam.StatusChanged += _follower.Handler;
            ShowSteamAccount();
        }
    }

    /// <inheritdoc />
    protected override void OnHidden()
    {
        _jit.Changed -= OnJitChanged;
        if (_follower is not null)
        {
            _follower.Deactivate();
            _steam.StatusChanged -= _follower.Handler;
            ConfirmsSignOut = false;
        }
    }

    /// <inheritdoc />
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        _settings = await _store.LoadAsync(cancellationToken);
        var defaults = await _userDefaults.LoadAsync(cancellationToken);
        _locale = defaults.Play?.Locale ?? AppSettings.Default.Locale;
        _touch = defaults.Play?.Touch ?? TouchMouseMode.Direct;
        _heat = defaults.Graphics?.HeatPreset ?? HeatPreset.Balanced;
        SelectedLocale = LocaleOption.Find(_locale);
        SelectedTouchMode = TouchModeOption.Find(_touch);
        SelectedHeatPreset = HeatPresetOption.Find(_heat);
        CustomNormalRate = _settings.CustomHeatPoints.Normal;
        CustomHighRate = _settings.CustomHeatPoints.High;
    }

    private void OnJitChanged(object? sender, EventArgs e) => JitStateText = JitTexts.State(_jit.Status);

    private void ShowSteamAccount()
    {
        OnPropertyChanged(nameof(SteamAccountText));
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(OffersSignOut));
        ConfirmsSignOut &= OffersSignOut;
    }

    partial void OnSelectedLocaleChanged(LocaleOption? value)
    {
        // While the page loads, a change is either the loaded value arriving or a choice that the
        // load would overwrite; neither is saved.
        if (IsLoading || value is null || value.Tag == _locale)
        {
            return;
        }

        _locale = value.Tag;
        _chosenPlay = _chosenPlay with { Locale = value.Tag };
        SaveCommand.Execute(null);
    }

    partial void OnSelectedTouchModeChanged(TouchModeOption? value)
    {
        // As with the locale, a change while the page loads is not saved.
        if (IsLoading || value is null || value.Mode == _touch)
        {
            return;
        }

        _touch = value.Mode;
        _chosenPlay = _chosenPlay with { Touch = value.Mode };
        SaveCommand.Execute(null);
    }

    partial void OnSelectedHeatPresetChanged(HeatPresetOption? value)
    {
        // As with the locale, a change while the page loads is not saved.
        if (IsLoading || value is null || value.Preset == _heat)
        {
            return;
        }

        _heat = value.Preset;
        _chosenHeat = value.Preset;
        SaveCommand.Execute(null);
    }

    // The hot rate is never above the cool one. The rate that the user did not choose gives way, which also
    // keeps the change out of the binding that reports the choice.
    partial void OnCustomNormalRateChanged(int value)
    {
        if (!IsLoading && CustomHighRate > value)
        {
            CustomHighRate = value;
            return;
        }

        SaveHeatPoints();
    }

    partial void OnCustomHighRateChanged(int value)
    {
        if (!IsLoading && value > CustomNormalRate)
        {
            CustomNormalRate = value;
            return;
        }

        SaveHeatPoints();
    }

    private void SaveHeatPoints()
    {
        var points = new HeatPoints(CustomNormalRate, CustomHighRate);
        if (IsLoading || !points.IsValid || points == _settings.CustomHeatPoints)
        {
            return;
        }

        _settings = _settings with { CustomHeatPoints = points };
        _choseHeatPoints = true;
        SaveCommand.Execute(null);
    }

    /// <summary>Opens the JIT setup page.</summary>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenJitSetupAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new JitSetupViewModel(_jit, _diagnostics.Device, _diagnostics.Memory, Log), cancellationToken);

    [RelayCommand]
    private Task OpenInputCheckAsync(CancellationToken cancellationToken) =>
        _inputCheck is null
            ? Task.CompletedTask
            : _navigator.PushAsync(new InputCheckViewModel(_inputCheck, Log), cancellationToken);

    [RelayCommand]
    private Task SignInToSteamAsync(CancellationToken cancellationToken) =>
        _steamLibrary is null
            ? Task.CompletedTask
            : _navigator.PushAsync(new SignInViewModel(_steam, _steamLibrary.Dispatcher, _navigator, Log), cancellationToken);

    [RelayCommand]
    private void AskSignOut() => ConfirmsSignOut = true;

    [RelayCommand]
    private void StaySignedIn() => ConfirmsSignOut = false;

    [RelayCommand]
    private async Task SignOutAsync()
    {
        if (_steamLibrary is null || !ConfirmsSignOut)
        {
            return;
        }

        ConfirmsSignOut = false;
        SignOutProblem = string.Empty;
        try
        {
            await _steamLibrary.Library.SignOutAsync(CancellationToken.None);
        }
        catch (IOException exception) when (LibraryTexts.IsOfSignOut(exception.Message))
        {
            // The text is the library's own and says what is left to delete.
            Log.Write(LogLevel.Warning, nameof(SettingsViewModel), $"Signing out failed with {exception.GetType().Name}.");
            SignOutProblem = exception.Message;
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(SettingsViewModel), $"Signing out failed with {exception.GetType().Name}.");
            SignOutProblem = SettingsTexts.SignOutFailed;
        }

        ShowSteamAccount();
    }

    // The saved defaults with what the user chose on this page, and everything else as it was.
    private static UserDefaults WithChoices(UserDefaults saved, PlaySettings play, HeatPreset? heat) => saved with
    {
        Play = play == new PlaySettings()
            ? saved.Play
            : (saved.Play ?? new()) with
            {
                Locale = play.Locale ?? saved.Play?.Locale,
                Touch = play.Touch ?? saved.Play?.Touch,
            },
        Graphics = heat is null ? saved.Graphics : (saved.Graphics ?? new()) with { HeatPreset = heat },
    };

    /// <summary>Saves what the user chose on the page.</summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the settings are saved or the failure is logged.</returns>
    /// <remarks>A newer change cancels a save that has not finished, and saves in its place.</remarks>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var points = _settings.CustomHeatPoints;
        var writesPoints = _choseHeatPoints;
        var play = _chosenPlay;
        var heat = _chosenHeat;
        try
        {
            // Only the page's own settings: it may hold an older copy of the others, such as the shelf's.
            if (writesPoints)
            {
                await _store.UpdateAsync(saved => saved with { CustomHeatPoints = points }, cancellationToken);
                _choseHeatPoints &= points != _settings.CustomHeatPoints;
            }

            if (play != new PlaySettings() || heat is not null)
            {
                await _userDefaults.UpdateAsync(saved => WithChoices(saved, play, heat), cancellationToken);
                _chosenPlay = _chosenPlay == play ? new() : _chosenPlay;
                _chosenHeat = _chosenHeat == heat ? null : _chosenHeat;
            }

            SaveError = null;
            Log.Write(LogLevel.Information, nameof(SettingsViewModel), $"Saved the settings, locale {_locale}, touch mode {_touch}, heat preset {HeatPresetNames.NameOf(_heat)}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Not a failure: the newer change's own save follows.
        }
        catch (Exception exception)
        {
            // Only the exception type is logged; its message can hold a local path.
            SaveError = SettingsTexts.SaveFailed;
            Log.Write(LogLevel.Error, nameof(SettingsViewModel), $"Saving the settings failed with {exception.GetType().Name}.");
        }
    }
}
