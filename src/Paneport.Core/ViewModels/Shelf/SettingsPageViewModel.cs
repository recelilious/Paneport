// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.About;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The rows of the Settings page (<c>docs/design/native-pages.md</c> section 14).</summary>
/// <remarks>
/// <see cref="SettingsViewModel"/> keeps the rules on reading, saving, signing out and exporting. This page
/// also turns the developer mode on, after seven taps on the version.
/// </remarks>
public sealed partial class SettingsPageViewModel : RowsPageViewModel
{
    private const int TapsToTurnOn = 7;
    private const int TapsBeforeCounting = 3;
    private static readonly TimeSpan s_tapPause = TimeSpan.FromSeconds(3);

    private readonly SettingsViewModel _page;
    private readonly DeveloperMode _developer;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;

    private readonly PlainRowViewModel _steam;
    private readonly PlainRowViewModel _signIn;
    private readonly PlainRowViewModel _signOut;
    private readonly SettingRowViewModel _heat = new(SettingsTexts.HeatHeading);
    private readonly StepperRowViewModel _coolRate;
    private readonly StepperRowViewModel _hotRate;
    private readonly SettingRowViewModel _locale = new(SettingsTexts.LocaleHeading);
    private readonly SettingRowViewModel _touch = new(SettingsTexts.TouchHeading);
    private readonly PlainRowViewModel _checkInput;
    private readonly PlainRowViewModel _export;
    private readonly PlainRowViewModel _cancelExport;
    private readonly PlainRowViewModel _help;
    private readonly PlainRowViewModel _version;
    private readonly PlainRowViewModel _licenses;
    private readonly PlainRowViewModel _ownLicense;
    private readonly PlainRowViewModel _source;
    private readonly PlainRowViewModel _developerRow;

    private bool _shown;
    private bool _read;
    private bool _asksTurnOn;
    private int _taps;
    private int _tapRound;
    private ITimer? _tapTimer;

    internal SettingsPageViewModel(
        SettingsViewModel page,
        DeveloperMode developer,
        INoticeSource? notices,
        Func<PageViewModel> developerPage,
        INavigator navigator,
        IUiDispatcher dispatcher,
        TimeProvider time,
        ILog log,
        GameServices? games)
        : base(log)
    {
        _page = page;
        _developer = developer;
        _dispatcher = dispatcher;
        _time = time;

        _steam = new("Steam", RowKind.Fact);
        _signIn = new(LibraryTexts.SignInToSteam, RowKind.Page, page.SignInToSteamCommand);
        _signOut = new(SettingsTexts.SignOutOfSteam, RowKind.Destructive, page.AskSignOutCommand);
        _coolRate = new(
            SettingsTexts.CoolRate, HeatPoints.Minimum, HeatPoints.Maximum, SettingsTexts.Rate,
            rate => page.CustomNormalRate = rate);
        _hotRate = new(
            SettingsTexts.HotRate, HeatPoints.Minimum, HeatPoints.Maximum, SettingsTexts.Rate,
            rate => page.CustomHighRate = rate);
        _checkInput = new(SettingsTexts.CheckInput, RowKind.Page, page.OpenInputCheckCommand);
        _export = new(SaveTexts.Export, RowKind.Button, page.Saves.ExportCommand);
        _cancelExport = new(CommonTexts.Cancel, RowKind.Button, page.Saves.ExportCancelCommand);
        _help = new(HelpTexts.Header, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(new HelpPageViewModel(log, games), token)));
        _version = new(SettingsTexts.Version, RowKind.Fact, new RelayCommand(TapVersion));
        _licenses = new(LicenseTexts.Header, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(new LicensesPageViewModel(notices, navigator, log), token)));
        _ownLicense = new(AboutTexts.PaneportLicense, RowKind.Page, page.About.OpenOwnLicenseCommand);
        _source = new(AboutTexts.OpenSource, RowKind.Web, page.About.OpenSourceCommand);
        _developerRow = new(DeveloperTexts.Header, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(developerPage(), token)));
    }

    /// <inheritdoc/>
    public override string Header => SettingsTexts.Header;

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await _developer.LoadAsync(cancellationToken);
        await _page.LoadAsync(cancellationToken);
        if (_page.LoadError is not null)
        {
            // The page's own load error is set from this.
            throw new InvalidOperationException("The settings were not read.");
        }

        _read = true;
        Update();
    }

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _page.PropertyChanged += OnSourceChanged;
        _page.Saves.PropertyChanged += OnSourceChanged;
        _page.About.PropertyChanged += OnSourceChanged;
        _developer.Changed += OnDeveloperChanged;
        _page.NotifyShown();
        Update();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        _page.PropertyChanged -= OnSourceChanged;
        _page.Saves.PropertyChanged -= OnSourceChanged;
        _page.About.PropertyChanged -= OnSourceChanged;
        _developer.Changed -= OnDeveloperChanged;
        _page.NotifyHidden();
        StopCounting();
        _version.Detail = string.Empty;
        _asksTurnOn = false;
        Update();
    }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void OnDeveloperChanged(object? sender, EventArgs e) => Update();

    private void TapVersion()
    {
        if (_developer.IsOn)
        {
            _version.Detail = DeveloperTexts.IsOnAlready;
            StartPause();
        }
        else if (++_taps < TapsToTurnOn)
        {
            _version.Detail = _taps < TapsBeforeCounting ? string.Empty : DeveloperTexts.TapsLeft(TapsToTurnOn - _taps);
            StartPause();
        }
        else
        {
            StopCounting();
            _version.Detail = string.Empty;
            _asksTurnOn = true;
            Update();
        }
    }

    private void StartPause()
    {
        _tapTimer?.Dispose();
        var round = ++_tapRound;
        _tapTimer = _time.CreateTimer(
            _ => _dispatcher.Post(() => EndPause(round)), null, s_tapPause, Timeout.InfiniteTimeSpan);
    }

    // A timer's callback can arrive after a newer tap, whose count and detail stay.
    private void EndPause(int round)
    {
        if (round == _tapRound)
        {
            StopCounting();
            _version.Detail = string.Empty;
        }
    }

    private void StopCounting()
    {
        _tapTimer?.Dispose();
        _tapTimer = null;
        _tapRound++;
        _taps = 0;
    }

    [RelayCommand]
    private Task TurnOnAsync()
    {
        _asksTurnOn = false;
        Update();
        return _developer.TurnAsync(true);
    }

    [RelayCommand]
    private void LeaveOff()
    {
        _asksTurnOn = false;
        Update();
    }

    private void Update()
    {
        List<RowGroup> groups = [];

        if (_page.HasSteamLibrary)
        {
            // A kept sign-in that connects, or has no network, is not signed out and needs no new sign-in.
            var status = _page.SteamStatus;
            var waits = !_page.IsSignedIn && status is
            {
                SignInSaved: true,
                State: not (SteamSessionState.SignedOut or SteamSessionState.SigningOut),
            };
            var offline = waits && status.State == SteamSessionState.Offline;

            // That Steam cannot be reached is a whole sentence, which stands below the name and wraps at words.
            _steam.Value = offline ? string.Empty : waits ? LibraryTexts.ConnectingToSteam : _page.SteamAccountText;
            _steam.Detail = offline ? LibraryTexts.SteamOutOfReach : string.Empty;
            List<RowViewModel> account = [_steam];
            if (!_page.IsSignedIn && !waits)
            {
                account.Add(_signIn);
            }

            if (_page.OffersSignOut)
            {
                account.Add(_signOut);
            }

            groups.Add(new("account", SettingsTexts.Account, account, _page.SignOutProblem));
        }

        groups.Add(ProgramsGroup());

        if (_page.OffersInputCheck)
        {
            groups.Add(new("input", string.Empty, [_checkInput], SettingsTexts.InputExplained));
        }

        groups.Add(SavesGroup());
        groups.Add(new("help", string.Empty, [_help]));
        groups.Add(AboutGroup());

        if (_developer.IsOn)
        {
            _developerRow.Value = DeveloperTexts.IsOn;
            groups.Add(new("developer", string.Empty, [_developerRow]));
        }

        // Outside the screen no alert can stand.
        var question = !_shown ? null
            : _page.ConfirmsSignOut ? new TitleQuestion(
                SettingsTexts.SignOutHeading,
                SettingsTexts.SignOutQuestion,
                SettingsTexts.SignOut,
                _page.SignOutCommand,
                SettingsTexts.StaySignedIn,
                _page.StaySignedInCommand,
                IsDestructive: true)
            : _asksTurnOn ? new TitleQuestion(
                DeveloperTexts.OnQuestion,
                DeveloperTexts.OnExplained,
                DeveloperTexts.TurnOn,
                TurnOnCommand,
                CommonTexts.Cancel,
                LeaveOffCommand,
                IsDestructive: false)
            : null;
        Show(groups, question);
    }

    private RowGroup ProgramsGroup()
    {
        ShowChoice(
            _heat,
            _page.HeatPresets,
            _page.SelectedHeatPreset,
            option => option.Name,
            option => option.Description,
            option => _page.SelectedHeatPreset = option);
        ShowChoice(
            _locale,
            _page.Locales,
            _page.SelectedLocale,
            option => option.DisplayName,
            _ => string.Empty,
            option => _page.SelectedLocale = option);
        ShowChoice(
            _touch,
            _page.TouchModes,
            _page.SelectedTouchMode,
            option => option.Name,
            option => option.Description,
            option => _page.SelectedTouchMode = option);
        _coolRate.Number = _page.CustomNormalRate;
        _coolRate.CanChange = _read;
        _hotRate.Number = _page.CustomHighRate;
        _hotRate.CanChange = _read;

        IReadOnlyList<RowViewModel> rows = _page.IsCustomHeat
            ? [_heat, _coolRate, _hotRate, _locale, _touch]
            : [_heat, _locale, _touch];
        return new("programs", SettingsTexts.AllPrograms, rows, _page.SaveError ?? SettingsTexts.HeatExplained);
    }

    private void ShowChoice<T>(
        SettingRowViewModel row,
        IReadOnlyList<T> options,
        T? chosen,
        Func<T, string> nameOf,
        Func<T, string> detailOf,
        Action<T> choose)
        where T : class
    {
        row.Value = chosen is null ? string.Empty : nameOf(chosen);
        row.CanChange = _read;
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu = !_read ? [] :
        [
            [.. options.Select(option => new ShelfMenuItem(
                nameOf(option), new RelayCommand(() => choose(option)), option.Equals(chosen), detailOf(option)))],
        ];
        if (!TitleSettingsViewModel.SameEntries(row.Menu, menu))
        {
            row.Menu = menu;
        }
    }

    private RowGroup SavesGroup()
    {
        var saves = _page.Saves;
        _export.IsBusy = saves.IsBusy;
        _export.Value = saves.IsBusy
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)(saves.Progress * 100)}%")
            : string.Empty;
        _export.Detail = saves.Message;

        IReadOnlyList<RowViewModel> rows = !saves.OffersExport ? []
            : saves.IsBusy ? [_export, _cancelExport]
            : [_export];
        return new("saves", saves.Heading, rows, UiLanguage.Sentences(saves.NoticeText, saves.ExportText));
    }

    private RowGroup AboutGroup()
    {
        var about = _page.About;
        _version.Value = about.VersionText;
        List<RowViewModel> rows = [_version, _licenses, _ownLicense];
        if (about.CanOpenSource)
        {
            rows.Add(_source);
        }

        // LGPL-2.1 section 6 asks for a prominent notice, so it is never left out.
        string[] paragraphs = [about.LicenseText, about.LgplText, $"{about.SourceText} {about.SourceLink}"];
        var footer = string.Join("\n\n", about.OpenProblem is { } problem ? [.. paragraphs, problem] : paragraphs);
        return new("about", AboutTexts.Heading, rows, footer);
    }
}
