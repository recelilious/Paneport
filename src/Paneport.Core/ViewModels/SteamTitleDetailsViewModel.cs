// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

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
    public const string CannotStartYet = "This version installs Steam games. It cannot start them yet.";

    /// <summary>What an update that is pending says, because the title does not start before it.</summary>
    public const string UpdateNeeded = "An update is needed before this game can start.";

    /// <summary>What the page says of a title that the launch decision lets start (steam-classification.md section 11).</summary>
    public const string StartsDirectly = "Starts directly.";

    /// <summary>What the page says of a title that needs the Dock path.</summary>
    public const string NeedsDock = "Needs the Dock path, which this version does not have yet.";

    /// <summary>What the page says of a title whose files are not classified.</summary>
    public const string NotClassifiedYet = "Not classified yet.";

    /// <summary>What the page adds where the head classifies no Steam titles, such as the desktop's.</summary>
    public const string DoesNotClassify = "This version of Paneport does not classify Steam games, so it does not start them.";

    /// <summary>What the page adds where the head classifies Steam titles but starts no games.</summary>
    public const string StartsNoGames = "This version of Paneport does not start games.";

    /// <summary>What the page says while it scans the title's files again.</summary>
    public const string Checking = "Checking the game's files.";

    private readonly uint _appId;
    private readonly string _name;
    private readonly SteamLibraryServices _steam;
    private readonly SteamFollower _follower;
    private readonly SteamFollower _classifiedFollower;
    private readonly EventHandler<uint> _onClassified;
    private readonly INavigator? _navigator;
    private readonly Func<PageViewModel>? _jitSetup;
    private SteamTitle? _title;
    private SteamDownload? _download;
    private CompatTitle? _compat;
    private bool _installed;
    private bool _updatePending;

    /// <summary>Creates the page.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="name">The name that the page shows until the library gives one.</param>
    /// <param name="steam">The Steam library and what goes with it.</param>
    /// <param name="log">The log.</param>
    /// <param name="navigator">Opens the JIT setup page, or null where the page offers none.</param>
    /// <param name="jitSetup">Makes the JIT setup page, or null where the head has none.</param>
    public SteamTitleDetailsViewModel(
        uint appId,
        string name,
        SteamLibraryServices steam,
        ILog log,
        INavigator? navigator = null,
        Func<PageViewModel>? jitSetup = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _appId = appId;
        _name = name;
        _steam = steam;
        _navigator = navigator;
        _jitSetup = jitSetup;
        _follower = new SteamFollower(steam.Dispatcher, Refresh);
        _classifiedFollower = new SteamFollower(steam.Dispatcher, () => _ = ReloadCompatAsync());
        _onClassified = (_, classified) =>
        {
            if (classified == _appId)
            {
                _classifiedFollower.Handler(this, EventArgs.Empty);
            }
        };
        SourceText = string.Create(CultureInfo.InvariantCulture, $"Steam app {appId}");
        Refresh();
    }

    /// <inheritdoc/>
    public override string Header => _name;

    /// <summary>Gets where the title comes from, such as <c>Steam app 480</c>.</summary>
    public string SourceText { get; }

    /// <summary>
    /// Gets the launch state in a few words where a local title has its Play button: from the
    /// decision of steam-classification.md section 8, or an empty text while the title is not
    /// installed or waits for an update, where the install controls and the update line speak.
    /// </summary>
    [ObservableProperty]
    public partial string LaunchText { get; private set; } = CannotStartYet;

    /// <summary>Gets the reasons of the launch decision, one per line, or an empty text.</summary>
    [ObservableProperty]
    public partial string LaunchReasons { get; private set; } = string.Empty;

    /// <summary>Gets what the launch flow says of this title, or an empty text.</summary>
    [ObservableProperty]
    public partial string LaunchStatus { get; private set; } = string.Empty;

    /// <summary>Gets whether the Play button shows: the decision is Direct and the head starts Steam games.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    public partial bool CanLaunch { get; private set; }

    /// <summary>Gets whether the Check again button shows, for a title that is not classified.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    public partial bool CanCheckAgain { get; private set; }

    /// <summary>Gets whether the page scans the title's files again.</summary>
    [ObservableProperty]
    public partial bool IsChecking { get; private set; }

    /// <summary>Gets whether the launch flow waits for JIT, and the Set up JIT button shows.</summary>
    [ObservableProperty]
    public partial bool NeedsJit { get; private set; }

    /// <summary>Gets the launch decision of the title, or null until the compatibility database was read.</summary>
    public SteamLaunchDecision? Decision { get; private set; }

    /// <summary>Gets the install state in words, with the progress of a download.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>Gets the size of the files, or "Not known".</summary>
    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    /// <summary>Gets the way the title starts, as the compatibility database gives it.</summary>
    [ObservableProperty]
    public partial string LaunchPathText { get; private set; } = "Not classified yet";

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
    public string RemovalQuestion { get; } =
        "Remove this game from this device? Its files are deleted. Saves inside the game's folder go with it. Saves in the Windows files stay.";

    /// <summary>Gets what the cancel question says, with the size that was written.</summary>
    [ObservableProperty]
    public partial string CancelQuestion { get; private set; } = string.Empty;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => LoadCompatAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _follower.Activate();
        _classifiedFollower.Activate();
        _steam.Library.Changed += _follower.Handler;
        if (_steam.Classification is { } classification)
        {
            classification.Classified += _onClassified;
        }

        if (_steam.Games is { } games)
        {
            games.Controller.PropertyChanged += OnControllerChanged;
        }

        Refresh();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _follower.Deactivate();
        _classifiedFollower.Deactivate();
        _steam.Library.Changed -= _follower.Handler;
        if (_steam.Classification is { } classification)
        {
            classification.Classified -= _onClassified;
        }

        if (_steam.Games is { } games)
        {
            games.Controller.PropertyChanged -= OnControllerChanged;
        }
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
        }
    }

    private async Task LoadCompatAsync(CancellationToken cancellationToken)
    {
        if (_steam.Compat is not { } compat)
        {
            return;
        }

        try
        {
            _compat = await compat.LoadAsync(TitleId.Steam(_appId), cancellationToken);
            ShowRating(_compat);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The message of such an exception can hold a path, so only its type is logged.
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Reading the rating failed with {exception.GetType().Name}.");
            HasRating = false;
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

        await games.Controller.LaunchAsync(TitleId.Steam(_appId), cancellationToken);
        ShowLaunch();
    }

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private async Task CheckAgainAsync()
    {
        if (_steam.Classification is not { } classification || !CanCheckAgain)
        {
            return;
        }

        IsChecking = true;
        ShowLaunch();
        try
        {
            await classification.ClassifyAsync(_appId, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Failed("Checking the files", exception);
        }
        finally
        {
            IsChecking = false;
        }

        await LoadCompatAsync(CancellationToken.None);
    }

    [RelayCommand]
    private Task OpenJitSetupAsync(CancellationToken cancellationToken) =>
        _navigator is not null && _jitSetup is not null
            ? _navigator.PushAsync(_jitSetup(), cancellationToken)
            : Task.CompletedTask;

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(GameSessionController.Phase) or nameof(GameSessionController.Message))
        {
            ShowLaunch();
        }
    }

    // Shows the launch decision and what the launch flow says. It runs on the UI thread.
    private void ShowLaunch()
    {
        if (_compat is null)
        {
            Decision = null;
            LaunchText = _steam.Compat is null ? CannotStartYet : string.Empty;
            LaunchReasons = string.Empty;
            CanLaunch = false;
            CanCheckAgain = false;
            NeedsJit = false;
            LaunchStatus = string.Empty;
            return;
        }

        var decision = SteamLaunchDecision.Decide(_installed, _updatePending, _compat, _steam.Classification?.LatestOf(_appId));
        Decision = decision;
        var classifies = _steam.Classification is not null;
        var starts = classifies && _steam.Games is not null;
        var lines = new List<string>();
        switch (decision.Verdict)
        {
            case SteamLaunchVerdict.Direct:
                LaunchText = StartsDirectly;
                if (!starts)
                {
                    lines.Add(classifies ? StartsNoGames : DoesNotClassify);
                }

                break;
            case SteamLaunchVerdict.Dock:
                LaunchText = NeedsDock;
                lines.AddRange(TextsOf(decision, SteamLaunchReason.NeedsDockPath));
                break;
            case SteamLaunchVerdict.NotClassified:
                LaunchText = IsChecking ? Checking : NotClassifiedYet;
                lines.AddRange(TextsOf(decision, SteamLaunchReason.NotClassified));
                if (!classifies)
                {
                    lines.Add(DoesNotClassify);
                }

                break;
            default:
                // Not installed or waiting for an update: the install controls and the update line speak.
                LaunchText = string.Empty;
                break;
        }

        LaunchReasons = string.Join(Environment.NewLine, lines);
        CanCheckAgain = classifies && decision.Verdict == SteamLaunchVerdict.NotClassified && !IsChecking;
        ShowController(starts && decision.CanLaunch);
    }

    private void ShowController(bool direct)
    {
        if (_steam.Games is not { } games)
        {
            CanLaunch = false;
            NeedsJit = false;
            LaunchStatus = string.Empty;
            return;
        }

        var controller = games.Controller;
        var ours = controller.Title == TitleId.Steam(_appId);
        CanLaunch = direct && controller.CanLaunch;
        NeedsJit = ours && controller.Phase == GameLaunchPhase.NeedsJit && _navigator is not null && _jitSetup is not null;
        if (!direct)
        {
            LaunchStatus = ours && controller.Message.Length > 0 ? controller.Message : string.Empty;
        }
        else if (controller.Unavailable is { } unavailable)
        {
            LaunchStatus = unavailable;
        }
        else if (controller.SessionUsed)
        {
            LaunchStatus = "A game already ran since Paneport was opened. Close it and open it again to play.";
        }
        else
        {
            LaunchStatus = ours ? controller.Message : string.Empty;
        }
    }

    // The decision's lines without the one that the headline already says.
    private static IEnumerable<string> TextsOf(SteamLaunchDecision decision, SteamLaunchReason headline) =>
        decision.Reasons.Where(reason => reason != headline).Select(SteamLaunchDecision.TextOf);

    [RelayCommand]
    private Task InstallAsync() => RequestAsync(static (library, appId) => library.InstallAsync(appId, CancellationToken.None));

    [RelayCommand]
    private Task ResumeAsync() => RequestAsync(static (library, appId) => library.ResumeAsync(appId, CancellationToken.None));

    [RelayCommand]
    private async Task PauseAsync()
    {
        try
        {
            await _steam.Library.PauseAsync(_appId);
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
        }
        catch (Exception exception)
        {
            Failed("Cancelling", exception);
        }
    }

    [RelayCommand]
    private void KeepDownload() => ConfirmsCancel = false;

    [RelayCommand]
    private void AskRemoval() => ConfirmsRemoval = true;

    [RelayCommand]
    private void KeepTitle() => ConfirmsRemoval = false;

    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (!ConfirmsRemoval)
        {
            return;
        }

        ConfirmsRemoval = false;
        try
        {
            await _steam.Library.RemoveAsync(_appId, CancellationToken.None);
            AnswerText = string.Empty;
        }
        catch (IOException exception)
        {
            // Either the title counts as removed and the next start deletes the rest, or the removal
            // could not begin and the title is untouched; the library's state says which.
            Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"Removing a title failed with {exception.GetType().Name}.");
            var untouched = _steam.Library.State.Titles.Any(title => title.AppId == _appId && title.IsInstalled);
            AnswerText = untouched
                ? "The game could not be removed. Try again."
                : "The game was removed, but some of its files could not be deleted. Paneport tries again at its next start.";
        }
        catch (Exception exception)
        {
            Failed("Removing", exception);
        }
    }

    // Asks the library for an install, an update or a resume, and shows why it refuses one.
    private async Task RequestAsync(Func<ISteamLibrary, uint, Task<InstallAnswer>> request)
    {
        try
        {
            var answer = await request(_steam.Library, _appId);
            AnswerText = answer.IsAccepted ? string.Empty : SteamTitleTexts.Refusal(answer);
        }
        catch (Exception exception)
        {
            Failed("The request", exception);
        }
    }

    private void Failed(string what, Exception exception)
    {
        Log.Write(LogLevel.Warning, nameof(SteamTitleDetailsViewModel), $"{what} failed with {exception.GetType().Name}.");
        AnswerText = SteamTitleTexts.DidNotWork;
    }

    // Reads the library's state afresh and shows it. It runs on the UI thread.
    private void Refresh()
    {
        var state = _steam.Library.State;
        _title = state.Titles.FirstOrDefault(title => title.AppId == _appId);
        _download = state.Downloads.FirstOrDefault(download => download.AppId == _appId);
        IsKnown = _title is not null || _download is not null;
        MissingText = IsKnown ? string.Empty : "This title is not in your library any more.";

        var status = _download?.Status ?? _title?.Install.Status ?? InstallStatus.NotInstalled;
        var installed = _title is { IsInstalled: true } || status is InstallStatus.Installed or InstallStatus.UpdatePending;
        var finishing = _download is { IsFinishing: true };
        var updatePending = _title is { IsUpdatePending: true } || status == InstallStatus.UpdatePending;

        StateText = StateWords(status, _download, _title);
        SizeText = (_download?.TotalBytes ?? _title?.Size) is { } size ? LibraryText.Size(size) : "Not known";
        ShowProgress();
        UpdateText = installed && updatePending ? UpdateNeeded : string.Empty;
        ProblemText = _title is { InstallProblem: { Length: > 0 } problem } && !installed && _download is null ? problem : string.Empty;

        CanInstall = IsKnown && _download is null && status == InstallStatus.NotInstalled && ProblemText.Length == 0;
        CanUpdate = _download is null && installed && updatePending;
        CanPause = _download is { Status: InstallStatus.Queued or InstallStatus.Downloading } && !finishing;
        CanResume = _download is { Status: InstallStatus.Paused or InstallStatus.Failed };
        CanCancel = _download is not null && !finishing;
        CanRemove = installed && _download is not { Status: InstallStatus.Queued or InstallStatus.Downloading };

        // As the launch decides it: an installed title with any download of it waits for that update.
        _installed = _title is { IsInstalled: true };
        _updatePending = _steam.Library.IsUpdatePending(_appId) || _title is { IsUpdatePending: true } || (_installed && _download is not null);
        ShowLaunch();

        // A question that no longer fits the state goes away with the button that asked it.
        ConfirmsRemoval &= CanRemove;
        ConfirmsCancel &= CanCancel;

        // An open question says how much would be deleted now.
        if (ConfirmsCancel && _download is { } download)
        {
            CancelQuestion = SteamTitleTexts.CancelQuestion(download.WrittenBytes, download.IsUpdate);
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
            ProgressText = "Checking the files";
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
            InstallStatus.NotInstalled => "Not installed",
            InstallStatus.Queued => updating ? "Update queued" : "Queued",
            InstallStatus.Downloading => string.Create(CultureInfo.InvariantCulture, $"{(updating ? "Updating" : "Downloading")}, {percent}%"),
            InstallStatus.Paused => string.Create(CultureInfo.InvariantCulture, $"Paused, {percent}%"),
            InstallStatus.Failed => updating ? "Update failed" : "Download failed",
            InstallStatus.Installed => "Installed",
            InstallStatus.UpdatePending => "Update pending",
            _ => "Not installed",
        };
    }

    private void ShowRating(CompatTitle compat)
    {
        var settings = compat.Effective;
        HasRating = true;
        RatingText = settings.Rating switch
        {
            CompatRating.Perfect => "Perfect",
            CompatRating.Playable => "Playable",
            CompatRating.Runs => "Runs",
            CompatRating.Boots => "Boots",
            CompatRating.Broken => "Broken",
            _ => "Untested",
        };
        LaunchPathText = settings.Launch switch
        {
            LaunchDecision.Direct => "Direct",
            LaunchDecision.Dock => "Dock",
            LaunchDecision.Refused => "Cannot start",
            _ => "Not classified yet",
        };
        RatingNote = settings.ReviewedClassification == ReviewedClassificationUse.OtherProgram
            ? "The rating and the reviewed settings of this title belong to another program than the one this device runs."
            : settings.Reports.LastOrDefault(report => !string.IsNullOrWhiteSpace(report.Notes))?.Notes ?? string.Empty;
    }
}
