// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Settings page. A changed setting is saved at once; there is no Save button.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly ISettingsStore _store;
    private readonly ISteamService _steam;
    private readonly JitFlow _jit;
    private readonly DiagnosticsSources _diagnostics;
    private readonly INavigator _navigator;
    private AppSettings _settings = AppSettings.Default;

    /// <summary>Creates the page.</summary>
    /// <param name="store">The settings store that the page reads and writes.</param>
    /// <param name="steam">The Steam service, whose sign-in state the page shows.</param>
    /// <param name="jit">The JIT flow, whose state the page shows.</param>
    /// <param name="diagnostics">What the JIT setup page reads besides the flow.</param>
    /// <param name="navigator">Opens the JIT setup page.</param>
    /// <param name="log">The log.</param>
    public SettingsViewModel(
        ISettingsStore store,
        ISteamService steam,
        JitFlow jit,
        DiagnosticsSources diagnostics,
        INavigator navigator,
        ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentNullException.ThrowIfNull(jit);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(navigator);
        _store = store;
        _steam = steam;
        _jit = jit;
        _diagnostics = diagnostics;
        _navigator = navigator;
        JitStateText = JitTexts.State(jit.Status);
    }

    /// <summary>Gets the page's heading.</summary>
    public override string Header => "Settings";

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

    /// <summary>
    /// Gets a message for the user when the latest save failed; otherwise null. The next save that
    /// works clears it (docs/design/ios-app-head.md section 5).
    /// </summary>
    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    /// <summary>Gets whether the user is signed in to Steam, as text.</summary>
    public string SteamAccountText => _steam.SignInState == SteamSignInState.SignedIn ? "Signed in" : "Signed out";

    /// <summary>Gets the JIT state in plain words with the contract's name; it follows the JIT flow while the page is shown.</summary>
    [ObservableProperty]
    public partial string JitStateText { get; private set; }

    /// <inheritdoc />
    protected override void OnShown()
    {
        _jit.Changed += OnJitChanged;
        JitStateText = JitTexts.State(_jit.Status);
    }

    /// <inheritdoc />
    protected override void OnHidden() => _jit.Changed -= OnJitChanged;

    /// <inheritdoc />
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        _settings = await _store.LoadAsync(cancellationToken);
        SelectedLocale = LocaleOption.Find(_settings.Locale);
        SelectedTouchMode = TouchModeOption.Find(_settings.TouchMouseMode);
    }

    private void OnJitChanged(object? sender, EventArgs e) => JitStateText = JitTexts.State(_jit.Status);

    partial void OnSelectedLocaleChanged(LocaleOption? value)
    {
        // While the page loads, a change is either the loaded value arriving or a choice that the
        // load would overwrite; neither is saved.
        if (IsLoading || value is null || value.Tag == _settings.Locale)
        {
            return;
        }

        _settings = _settings with { Locale = value.Tag };
        SaveCommand.Execute(null);
    }

    partial void OnSelectedTouchModeChanged(TouchModeOption? value)
    {
        // As with the locale, a change while the page loads is not saved.
        if (IsLoading || value is null || value.Mode == _settings.TouchMouseMode)
        {
            return;
        }

        _settings = _settings with { TouchMouseMode = value.Mode };
        SaveCommand.Execute(null);
    }

    /// <summary>Opens the JIT setup page.</summary>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenJitSetupAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new JitSetupViewModel(_jit, _diagnostics.Device, _diagnostics.Memory, Log), cancellationToken);

    /// <summary>Saves the settings as the page shows them.</summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the settings are saved or the failure is logged.</returns>
    /// <remarks>A newer change cancels a save that has not finished, and saves in its place.</remarks>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var settings = _settings;
        try
        {
            await _store.SaveAsync(settings, cancellationToken);
            SaveError = null;
            Log.Write(LogLevel.Information, nameof(SettingsViewModel), $"Saved the settings, locale {settings.Locale}, touch mode {settings.TouchMouseMode}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Not a failure: the newer change's own save follows.
        }
        catch (Exception exception)
        {
            // Only the exception type is logged; its message can hold a local path.
            SaveError = "The settings could not be saved.";
            Log.Write(LogLevel.Error, nameof(SettingsViewModel), $"Saving the settings failed with {exception.GetType().Name}.");
        }
    }
}
