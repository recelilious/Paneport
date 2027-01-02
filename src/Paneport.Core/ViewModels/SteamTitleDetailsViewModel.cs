// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The page of one Steam title: its state with the progress of a download, its size, the rating
/// from the compatibility database, and the actions that fit its state (S7.1.8,
/// <c>docs/design/library-and-downloads.md</c> sections 5 and 15).
/// </summary>
/// <remarks>
/// The page follows the Steam library while it is shown and reads the state afresh when it is shown
/// again. A command never throws to the UI thread: a failure shows a short text and is logged by the
/// type of the exception only.
/// </remarks>
public sealed partial class SteamTitleDetailsViewModel : PageViewModel
{
    /// <summary>
    /// What stands where a local title has its Play button when the page has no compatibility database.
    /// </summary>
    public static string CannotStartYet => TitleTexts.CannotStartYet;

    /// <summary>What an update that is pending says, because the title does not start before it.</summary>
    public static string UpdateNeeded => TitleTexts.UpdateNeeded;

    /// <summary>What the page says of a title that the launch decision lets start (steam-classification.md section 11).</summary>
    public static string StartsDirectly => TitleTexts.StartsDirectly;

    /// <summary>
    /// What the page says of a title that needs the Dock path where that path is missing: the head has
    /// none, or this version pins no build of Valve's client (docs/design/dock-host.md section 4.1).
    /// </summary>
    public static string NeedsDock => DockTexts.NoSupportedBuild;

    /// <summary>What the page says of a title whose files are not classified.</summary>
    public static string NotClassifiedYet => TitleTexts.NotClassifiedYet;

    /// <summary>What the page adds where the head classifies no Steam titles, such as the desktop's.</summary>
    public static string DoesNotClassify => TitleTexts.DoesNotClassify;

    /// <summary>What the page adds where the head meant to classify Steam titles but could not start its classifier.</summary>
    public static string ClassifierFailed => TitleTexts.ClassifierFailed;

    /// <summary>What the page adds where the head classifies Steam titles but starts no games.</summary>
    public static string StartsNoGames => TitleTexts.StartsNoGames;

    /// <summary>What the page says while it scans the title's files again.</summary>
    public static string Checking => TitleTexts.Checking;

    /// <summary>What the page says when the title's entries on this device could not be read.</summary>
    public static string ClassificationUnreadable => TitleTexts.ClassificationUnreadable;

    /// <summary>What the page says when Check again found no installed files.</summary>
    public static string FilesNotFound => TitleTexts.FilesNotFound;

    /// <summary>The headline of a launch that was refused or failed; the flow's own lines go beneath it.</summary>
    public static string NotStarted => TitleTexts.NotStarted;

    /// <summary>What a Direct title says after a game ran in this run (decision D9).</summary>
    public static string SessionUsedText => TitleTexts.SessionUsed;

    private readonly uint _appId;
    private readonly string _name;
    private readonly SteamLibraryServices _steam;
    private readonly SteamFollower _follower;
    private readonly SteamFollower _classifiedFollower;
    private readonly SteamFollower _scanningFollower;
    private readonly EventHandler<uint> _onClassified;
    private readonly EventHandler<uint> _onScanning;
    private readonly INavigator? _navigator;
    private readonly Func<PageViewModel>? _jitSetup;
    private readonly ISteamService? _session;
    private SteamTitle? _title;
    private SteamDownload? _download;
    private CompatTitle? _compat;
    private bool _compatFailed;
    private SteamScan? _compatScan;
    private bool _stale;
    private bool _answerFromCheck;

    // What the latest refused request of a download said, and the download's status at that time.
    private (string Text, InstallStatus? Status)? _refused;
    private int _readGeneration;
    private bool _installed;
    private bool _updatePending;
    private bool _removable;
    private bool _updatable;
    private SteamLaunchVerdict? _launchVerdict;
    private Action? _cancelCheck;
    private DockReadiness? _dockReadiness;
    private CompatTitle? _dockReadFor;
    private int _dockGeneration;
    private bool _shown;
    private bool _checkedForLine;

    /// <summary>Creates the page.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="name">The name that the page shows until the library gives one.</param>
    /// <param name="steam">The Steam library and what goes with it.</param>
    /// <param name="log">The log.</param>
    /// <param name="navigator">Opens the JIT setup page, or null where the page offers none.</param>
    /// <param name="jitSetup">Makes the JIT setup page, or null where the head has none.</param>
    /// <param name="session">
    /// The Steam service, which says why the account's list does not have the title, or null where the page does not
    /// say it.
    /// </param>
    public SteamTitleDetailsViewModel(
        uint appId,
        string name,
        SteamLibraryServices steam,
        ILog log,
        INavigator? navigator = null,
        Func<PageViewModel>? jitSetup = null,
        ISteamService? session = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _appId = appId;
        _name = name;
        _steam = steam;
        _navigator = navigator;
        _jitSetup = jitSetup;
        _session = session;
        _follower = new SteamFollower(steam.Dispatcher, Refresh);
        _classifiedFollower = new SteamFollower(steam.Dispatcher, () => _ = ReloadCompatAsync());
        _scanningFollower = new SteamFollower(steam.Dispatcher, ShowLaunch);
        _onClassified = (_, classified) =>
        {
            if (classified == _appId)
            {
                _classifiedFollower.Handler(this, EventArgs.Empty);
            }
        };
        _onScanning = (_, scanned) =>
        {
            if (scanned == _appId)
            {
                _scanningFollower.Handler(this, EventArgs.Empty);
            }
        };
        SourceText = TitleTexts.SteamApp(appId);
        Refresh();
    }

    /// <inheritdoc/>
    public override string Header => _name;

    /// <summary>Gets where the title comes from, such as <c>Steam app 480</c>.</summary>
    public string SourceText { get; }

    /// <summary>
    /// Gets the launch state in a few words, the headline where a local title has its Play button.
    /// It is the launch flow's message while the flow works on this title or waits for JIT after
    /// it, <see cref="NotStarted"/> after a refused or failed launch, and otherwise the decision of
    /// steam-classification.md section 8: "Checking the game's files." while a scan of the title
    /// waits or runs or the entries are read again, <see cref="ClassificationUnreadable"/> or
    /// <see cref="CannotStartYet"/> without entries, or an empty text while the title is not
    /// installed or waits for an update, where the install controls and the update line speak.
    /// </summary>
    [ObservableProperty]
    public partial string LaunchText { get; private set; } = CannotStartYet;

    /// <summary>Gets the reasons of the launch decision, one per line, or an empty text.</summary>
    [ObservableProperty]
    public partial string LaunchReasons { get; private set; } = string.Empty;

    /// <summary>Gets the reasons of the launch decision, one item each, as the page lists them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> LaunchReasonItems { get; private set; } = [];

    /// <summary>Gets what the launch flow says of this title, or an empty text.</summary>
    [ObservableProperty]
    public partial string LaunchStatus { get; private set; } = string.Empty;

    /// <summary>
    /// Gets whether the Play button shows: the head starts Steam games, and the decision is Direct, or it
    /// is Dock and nothing that the Dock path needs is missing. It stays while a launch or a scan runs, disabled, so that the buttons keep their places.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsPlay { get; private set; }

    /// <summary>Gets whether Play can be tapped: it shows, no scan of the title runs and the launch flow is free.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    public partial bool CanLaunch { get; private set; }

    /// <summary>Gets whether the Check again button shows, for a title that is not classified or whose entries could not be read.</summary>
    [ObservableProperty]
    public partial bool ShowsCheckAgain { get; private set; }

    /// <summary>Gets whether Check again can be tapped: no scan of the title waits or runs.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    public partial bool CanCheckAgain { get; private set; }

    /// <summary>Gets whether the page scans the title's files again.</summary>
    [ObservableProperty]
    public partial bool IsChecking { get; private set; }

    /// <summary>Gets whether the launch flow waits for JIT, and the Set up JIT button shows.</summary>
    [ObservableProperty]
    public partial bool NeedsJit { get; private set; }

    /// <summary>
    /// Gets whether the button that downloads Valve's client packages shows: the title needs the Dock
    /// path and packages are missing. It stays while the download runs, disabled, so that the second tap
    /// of a double tap does not cancel it.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsDockDownload { get; private set; }

    /// <summary>Gets whether that button can be tapped: no download and no game runs.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadDockCommand))]
    public partial bool CanDownloadDock { get; private set; }

    /// <summary>Gets that button's text, which names the size.</summary>
    [ObservableProperty]
    public partial string DockDownloadText { get; private set; } = string.Empty;

    /// <summary>Gets whether the packages download, which their progress and the Cancel button show.</summary>
    [ObservableProperty]
    public partial bool IsDownloadingDock { get; private set; }

    /// <summary>Gets how much of the packages arrived, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double DockProgressValue { get; private set; }

    /// <summary>Gets how much of the packages arrived, in words.</summary>
    [ObservableProperty]
    public partial string DockProgressText { get; private set; } = string.Empty;

    /// <summary>Gets why the last download of the packages ended without them, or an empty text.</summary>
    [ObservableProperty]
    public partial string DockNote { get; private set; } = string.Empty;

    /// <summary>Gets whether the Launch path row shows; not for a title that is not installed or waits for an update.</summary>
    [ObservableProperty]
    public partial bool ShowsLaunchPath { get; private set; } = true;

    /// <summary>Gets the launch decision of the title, or null until the compatibility database was read.</summary>
    public SteamLaunchDecision? Decision { get; private set; }

    /// <summary>Gets the install state in words, with the progress of a download.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>Gets the size of the files, or "Not known".</summary>
    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    /// <summary>Gets the way the title starts: from the launch decision, or as the compatibility database gives it before there is one.</summary>
    [ObservableProperty]
    public partial string LaunchPathText { get; private set; } = TitleTexts.Unclassified;

    /// <summary>Gets whether the compatibility database gave a rating to show.</summary>
    [ObservableProperty]
    public partial bool HasRating { get; private set; }

    /// <summary>Gets the rating, such as "Playable" or "Untested".</summary>
    [ObservableProperty]
    public partial string RatingText { get; private set; } = string.Empty;

    /// <summary>Gets a note on the rating, or an empty text.</summary>
    [ObservableProperty]
    public partial string RatingNote { get; private set; } = string.Empty;

    /// <summary>Gets whether the page is showing a title; false when the library does not have it any more.</summary>
    [ObservableProperty]
    public partial bool IsKnown { get; private set; }

    /// <summary>Gets what the page says of a title that the library does not have, or an empty text.</summary>
    [ObservableProperty]
    public partial string MissingText { get; private set; } = string.Empty;

    /// <summary>Gets whether a download of the title is shown, with its progress.</summary>
    [ObservableProperty]
    public partial bool HasProgress { get; private set; }

    /// <summary>Gets the part of the download that is written, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    /// <summary>Gets the bytes written, the total and the speed in words, or what the download does.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>Gets a note of the download: what it waits for or why it stopped; or an empty text.</summary>
    [ObservableProperty]
    public partial string DownloadNote { get; private set; } = string.Empty;

    /// <summary>Gets whether the download stopped by an error.</summary>
    [ObservableProperty]
    public partial bool IsFailed { get; private set; }

    /// <summary>Gets why the title cannot be installed, or an empty text.</summary>
    [ObservableProperty]
    public partial string ProblemText { get; private set; } = string.Empty;

    /// <summary>Gets what an update that is pending says, or an empty text.</summary>
    [ObservableProperty]
    public partial string UpdateText { get; private set; } = string.Empty;

    /// <summary>Gets what the latest refused or failed request says, or an empty text.</summary>
    [ObservableProperty]
    public partial string AnswerText { get; private set; } = string.Empty;

    /// <summary>Gets whether the Install button shows.</summary>
    [ObservableProperty]
    public partial bool CanInstall { get; private set; }

    /// <summary>Gets whether the Update button shows.</summary>
    [ObservableProperty]
    public partial bool CanUpdate { get; private set; }

    /// <summary>Gets whether the Pause button shows.</summary>
    [ObservableProperty]
    public partial bool CanPause { get; private set; }

    /// <summary>Gets whether the Resume button shows.</summary>
    [ObservableProperty]
    public partial bool CanResume { get; private set; }

    /// <summary>
    /// Gets whether the download can be cancelled, and the Cancel download button shows. It stays
    /// while the page asks to confirm, so that the buttons keep their places and the second tap of a
    /// double tap meets the button that asked, which only asks again.
    /// </summary>
    [ObservableProperty]
    public partial bool CanCancel { get; private set; }

    /// <summary>Gets whether the Remove button shows.</summary>
    [ObservableProperty]
    public partial bool CanRemove { get; private set; }

    /// <summary>Gets whether the page waits for the user to confirm the removal.</summary>
    [ObservableProperty]
    public partial bool ConfirmsRemoval { get; private set; }

    /// <summary>Gets whether the page waits for the user to confirm that the download is cancelled.</summary>
    [ObservableProperty]
    public partial bool ConfirmsCancel { get; private set; }

    /// <summary>Gets what the removal's question says, which also tells what stays.</summary>
    public string RemovalQuestion { get; } = TitleTexts.RemovalQuestion;

    /// <summary>Gets what the cancel question says, with the size that was written.</summary>
    [ObservableProperty]
    public partial string CancelQuestion { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the read of the title's entries that the last <see cref="OnShown"/> started, which nothing else awaits:
    /// the shell's own load follows it and supersedes it. A caller that needs the page to be quiet awaits it.
    /// </summary>
    /// <remarks>It is internal for tests, which await it instead of waiting for the read to end during a flush.</remarks>
    internal Task ShownRead { get; private set; } = Task.CompletedTask;

    // The check of the files that the page began by itself before it says why a title cannot start.
    internal Task LineCheck { get; private set; } = Task.CompletedTask;

    // What the native page of the title reads besides the public properties (stage S8.5.3). What can change
    // while no other property does is observable, so that the page hears of it.
    internal uint AppId => _appId;

    // What brings Steam when a download needs it. Without it the page only says what is missing.
    internal DownloadRequests? Requests { get; init; }

    internal SteamTitle? HeldTitle => _title;

    internal SteamDownload? HeldDownload => _download;

    internal bool IsOnDevice { get; private set; }

    internal bool IsShown => _shown;

    // What the page offers a title that may be tried without Steam, or null: while nothing is
    // offered, while a start of the title runs, and while its files are removed or checked.
    [ObservableProperty]
    internal partial WithoutSteamOffer? WithoutSteam { get; private set; }

    // What the player may choose the program from, or null: while no row for it is shown.
    [ObservableProperty]
    internal partial ProgramsOffer? ProgramsOffer { get; private set; }

    [ObservableProperty]
    internal partial CompatTitle? Entries { get; private set; }

    // Whether the decision still waits for a check of the files or for what the Dock path lacks.
    [ObservableProperty]
    internal partial bool IsAwaitingCheck { get; private set; }

    [ObservableProperty]
    internal partial bool IsLaunchLive { get; private set; }

    // Whether the title is being removed with its Windows files, which takes a while, by this page or
    // by an earlier one of the title.
    [ObservableProperty]
    internal partial bool IsRemovingWindowsFiles { get; private set; }

    // Whether the page shows how its own launch went.
    [ObservableProperty]
    internal partial bool HasOutcome { get; private set; }

    [ObservableProperty]
    internal partial DockRefusal? DockRefused { get; private set; }

    // What could bring a title back that is neither on the phone nor in the list, as after a sign-out; null for one
    // that is known.
    [ObservableProperty]
    internal partial ListAnswer? MissingFrom { get; private set; }

    // Whether a download that the player tapped waits until Steam is there.
    [ObservableProperty]
    internal partial bool WaitsForSteam { get; private set; }

    // The export, where the page offers it before a removal.
    internal SavesSection? Saves { get; init; }

    // Takes back the answer that a removal waits for a copy or an export. Any other answer stays.
    internal void ForgetFilesAreRead()
    {
        if (AnswerText == TitleTexts.FilesAreRead)
        {
            AnswerText = string.Empty;
        }
    }

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => LoadCompatAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _follower.Activate();
        _classifiedFollower.Activate();
        _scanningFollower.Activate();
        _steam.Library.Changed += _follower.Handler;
        if (_session is { } session)
        {
            session.StatusChanged += _follower.Handler;
        }

        if (Requests is { } requests)
        {
            requests.Changed += _follower.Handler;
        }

        if (_steam.Classification is { } classification)
        {
            classification.Classified += _onClassified;
            classification.ScanningChanged += _onScanning;
        }

        if (_steam.Games is { } games)
        {
            games.Controller.PropertyChanged += OnControllerChanged;
            if (games.Controller.Dock is { } dock)
            {
                dock.Download.Changed += OnDockDownloadChanged;
            }
        }

        // A scan may have ended while the page was hidden: until the entries are read again, the page
        // shows no decision that a newer scan may have changed.
        _stale = _steam.Compat is not null;
        Refresh();
        ShownRead = ReloadCompatAsync();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        _follower.Deactivate();
        _classifiedFollower.Deactivate();
        _scanningFollower.Deactivate();
        _steam.Library.Changed -= _follower.Handler;
        if (_session is { } session)
        {
            session.StatusChanged -= _follower.Handler;
        }

        if (Requests is { } requests)
        {
            requests.Changed -= _follower.Handler;
        }

        if (_steam.Classification is { } classification)
        {
            classification.Classified -= _onClassified;
            classification.ScanningChanged -= _onScanning;
        }

        if (_steam.Games is { } games)
        {
            games.Controller.PropertyChanged -= OnControllerChanged;
            if (games.Controller.Dock is { } dock)
            {
                dock.Download.Changed -= OnDockDownloadChanged;
            }
        }

        // A check that the user left does not keep the classifier busy.
        _cancelCheck?.Invoke();
    }

    // Reads the title's entries afresh, after a scan changed its device entry. It runs on the UI thread.
    private async Task ReloadCompatAsync()
    {
        try
        {
            await LoadCompatAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Reading the classification failed with {exception.GetType().Name}.");
            _stale = false;
            ShowLaunch();
        }
    }

    // Reads the title's entries. Reads may overlap; only the newest one is shown.
    private async Task LoadCompatAsync(CancellationToken cancellationToken)
    {
        if (_steam.Compat is not { } compat)
        {
            ShowLaunch();
            return;
        }

        var generation = ++_readGeneration;

        // The classifier stores a scan's entry before it records the scan, so entries read after this
        // point are at least as new as this scan.
        var seen = _steam.Classification?.LatestOf(_appId);
        try
        {
            var title = await compat.LoadAsync(TitleId.Steam(_appId), cancellationToken);
            if (generation != _readGeneration)
            {
                return;
            }

            _compat = title;
            _compatScan = seen;
            _stale = false;
            _compatFailed = false;
            ShowRating(title);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Any failed read, not only an IO one, leaves the page with unreadable entries rather than
            // in Checking.
            if (generation != _readGeneration)
            {
                return;
            }

            // The message of such an exception can hold a path, so only its type is logged. A stale
            // decision is not kept: the page says that the entries could not be read.
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Reading the rating failed with {exception.GetType().Name}.");
            HasRating = false;
            _compat = null;
            _compatScan = seen;
            _stale = false;
            _compatFailed = true;
        }

        ShowLaunch();
    }

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task LaunchAsync(CancellationToken cancellationToken)
    {
        if (_steam.Games is not { } games || !CanLaunch)
        {
            return;
        }

        // The flow's outcome shows only while the decision stays the one it was tapped under.
        AnswerText = string.Empty;
        _launchVerdict = Decision?.Verdict;
        await games.Controller.LaunchAsync(TitleId.Steam(_appId), cancellationToken);
        ShowLaunch();
    }

    // Nothing is fetched without this tap (docs/design/dock-host.md section 4.1). The download is the
    // app's, so it goes on when the page is left.
    [RelayCommand(CanExecute = nameof(CanDownloadDock))]
    private Task DownloadDockAsync()
    {
        if (_steam.Games?.Controller.Dock is not { } dock || !CanDownloadDock)
        {
            return Task.CompletedTask;
        }

        // Neither the outcome of an earlier launch nor an earlier answer heads the place any longer.
        _launchVerdict = null;
        AnswerText = string.Empty;
        _answerFromCheck = false;
        return dock.Download.StartAsync();
    }

    [RelayCommand]
    private void CancelDockDownload() => _steam.Games?.Controller.Dock?.Download.Cancel();

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private Task CheckAgainAsync() =>
        _steam.Classification is { } classification && CanCheckAgain ? CheckFilesAsync(classification) : Task.CompletedTask;

    private async Task CheckFilesAsync(ISteamClassification classification)
    {
        // Whoever asked for it, the page has had the files checked and does not ask again by
        // itself.
        _checkedForLine = true;


        // Only an answer of an earlier check goes; one of a removal or an install stays.
        if (_answerFromCheck)
        {
            AnswerText = string.Empty;
            _answerFromCheck = false;
        }

        using var check = new CancellationTokenSource();
        _cancelCheck = check.Cancel;
        var token = check.Token;
        IsChecking = true;
        ShowLaunch();
        try
        {
            if (await classification.ClassifyAsync(_appId, token) is null && !token.IsCancellationRequested)
            {
                AnswerText = FilesNotFound;
                _answerFromCheck = true;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The page was left; the next visit shows the state afresh, and checks again.
            _checkedForLine = false;
        }
        catch (Exception exception)
        {
            Failed("Checking the files", exception);
            _answerFromCheck = true;
        }
        finally
        {
            _cancelCheck = null;
            IsChecking = false;
        }

        await ReloadCompatAsync();

        // A read that a newer one overtook shows nothing itself, and the check has ended either way.
        ShowLaunch();
    }

    // Keeps the player's choice to start the title without Steam, or takes it back, and reads the
    // entries again. False where it could not be saved, which the page then says.
    internal async Task<bool> ChooseWithoutSteamAsync(bool chosen)
    {
        if (_steam.Compat is not { } compat)
        {
            return false;
        }

        AnswerText = string.Empty;
        _answerFromCheck = false;
        var saved = false;
        try
        {
            saved = await compat.ChooseWithoutSteamAsync(TitleId.Steam(_appId), chosen, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Saving the choice to start without Steam failed with {exception.GetType().Name}.");
        }

        if (!saved)
        {
            AnswerText = SettingsTexts.SaveFailed;
        }

        await ReloadCompatAsync();
        return saved;
    }

    // Keeps the program that the player chose, or with null takes the choice back, and has the
    // files checked again with it as the main program. Only a program that the page offers is
    // taken. False where nothing was kept, which the page says where saving failed.
    internal async Task<bool> ChooseProgramAsync(string? program)
    {
        if (_steam is not { Compat: { } compat, Classification: { } classification }
            || ProgramsOffer is not { } offer
            || (program is not null && !offer.Programs.Contains(program, StringComparer.Ordinal)))
        {
            return false;
        }

        AnswerText = string.Empty;
        _answerFromCheck = false;
        var saved = false;
        try
        {
            saved = await compat.ChooseProgramAsync(TitleId.Steam(_appId), program, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Saving the chosen program failed with {exception.GetType().Name}.");
        }

        if (!saved)
        {
            AnswerText = SettingsTexts.SaveFailed;
            await ReloadCompatAsync();
        }
        else if (_shown)
        {
            await CheckFilesAsync(classification);
        }
        else
        {
            // A page that was left starts no scan that nothing would end; its next visit does.
            await ReloadCompatAsync();
        }

        return saved;
    }

    [RelayCommand]
    private Task OpenJitSetupAsync(CancellationToken cancellationToken) =>
        _navigator is not null && _jitSetup is not null
            ? _navigator.PushAsync(_jitSetup(), cancellationToken)
            : Task.CompletedTask;

    /// <summary>Opens the page of the game's graphics settings, which the head must be able to start.</summary>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenGraphicsAsync(CancellationToken cancellationToken) =>
        _navigator is not null && _steam is { Games: { } games, Compat: { } compat }
            ? _navigator.PushAsync(
                new GameGraphicsViewModel(TitleId.Steam(_appId), Header, compat, games.Controller.ScreenRefreshRate, Log),
                cancellationToken)
            : Task.CompletedTask;

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(GameSessionController.Phase) or nameof(GameSessionController.Message)
            or nameof(GameSessionController.CanLaunch) or nameof(GameSessionController.RemovalsWithFiles))
        {
            if (change.PropertyName == nameof(GameSessionController.Phase) && _steam.Games?.Controller.IsBusy == false)
            {
                // A launch can find that a package is unusable or that the user signed out.
                ForgetDockReadiness();
            }

            ShowLaunch();
        }
    }

    private void OnDockDownloadChanged(object? sender, EventArgs e)
    {
        if (_steam.Games?.Controller.Dock?.Download.IsRunning != true)
        {
            // It ended, also one that ran when the page was opened: what is missing is read again.
            ForgetDockReadiness();
        }

        ShowLaunch();
    }

    // The last answer goes too, and so does a read that is under way: either would show once more what was
    // true before, such as the offer of packages that have just arrived.
    private void ForgetDockReadiness()
    {
        _dockReadFor = null;
        _dockReadiness = null;
        _dockGeneration++;
    }

    // Reads what the Dock path of this title lacks, once for each read of its entries and again after a
    // launch or a download. Where nothing has to be waited for, the answer is there when this returns, so
    // that ShowLaunch shows it at once.
    private async Task ReadDockAsync(DockServices dock, CompatTitle title)
    {
        _dockReadFor = title;
        var generation = ++_dockGeneration;
        var read = dock.Readiness.CheckAsync(title.Effective, CancellationToken.None);
        var waits = !read.IsCompleted;
        var readiness = await read;
        if (generation == _dockGeneration)
        {
            _dockReadiness = readiness;
            if (waits)
            {
                ShowLaunch();
            }
        }
    }

    // Shows the launch decision and what the launch flow says. It runs on the UI thread.
    private void ShowLaunch()
    {
        var classifies = _steam.Classification is not null;
        var starts = classifies && _steam.Games is not null;
        // A scan newer than the one the entries were read after counts as running until they are read
        // again. A null latest scan is not compared: a removal forgets it without a Classified event.
        var latest = _steam.Classification?.LatestOf(_appId);
        var stale = _stale || (latest is not null && !ReferenceEquals(latest, _compatScan));
        var scanning = IsChecking || stale || (_steam.Classification?.IsScanning(_appId) ?? false);
        var noClassifier = _steam.ClassificationFailed ? ClassifierFailed : DoesNotClassify;
        var lines = new List<string>();
        var showsPlay = false;
        var showsCheckAgain = false;
        var checksForLine = false;
        var offers = false;
        DockRefusal? refusal = null;
        DockReadiness? dockReadiness = null;
        if (_compat is null)
        {
            Decision = null;
            ShowsLaunchPath = true;
            if (_steam.Compat is null)
            {
                LaunchText = CannotStartYet;
            }
            else if (_compatFailed)
            {
                LaunchText = ClassificationUnreadable;
                showsCheckAgain = classifies;
            }
            else
            {
                LaunchText = string.Empty;
            }
        }
        else
        {
            var decision = SteamLaunchDecision.Decide(_installed, _updatePending, _compat, latest);
            Decision = decision;
            ShowsLaunchPath = decision.Verdict is not (SteamLaunchVerdict.NotInstalled or SteamLaunchVerdict.UpdatePending);
            switch (decision.Verdict)
            {
                case SteamLaunchVerdict.Direct or SteamLaunchVerdict.WithoutSteam:
                    var withoutSteam = decision.Verdict == SteamLaunchVerdict.WithoutSteam;
                    LaunchPathText = withoutSteam ? TitleTexts.WithoutSteam : TitleTexts.Direct;
                    showsPlay = starts;
                    lines.AddRange(TextsOf(decision, SteamLaunchReason.NeedsDockPath));
                    if (!starts)
                    {
                        lines.Add(classifies ? StartsNoGames : noClassifier);
                    }

                    break;
                case SteamLaunchVerdict.Dock:
                    LaunchPathText = TitleTexts.Dock;
                    if (_steam.Games?.Controller.Dock is { } dock)
                    {
                        if (!ReferenceEquals(_dockReadFor, _compat))
                        {
                            _ = ReadDockAsync(dock, _compat);
                        }

                        dockReadiness = _dockReadiness;
                    }
                    else
                    {
                        dockReadiness = DockReadiness.NotSupported;
                    }

                    showsPlay = starts && dockReadiness is { CanStart: true };
                    lines.AddRange(TextsOf(decision, SteamLaunchReason.NeedsDockPath));
                    break;
                case SteamLaunchVerdict.NotClassified:
                    LaunchPathText = TitleTexts.Unclassified;
                    showsCheckAgain = classifies;
                    lines.AddRange(TextsOf(decision, SteamLaunchReason.NotClassified));
                    if (!classifies)
                    {
                        lines.Add(noClassifier);
                    }

                    break;
            }

            // Where the Dock path cannot start the title, the page says why the title does not
            // start. Before it does, this run has looked at the files (start-without-steam.md
            // section 6): an old stored result would otherwise keep a wrong line, as after an
            // update whose scan iOS ended with the app.
            refusal = decision.Verdict == SteamLaunchVerdict.Dock ? dockReadiness?.Refusal : null;
            var why = refusal == DockRefusal.NoSupportedBuild ? SteamLaunchDecision.StartLineOf(_compat, latest) : null;

            // A 32-bit line rests on the stored architecture, which may be that of another program
            // than the one that would start now. It offers no start, so no launch would read it.
            var restsOnStored = why is not null || refusal is DockRefusal.ThirtyBit or DockRefusal.ThirtyBitSteam;

            // What the player is told of a copy protection, and the programs that they may choose
            // from, are what a scan of this run found.
            var offersRows = starts
                && decision.Verdict is SteamLaunchVerdict.Direct or SteamLaunchVerdict.WithoutSteam or SteamLaunchVerdict.Dock
                && (refusal == DockRefusal.NoSupportedBuild
                    || decision.Verdict == SteamLaunchVerdict.WithoutSteam
                    || _compat.Device.Entry?.Executable is not null);
            checksForLine = (restsOnStored || offersRows) && latest is null && classifies && !scanning && _shown
                && !_checkedForLine;
            scanning |= checksForLine;

            // Where this build cannot start the title through Steam's software, the player may try
            // it without, whatever is in the way of the Direct path. With a build that could,
            // the page offers nothing new, and keeps the switch only while it is on. A 32-bit
            // title never goes through Steam's software, whatever the build.
            offers = starts && !scanning && decision.OffersWithoutSteam
                && (decision.Verdict == SteamLaunchVerdict.WithoutSteam
                    || refusal is DockRefusal.NoSupportedBuild or DockRefusal.ThirtyBit or DockRefusal.ThirtyBitSteam);

            LaunchText = decision.Verdict switch
            {
                SteamLaunchVerdict.Direct or SteamLaunchVerdict.WithoutSteam or SteamLaunchVerdict.Dock
                    or SteamLaunchVerdict.NotClassified when scanning => Checking,
                SteamLaunchVerdict.Direct => StartsDirectly,
                SteamLaunchVerdict.Dock => why ?? dockReadiness?.Text ?? Checking,
                SteamLaunchVerdict.NotClassified => NotClassifiedYet,

                // Not installed or waiting for an update: the install controls and the update line speak.
                _ => string.Empty,
            };

            // The reasons of a decision that a running scan may change are not shown.
            if (scanning && LaunchText == Checking)
            {
                lines.Clear();
            }
        }

        LaunchReasonItems = lines;
        LaunchReasons = string.Join(Environment.NewLine, lines);
        ShowsPlay = showsPlay;
        ShowsCheckAgain = showsCheckAgain;
        Entries = _compat;
        IsAwaitingCheck = _compat is not null
            && (scanning || (Decision?.Verdict == SteamLaunchVerdict.Dock && dockReadiness is null));
        DockRefused = scanning ? null : dockReadiness?.Refusal;
        CanCheckAgain = showsCheckAgain && !scanning;
        ShowDockDownload(scanning ? null : dockReadiness);
        ShowController(scanning, offers, lines);
        WithoutSteam = offers && !IsLaunchLive && !IsRemovingWindowsFiles
            ? new(
                Decision!.Verdict == SteamLaunchVerdict.WithoutSteam,
                AskTheList(),
                _steam.Games!.Controller.CanLaunch,
                SteamLaunchDecision.ProtectionOf(_compat!, latest))
            : null;
        ProgramsOffer = starts && !scanning ? ProgramsOf(latest, refusal, offers) : null;

        // Last, because the check shows the state again at once.
        if (checksForLine)
        {
            LineCheck = CheckFilesAsync(_steam.Classification!);
        }
    }

    // Whether the account's latest list has the title and, where it does not, what could change that. Only a player
    // whose sign-in is not kept has to sign in.
    private ListAnswer AskTheList()
    {
        if (_title?.IsOwned == true)
        {
            return ListAnswer.HasTitle;
        }

        return _session?.Status switch
        {
            null => ListAnswer.LacksTitle,
            { State: SteamSessionState.LoggedOn } => _steam.Library.State switch
            {
                { IsSyncing: true } => ListAnswer.Reading,
                { SyncProblem.Length: > 0 } => ListAnswer.OutOfReach,
                { SyncedAt: null } => ListAnswer.Reading,
                _ => ListAnswer.LacksTitle,
            },
            { NeedsSignIn: true } => ListAnswer.SignedOut,
            { IsAtRest: true } => ListAnswer.OutOfReach,
            _ => ListAnswer.Connecting,
        };
    }

    // The programs that the player may choose from: where none is known and nothing else can start
    // the title, where they have chosen before, and where the title is a try with more than one.
    private ProgramsOffer? ProgramsOf(SteamScan? latest, DockRefusal? refusal, bool isTry)
    {
        if (!_installed || _updatePending || IsLaunchLive || IsRemovingWindowsFiles
            || latest is not { Failed: false }
            || _compat is not { Device.Status: not TitleEntryStatus.Rejected })
        {
            return null;
        }

        var inForce = _compat.Effective.Executable?.Path;
        var none = inForce is null && latest.Programs.Count > 0
            && refusal is DockRefusal.NoSupportedBuild or DockRefusal.ThirtyBit or DockRefusal.ThirtyBitSteam;
        return none || _compat.Device.Entry?.Executable is not null || (isTry && latest.Programs.Count > 1)
            ? new(latest.Programs, inForce)
            : null;
    }

    // The offer of the client packages, and the progress of their download.
    private void ShowDockDownload(DockReadiness? readiness)
    {
        var download = _steam.Games?.Controller.Dock?.Download;
        var offers = download is not null && readiness is { Refusal: DockRefusal.PackagesMissing };
        ShowsDockDownload = offers;
        IsDownloadingDock = offers && download!.IsRunning;
        CanDownloadDock = offers && !download!.IsRunning && _steam.Games!.Controller is { IsBusy: false, Unavailable: null };
        DockDownloadText = offers ? TitleTexts.DownloadSize(LibraryText.Size(readiness!.MissingBytes)) : string.Empty;
        DockNote = offers ? download!.Note : string.Empty;
        DockProgressValue = IsDownloadingDock && download!.TotalBytes > 0
            ? Math.Clamp((double)download.ReceivedBytes / download.TotalBytes, 0, 1)
            : 0;
        DockProgressText = IsDownloadingDock
            ? TitleTexts.DockProgress(LibraryText.Size(download!.ReceivedBytes), LibraryText.Size(download.TotalBytes))
            : string.Empty;
        if (IsDownloadingDock)
        {
            LaunchText = DockTexts.Downloading;
        }
    }

    // What the launch flow allows and says, and the controls that a launch of this title locks.
    private void ShowController(bool scanning, bool offers, List<string> shown)
    {
        if (_steam.Games is not { } games)
        {
            CanLaunch = false;
            NeedsJit = false;
            LaunchStatus = string.Empty;
            IsLaunchLive = false;
            HasOutcome = false;
            Lock(busy: false);
            return;
        }

        // A decision that changed since the tap ends what the tap's outcome may show, for good.
        if (_launchVerdict is { } tapped && tapped != Decision?.Verdict)
        {
            _launchVerdict = null;
        }

        var controller = games.Controller;
        var ours = controller.Title == TitleId.Steam(_appId);
        var live = ours && controller.Phase is GameLaunchPhase.Checking or GameLaunchPhase.Preparing or GameLaunchPhase.Starting
            or GameLaunchPhase.Launching or GameLaunchPhase.Running or GameLaunchPhase.Stopping;
        var outcome = ours && !live && controller.Phase != GameLaunchPhase.Idle
            && _launchVerdict is { } verdict && verdict == Decision?.Verdict;
        IsLaunchLive = live;
        HasOutcome = outcome;
        IsRemovingWindowsFiles = controller.IsRemovingWindowsFiles(TitleId.Steam(_appId));
        Lock(busy: live || IsRemovingWindowsFiles);
        CanLaunch = ShowsPlay && !scanning && controller.CanLaunch;
        NeedsJit = outcome && controller.Phase == GameLaunchPhase.NeedsJit && _navigator is not null && _jitSetup is not null;
        if (live)
        {
            // While the flow works on this title, its message is the headline.
            LaunchText = controller.Message.Length > 0 ? controller.Message : LaunchText;
            LaunchStatus = string.Empty;
        }
        else if (outcome && controller.Phase is GameLaunchPhase.Refused or GameLaunchPhase.Failed)
        {
            // A refused or failed launch heads the place; a refusal's lines that the page already
            // lists as reasons are left out.
            var repeated = new HashSet<string>(shown, StringComparer.Ordinal) { SteamLaunchDecision.TextOf(SteamLaunchReason.NeedsDockPath) };
            LaunchText = NotStarted;
            LaunchStatus = string.Join(
                Environment.NewLine,
                controller.Message.Split(Environment.NewLine).Where(line => line.Length > 0 && !repeated.Contains(line)));
        }
        else if (outcome)
        {
            // Waiting for JIT, or a session that ended: the flow's message is the headline.
            LaunchText = controller.Message.Length > 0 ? controller.Message : LaunchText;
            LaunchStatus = string.Empty;
        }
        else if ((ShowsPlay || ShowsDockDownload || offers) && controller.Unavailable is { } unavailable)
        {
            LaunchStatus = unavailable;
        }
        else if ((ShowsPlay || offers) && controller.SessionUsed)
        {
            LaunchStatus = SessionUsedText;
        }
        else
        {
            LaunchStatus = string.Empty;
        }
    }

    // While a launch of this title runs, its files must stay: no removal and no update. While they go,
    // neither begins again.
    private void Lock(bool busy)
    {
        CanRemove = _removable && !busy;
        CanUpdate = _updatable && !busy;
        ConfirmsRemoval &= CanRemove;
    }

    // The decision's lines without the one that the headline already says.
    private static IEnumerable<string> TextsOf(SteamLaunchDecision decision, SteamLaunchReason headline) =>
        decision.Reasons.Where(reason => reason != headline).Select(SteamLaunchDecision.TextOf);

    [RelayCommand]
    private Task InstallAsync() => _updatable && !CanUpdate
        ? Task.CompletedTask // An update waits while a launch of this title needs its files.
        : RequestAsync(static (library, appId) => library.InstallAsync(appId, CancellationToken.None));

    [RelayCommand]
    private Task ResumeAsync() => RequestAsync(static (library, appId) => library.ResumeAsync(appId, CancellationToken.None));

    [RelayCommand]
    private async Task PauseAsync()
    {
        try
        {
            await _steam.Library.PauseAsync(_appId);
            AnswerText = string.Empty;
            _answerFromCheck = false;
        }
        catch (Exception exception)
        {
            Failed("Pausing", exception);
        }
    }

    // The first button. It asks when something was written, and a second tap on it only asks again.
    [RelayCommand]
    private async Task AskCancelAsync()
    {
        if (_download is { WrittenBytes: > 0 } download)
        {
            CancelQuestion = SteamTitleTexts.CancelQuestion(download.WrittenBytes, download.IsUpdate);
            ConfirmsCancel = true;
            return;
        }

        await CancelNowAsync();
    }

    // The question's own button.
    [RelayCommand]
    private Task CancelAsync() => ConfirmsCancel ? CancelNowAsync() : Task.CompletedTask;

    private async Task CancelNowAsync()
    {
        ConfirmsCancel = false;
        try
        {
            await _steam.Library.CancelAsync(_appId);
            AnswerText = string.Empty;
            _answerFromCheck = false;
        }
        catch (Exception exception)
        {
            Failed("Cancelling", exception);
        }
    }

    [RelayCommand]
    private void KeepDownload() => ConfirmsCancel = false;

    [RelayCommand]
    private void AskRemoval()
    {
        // No title is removed while an export runs, so no question comes, and none for a second export.
        if (CanRemove && Saves?.IsBusy == true)
        {
            AnswerText = TitleTexts.FilesAreRead;
            _answerFromCheck = false;
            return;
        }

        ConfirmsRemoval = CanRemove;
    }

    [RelayCommand]
    private void KeepTitle() => ConfirmsRemoval = false;

    [RelayCommand]
    private Task RemoveAsync() => TakeAwayAsync(withWindowsFiles: false);

    [RelayCommand]
    private Task RemoveWithWindowsFilesAsync() => TakeAwayAsync(withWindowsFiles: true);

    private async Task TakeAwayAsync(bool withWindowsFiles)
    {
        if (!ConfirmsRemoval || !CanRemove || (withWindowsFiles && _steam.Games is null))
        {
            return;
        }

        ConfirmsRemoval = false;

        // No copy and no export reads any files until the title has gone or stays. Without games, nothing does.
        IDisposable? alone = null;
        if (_steam.Games is { } games && !games.Controller.TryKeepReadersOut(out alone))
        {
            _answerFromCheck = false;
            AnswerText = TitleTexts.FilesAreRead;
            return;
        }

        using var removing = alone;
        if (!withWindowsFiles)
        {
            await RemoveTitleAsync(windowsFilesGone: false);
            return;
        }

        var (controller, id) = (_steam.Games!.Controller, TitleId.Steam(_appId));
        _answerFromCheck = false;

        // From here until the title has gone or stays, every page of it is busy.
        using var removal = controller.BeginRemovalWithFiles(id);
        if (removal is null)
        {
            return;
        }

        AnswerText = string.Empty;

        // The Windows files come first: where they cannot go, the title stays as it is.
        if (await DeleteWindowsFilesAsync(controller, id))
        {
            await RemoveTitleAsync(windowsFilesGone: true);
        }
        else
        {
            AnswerText = TitleTexts.RemovalFailed;
        }
    }

    // A failure must not leave the command, because that would end the app.
    private async Task<bool> DeleteWindowsFilesAsync(GameSessionController controller, TitleId id)
    {
        try
        {
            return await controller.DeleteWindowsFilesAsync(id, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Deleting a title's Windows files failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private async Task RemoveTitleAsync(bool windowsFilesGone)
    {
        try
        {
            await _steam.Library.RemoveAsync(_appId, CancellationToken.None);
            AnswerText = string.Empty;
            _answerFromCheck = false;
        }
        catch (IOException exception)
        {
            // Either the title counts as removed and the next start deletes the rest, or the removal
            // could not begin and the title is untouched; the library's state says which.
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Removing a title failed with {exception.GetType().Name}.");
            var untouched = _steam.Library.State.Titles.Any(title => title.AppId == _appId && title.IsInstalled);
            AnswerText = !untouched ? TitleTexts.RemovedPartly
                : windowsFilesGone ? TitleTexts.OnlyWindowsFilesRemoved
                : TitleTexts.RemovalFailed;
            _answerFromCheck = false;
        }
        catch (Exception exception)
        {
            Failed("Removing", exception);
            AnswerText = windowsFilesGone ? TitleTexts.OnlyWindowsFilesRemoved : AnswerText;
        }
    }

    // Asks the library for an install, an update or a resume, and shows why it refuses one.
    private async Task RequestAsync(Func<ISteamLibrary, uint, Task<InstallAnswer>> request)
    {
        // What the last request said would stand over what this one waits for.
        AnswerText = string.Empty;
        _answerFromCheck = false;
        _refused = null;
        if (Requests is { } requests)
        {
            await requests.AskAsync(_appId, () => request(_steam.Library, _appId), Refuse);
            return;
        }

        try
        {
            var answer = await request(_steam.Library, _appId);
            if (answer.IsAccepted)
            {
                AnswerText = string.Empty;
            }
            else
            {
                Refuse(answer);
            }
        }
        catch (Exception exception)
        {
            Failed("The request", exception);
        }
    }

    private void Refuse(InstallAnswer answer)
    {
        AnswerText = SteamTitleTexts.Refusal(answer);
        _refused = (AnswerText, _download?.Status);
    }

    private void Failed(string what, Exception exception)
    {
        Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"{what} failed with {exception.GetType().Name}.");
        AnswerText = SteamTitleTexts.DidNotWork;
        _answerFromCheck = false;
    }

    // Reads the library's state afresh and shows it. It runs on the UI thread.
    private void Refresh()
    {
        var state = _steam.Library.State;
        _title = state.Titles.FirstOrDefault(title => title.AppId == _appId);
        _download = state.Downloads.FirstOrDefault(download => download.AppId == _appId);
        ForgetOutdatedRefusal();
        IsKnown = _title is not null || _download is not null;
        MissingText = IsKnown ? string.Empty : TitleTexts.NotInLibrary;
        MissingFrom = IsKnown ? null : AskTheList();
        WaitsForSteam = Requests?.IsWaiting(_appId) == true;

        var status = _download?.Status ?? _title?.Install.Status ?? InstallStatus.NotInstalled;
        var installed = _title is { IsInstalled: true } || status is InstallStatus.Installed or InstallStatus.UpdatePending;
        var finishing = _download is { IsFinishing: true };
        var updatePending = _title is { IsUpdatePending: true } || status == InstallStatus.UpdatePending;

        IsOnDevice = installed;
        StateText = StateWords(status, _download, _title);
        SizeText = (_download?.TotalBytes ?? _title?.Size) is { } size ? LibraryText.Size(size) : TitleTexts.NotKnown;
        ShowProgress();
        UpdateText = installed && updatePending ? UpdateNeeded : string.Empty;
        ProblemText = _title is { InstallProblem: { Length: > 0 } problem } && !installed && _download is null ? problem : string.Empty;

        CanInstall = IsKnown && _download is null && status == InstallStatus.NotInstalled && ProblemText.Length == 0;
        _updatable = _download is null && installed && updatePending;
        CanPause = _download is { Status: InstallStatus.Queued or InstallStatus.Downloading } && !finishing;
        CanResume = _download is { Status: InstallStatus.Paused or InstallStatus.Failed };
        CanCancel = _download is not null && !finishing;
        _removable = installed && _download is not { Status: InstallStatus.Queued or InstallStatus.Downloading };

        // As the launch decides it: an installed title with any download of it waits for that update.
        _installed = _title is { IsInstalled: true };
        _updatePending = _steam.Library.IsUpdatePending(_appId) || _title is { IsUpdatePending: true } || (_installed && _download is not null);
        ShowLaunch();

        // A question that no longer fits the state goes away with the button that asked it; the
        // removal's question goes in ShowLaunch, which also knows of a launch.
        ConfirmsCancel &= CanCancel;

        // An open question says how much would be deleted now.
        if (ConfirmsCancel && _download is { } download)
        {
            CancelQuestion = SteamTitleTexts.CancelQuestion(download.WrittenBytes, download.IsUpdate);
        }
    }

    // A refusal is out of date once the download is no longer as it was, as when the Downloads tab started it.
    private void ForgetOutdatedRefusal()
    {
        if (_refused is var (text, status) && _download?.Status != status)
        {
            // Another command's answer may have taken the refusal's place, and that one stays.
            if (AnswerText == text)
            {
                AnswerText = string.Empty;
            }

            _refused = null;
        }
    }

    private void ShowProgress()
    {
        HasProgress = _download is not null;
        IsFailed = _download?.Status == InstallStatus.Failed;
        DownloadNote = _download?.Note ?? string.Empty;
        if (_download is not { } download)
        {
            ProgressValue = 0;
            ProgressText = string.Empty;
            return;
        }

        ProgressValue = download.Progress;
        if (download.IsFinishing)
        {
            ProgressText = TitleTexts.CheckingFiles;
        }
        else
        {
            ProgressText = SteamTitleTexts.Progress(download);
        }
    }

    private static string StateWords(InstallStatus status, SteamDownload? download, SteamTitle? title)
    {
        var updating = download?.IsUpdate == true;
        var percent = LibraryText.Percent(download?.Progress ?? title?.Install.DownloadProgress ?? 0);
        return status switch
        {
            InstallStatus.NotInstalled => TitleTexts.NotInstalled,
            InstallStatus.Queued => updating ? TitleTexts.UpdateQueued : TitleTexts.Queued,
            InstallStatus.Downloading => updating ? TitleTexts.Updating(percent) : TitleTexts.Downloading(percent),
            InstallStatus.Paused => TitleTexts.Paused(percent),
            InstallStatus.Failed => updating ? TitleTexts.UpdateFailed : TitleTexts.DownloadFailed,
            InstallStatus.Installed => TitleTexts.Installed,
            InstallStatus.UpdatePending => TitleTexts.UpdatePending,
            _ => TitleTexts.NotInstalled,
        };
    }

    private void ShowRating(CompatTitle compat)
    {
        var settings = compat.Effective;
        HasRating = true;
        RatingText = settings.Rating switch
        {
            CompatRating.Perfect => TitleTexts.Perfect,
            CompatRating.Playable => TitleTexts.Playable,
            CompatRating.Runs => TitleTexts.Runs,
            CompatRating.Boots => TitleTexts.Boots,
            CompatRating.Broken => TitleTexts.Broken,
            _ => TitleTexts.Untested,
        };
        LaunchPathText = settings.Launch switch
        {
            LaunchDecision.Direct => TitleTexts.Direct,
            LaunchDecision.Dock => TitleTexts.Dock,
            LaunchDecision.Refused => TitleTexts.CannotStart,
            _ => TitleTexts.Unclassified,
        };
        RatingNote = settings.ReviewedClassification == ReviewedClassificationUse.OtherProgram
            ? TitleTexts.RecordOfOtherProgram
            : settings.LatestNotes;
    }
}
