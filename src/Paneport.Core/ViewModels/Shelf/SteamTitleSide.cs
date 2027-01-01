// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Dock;
using Paneport.Core.Launch;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels.Shelf;

// A Steam title on its page (docs/design/native-pages.md section 11).
internal sealed class SteamTitleSide : TitleSide
{
    private readonly SteamTitleDetailsViewModel _model;
    private readonly SteamLibraryServices _steam;
    private readonly Action _showDownloads;
    private readonly Func<CancellationToken, Task> _signIn;
    private readonly Func<Task> _askSteamAgain;
    private readonly AsyncRelayCommand _tryIt;
    private readonly AsyncRelayCommand _turnOn;
    private readonly RelayCommand _keepOff;

    // One command for each program of the menu, so that a redraw does not replace it.
    private readonly Dictionary<string, AsyncRelayCommand> _choices = new(StringComparer.Ordinal);

    // The question before the choice turns on, while it is asked: whether its yes also starts the
    // title.
    private bool? _asksToStart;

    // The choice that is being saved, which the switch shows meanwhile.
    private bool? _saving;

    // Whether a choice of the program is being saved and the files are checked with it.
    private bool _choosing;

    public SteamTitleSide(
        SteamTitleDetailsViewModel model,
        SteamLibraryServices steam,
        Action showDownloads,
        Func<CancellationToken, Task> signIn,
        Func<Task> askSteamAgain)
        : base(TitleId.Steam(model.AppId), model.Saves)
    {
        _model = model;
        _steam = steam;
        _showDownloads = showDownloads;
        _signIn = signIn;
        _askSteamAgain = askSteamAgain;
        _tryIt = new AsyncRelayCommand(() => TurnOnAsync(start: true));
        _turnOn = new AsyncRelayCommand(() => TurnOnAsync(start: false));
        _keepOff = new RelayCommand(() =>
        {
            _asksToStart = null;
            RaiseChanged(redrawSwitch: true);
        });

        // The page follows the model after this, so the question is gone before the page reads it.
        model.PropertyChanged += OnOfferChanged;
    }

    public override PageViewModel Model => _model;

    protected override (ICommand Keep, ICommand Ask) Removal => (_model.KeepTitleCommand, _model.AskRemovalCommand);

    private string Name => _model.Header;

    public override TitleState Read()
    {
        var state = Button();
        if (_model.WaitsForSteam
            && state.Action is TitleAction.Download or TitleAction.Update or TitleAction.Resume or TitleAction.Retry
                or TitleAction.SignIn)
        {
            state = state with { CanAct = false, IsBusy = true, Line = LibraryTexts.ConnectingToSteam };
        }

        // An update's total is only what it writes, not the size of the game.
        var size = _model.IsOnDevice
            ? _model.HeldTitle?.Size
            : _model.HeldDownload?.TotalBytes ?? _model.HeldTitle?.Size;
        var read = state with
        {
            // The answer to the latest request stands until the next one.
            Line = _model.AnswerText.Length > 0 ? _model.AnswerText : state.Line,
            SourceLine = size is { } bytes ? $"Steam · {LibraryText.Size(bytes)}" : "Steam",
            Cover = _model.HeldTitle is { } title ? _steam.Covers?.Of(title.AppId, title.Cover) : null,
            Rating = TitleRating.Of(_model.Entries),
            HasSettings = _model.IsOnDevice && _steam is { Games: not null, Compat: not null },
            Menu = Menu(),
            Question = Question(),
            OffersPrograms = _model.ProgramsOffer is not null,
            Program = _model.ProgramsOffer is not { } programs ? string.Empty
                : programs.InForce is { } program ? FileNameOf(program)
                : TitlePageTexts.NotChosenYet,
            ProgramMenu = _model.ProgramsOffer is { } offer
                ? ProgramMenu(offer.Programs, offer.InForce, Name, CommandOf)
                : [],
            OffersSwitch = OffersSwitch,
            IsSwitchOn = _saving ?? _model.WithoutSteam?.IsOn == true,
            SwitchText = OffersSwitch ? TitlePageTexts.WithoutSteamSwitch : string.Empty,
            SwitchNote = !OffersSwitch ? string.Empty
                : _model.WithoutSteam!.IsOn ? TitlePageTexts.WithoutSteamWhileOn
                : TitlePageTexts.WithoutSteamWhileOff,
            CanChange = _saving is null && !_choosing,
            Facts =
            [
                new("App ID", _model.AppId.ToString(CultureInfo.InvariantCulture)),
                new(TitleTexts.LaunchPath, _model.LaunchPathText),
                new(DeveloperTexts.Reasons, _model.LaunchReasons, IsSentence: true),
                new(DeveloperTexts.ReportNotes, _model.RatingNote, IsSentence: true),
            ],
        };
        return WithExport(read, _model.IsOnDevice);
    }

    public override Task ActAsync(CancellationToken cancellationToken)
    {
        switch (Button().Action)
        {
            case TitleAction.Download or TitleAction.Update:
                return _model.InstallCommand.ExecuteAsync(null);
            case TitleAction.Resume or TitleAction.Retry:
                return _model.ResumeCommand.ExecuteAsync(null);
            case TitleAction.ShowDownload:
                _showDownloads();
                return Task.CompletedTask;
            // The page's own command does not last as long as a download or a check, during which the
            // button can change to one that must work. Execute, unlike a dropped task, still throws.
            case TitleAction.GetSteamSoftware:
                _model.DownloadDockCommand.Execute(null);
                return Task.CompletedTask;
            case TitleAction.CheckAgain:
                _model.CheckAgainCommand.Execute(null);
                return Task.CompletedTask;
            // The download asks for it, so that the sign-in says what goes on after it.
            case TitleAction.SignIn when _model.HeldDownload is not null:
                return _model.ResumeCommand.ExecuteAsync(null);
            case TitleAction.SignIn:
                return _signIn(cancellationToken);
            // It ends only when the session is up or has given up, and it says so by itself.
            case TitleAction.AskSteamAgain:
                _ = _askSteamAgain();
                return Task.CompletedTask;
            case TitleAction.Start when _model.WithoutSteam is { IsOn: false }:
                // Nothing starts before the player has read what a start without Steam means.
                _asksToStart = true;
                RaiseChanged(redrawSwitch: false);
                return Task.CompletedTask;
            case TitleAction.Start:
                return _model.LaunchCommand.ExecuteAsync(null);
            default:
                return Task.CompletedTask;
        }
    }

    // A check that the model began by itself counts as the page's own.
    public override Task CheckOnOpenAsync() =>
        _model.CanCheckAgain ? _model.CheckAgainCommand.ExecuteAsync(null) : _model.LineCheck;

    // The model follows its sources, and begins to read by itself whenever it shows.
    public override Task ReadAgainAsync() => _model.ShownRead;

    public override Task SwitchAsync(bool on)
    {
        if (_model.WithoutSteam is { IsOn: true } && !on)
        {
            // Taking the choice back asks nothing.
            return SaveAsync(chosen: false);
        }

        if (on && _model.WithoutSteam is { IsOn: false, IsInLibrary: true })
        {
            _asksToStart = false;
        }

        // The switch moves back to what is saved until the question is answered.
        RaiseChanged(redrawSwitch: true);
        return Task.CompletedTask;
    }

    public override void Leave()
    {
        base.Leave();
        if (_asksToStart is not null)
        {
            _asksToStart = null;
            RaiseChanged(redrawSwitch: false);
        }
    }

    protected override void ForgetFilesAreRead() => _model.ForgetFilesAreRead();

    // The section stands where the game may be tried: also while the choice is on and the game is
    // not in the player's list any more, so that it can be taken back.
    private bool OffersSwitch => _model.WithoutSteam is { } offer && (offer.IsOn || offer.IsInLibrary);

    // The question goes once there is nothing left to ask, and does not come back by itself.
    private void OnOfferChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(SteamTitleDetailsViewModel.WithoutSteam)
            && _model.WithoutSteam is not { IsOn: false, IsInLibrary: true })
        {
            _asksToStart = null;
        }
    }

    // The yes of the question. A second tap on it, or one after the question was given up, does
    // nothing.
    private async Task TurnOnAsync(bool start)
    {
        if (_asksToStart is null)
        {
            return;
        }

        if (await SaveAsync(chosen: true) && start
            && _model is { IsShown: true, CanLaunch: true, WithoutSteam: { IsOn: true, IsInLibrary: true } })
        {
            await _model.LaunchCommand.ExecuteAsync(null);
        }
    }

    private async Task<bool> SaveAsync(bool chosen)
    {
        _asksToStart = null;
        _saving = chosen;
        RaiseChanged(redrawSwitch: false);
        bool saved;
        try
        {
            saved = await _model.ChooseWithoutSteamAsync(chosen);
        }
        finally
        {
            _saving = null;
        }

        RaiseChanged(redrawSwitch: true);
        return saved;
    }

    // The first row that fits counts.
    private TitleState Button()
    {
        if (_model.IsRemovingWindowsFiles)
        {
            return Start(canAct: false, TitleTexts.Removing) with { IsBusy = true };
        }

        if (!_model.IsKnown)
        {
            return BringTheList(
                    _model.MissingFrom,
                    new(TitleAction.Download, ShelfTexts.Download, CanAct: false) { ActionLabel = ShelfTexts.DownloadOf(Name) },
                    LibraryTexts.SignInToInstall,
                    LibraryTexts.SteamNotReached)
                ?? new(TitleAction.None, string.Empty, CanAct: false) { Line = _model.MissingText };
        }

        if (_model.HeldDownload is { } download && DownloadButton(download) is { } downloading)
        {
            return downloading;
        }

        if (!_model.IsOnDevice)
        {
            var size = _model.HeldDownload?.TotalBytes ?? _model.HeldTitle?.Size;
            var text = size is { } bytes ? TitleTexts.DownloadSize(LibraryText.Size(bytes)) : ShelfTexts.Download;
            return new(TitleAction.Download, text, _model.CanInstall)
            {
                ActionLabel = ShelfTexts.DownloadOf(Name),
                Line = _model.ProblemText,
            };
        }

        if (_model.UpdateText.Length > 0)
        {
            return new(TitleAction.Update, ShelfTexts.Update, _model.CanUpdate)
            {
                ActionLabel = ShelfTexts.UpdateOf(Name),
                Line = _model.UpdateText,
            };
        }

        if (_model.IsLaunchLive)
        {
            return Start(canAct: false, _model.LaunchText) with { IsBusy = true };
        }

        if (_model.IsAwaitingCheck)
        {
            return Start(canAct: false, TitleTexts.Checking) with { IsBusy = true };
        }

        if (_model.IsDownloadingDock)
        {
            var percent = $"{LibraryText.Percent(_model.DockProgressValue)}%";
            return new(TitleAction.GetSteamSoftware, percent, CanAct: false)
            {
                Progress = _model.DockProgressValue,
                Line = DockTexts.Downloading,
            };
        }

        if (_model.ShowsDockDownload)
        {
            return new(TitleAction.GetSteamSoftware, _model.DockDownloadText, _model.CanDownloadDock)
            {
                Line = _model.DockNote.Length > 0 ? _model.DockNote
                    : _model.LaunchStatus.Length > 0 ? _model.LaunchStatus : _model.LaunchText,
            };
        }

        if (_saving is not null || _choosing)
        {
            return Start(canAct: false, string.Empty) with { IsBusy = true };
        }

        if (_model.ProgramsOffer is { InForce: null })
        {
            return ChooseProgram(TitlePageTexts.ProgramNotKnown);
        }

        if (_model.WithoutSteam is { } offer)
        {
            // Nothing starts for a game that the player's list does not have. The line says so also
            // where the model's headline is that of a refused start.
            if (!offer.IsInLibrary)
            {
                return BringTheList(
                        offer.List,
                        Start(canAct: false, string.Empty),
                        TitlePageTexts.SignInToTry,
                        TitlePageTexts.ListOutOfReach)
                    ?? Start(canAct: false, LaunchTexts.NotInSteamLibrary);
            }

            // The button asks first. While the flow is not free, the line says why.
            if (!offer.IsOn)
            {
                return offer.CanStart
                    ? Start(canAct: true, CanBeTried(offer.Protection))
                    : Start(canAct: false, WhyNotTried(offer.Protection));
            }
        }

        if (_model.CanLaunch)
        {
            return Start(canAct: true, _model.HasOutcome ? Lines(_model.LaunchText, _model.LaunchStatus) : string.Empty);
        }

        if (_model.ShowsCheckAgain)
        {
            return new(TitleAction.CheckAgain, TitleTexts.CheckAgain, _model.CanCheckAgain) { Line = WhyNot() };
        }

        return _model.DockRefused == DockRefusal.NotSignedIn
            ? new(TitleAction.SignIn, LibraryTexts.SignInToSteam, CanAct: true)
            {
                Line = Lines(_model.LaunchText, _model.LaunchStatus),
            }
            : Start(canAct: false, WhyNot());
    }

    // The button does what brings the list, or it is the grey one while that is on its way. Only where no sign-in is
    // kept does it ask for one. Null when the list is there.
    private static TitleState? BringTheList(ListAnswer? list, TitleState grey, string toSignIn, string outOfReach) =>
        list switch
        {
            ListAnswer.SignedOut => new(TitleAction.SignIn, LibraryTexts.SignInToSteam, CanAct: true) { Line = toSignIn },
            ListAnswer.Connecting => grey with { IsBusy = true, Line = LibraryTexts.ConnectingToSteam },
            ListAnswer.Reading => grey with { IsBusy = true, Line = LibraryTexts.ReadingFromSteam },
            ListAnswer.OutOfReach => new(TitleAction.AskSteamAgain, CommonTexts.TryAgain, CanAct: true)
            {
                Line = outOfReach,
            },
            _ => null,
        };

    private TitleState? DownloadButton(SteamDownload download)
    {
        var percent = LibraryText.Percent(download.Progress);
        var note = download.Note ?? string.Empty;
        if (download.IsFinishing)
        {
            return new(TitleAction.Finish, TitleTexts.CheckingFiles, CanAct: false) { IsBusy = true };
        }

        // The button brings what one that waits lacks, where only the player can.
        switch (download.WaitsFor)
        {
            case DownloadWait.SignIn:
                return new(TitleAction.SignIn, LibraryTexts.SignInToSteam, CanAct: true)
                {
                    Progress = download.Progress,
                    Line = download.IsUpdate ? DownloadTexts.SignInToGoOnUpdating : DownloadTexts.SignInToGoOn,
                };
            case DownloadWait.NewTry:
                return new(TitleAction.Retry, ShelfTexts.TryAgain, CanAct: true)
                {
                    ActionLabel = ShelfTexts.TryAgainOf(Name),
                    Progress = download.Progress,
                    Line = DownloadTexts.TryAgainToGoOn,
                };
        }

        return download.Status switch
        {
            InstallStatus.Queued or InstallStatus.Downloading => new(TitleAction.ShowDownload, $"{percent}%", CanAct: true)
            {
                ActionLabel = TitlePageTexts.PercentOpensDownloads(percent),
                Progress = download.Progress,
                Line = note.Length > 0 ? note
                    : download.Status == InstallStatus.Queued ? TitleTexts.Queued
                    : download.IsUpdate ? ShelfTexts.Updating : DownloadTexts.Downloading,
            },
            InstallStatus.Paused => new(TitleAction.Resume, ShelfTexts.Resume, CanAct: true)
            {
                ActionLabel = ShelfTexts.ResumeOf(Name),
                Line = Lines(TitleTexts.Paused(percent), note),
            },
            InstallStatus.Failed => new(TitleAction.Retry, ShelfTexts.TryAgain, CanAct: true)
            {
                ActionLabel = ShelfTexts.TryAgainOf(Name),
                Line = note.Length > 0 ? note : download.IsUpdate ? TitleTexts.UpdateFailed : TitleTexts.DownloadFailed,
            },
            _ => null,
        };
    }

    private TitleState Start(bool canAct, string line) =>
        new(TitleAction.Start, ShelfTexts.Start, canAct) { ActionLabel = ShelfTexts.StartOf(Name), Line = line };

    // Why a game that may be tried cannot start now. The model's headline is that of a start
    // through Steam's software, which says nothing of this one.
    private string WhyNotTried(SteamProtection protection) =>
        _steam.Games?.Controller is { IsBusy: true, SessionUsed: false } ? TitlePageTexts.AnotherIsStarting
        : _model.LaunchStatus.Length > 0 ? _model.LaunchStatus
        : CanBeTried(protection);

    private static string CanBeTried(SteamProtection protection) => protection switch
    {
        SteamProtection.Found => LaunchTexts.ProtectedCanBeTried,
        SteamProtection.NotRuledOut => LaunchTexts.MaybeProtectedCanBeTried,
        _ => LaunchTexts.CanBeTriedWithoutSteam,
    };

    private AsyncRelayCommand CommandOf(string program)
    {
        if (!_choices.TryGetValue(program, out var choose))
        {
            _choices[program] = choose = new AsyncRelayCommand(() => ChooseAsync(program));
        }

        return choose;
    }

    // A tap on the ticked program changes nothing where the title has a program of its own, which
    // choosing takes the choice back. Without one, the tap itself does.
    private async Task ChooseAsync(string program)
    {
        if (_saving is not null || _choosing || _model.ProgramsOffer is not { } offer)
        {
            return;
        }

        var isTicked = program == offer.InForce;
        if (isTicked && _model.Entries is { } title
            && (title.Bundled.Entry?.Executable is not null || title.SteamFacts?.Program is not null))
        {
            return;
        }

        _asksToStart = null;
        _choosing = true;
        RaiseChanged(redrawSwitch: false);
        try
        {
            await _model.ChooseProgramAsync(isTicked ? null : program);
        }
        finally
        {
            _choosing = false;
        }

        RaiseChanged(redrawSwitch: true);
    }

    // The line under a button that says why the title does not start.
    private string WhyNot()
    {
        if (_model.HasOutcome)
        {
            var used = _steam.Games?.Controller.SessionUsed == true && _model.LaunchText != TitleTexts.SessionUsed
                ? TitleTexts.SessionUsed
                : string.Empty;
            return Lines(_model.LaunchText, _model.LaunchStatus, used);
        }

        // A title that would start directly says why this head cannot start it, not that it starts.
        if (_model is
            {
                Decision.Verdict: SteamLaunchVerdict.Direct or SteamLaunchVerdict.WithoutSteam or SteamLaunchVerdict.NotClassified,
                ShowsPlay: false,
                LaunchReasons.Length: > 0,
            })
        {
            return _model.LaunchReasons;
        }

        // Once the session is used, that the game ran says more than that another one is busy.
        if (_model.ShowsPlay && _steam.Games?.Controller is { IsBusy: true, SessionUsed: false })
        {
            return TitlePageTexts.AnotherIsStarting;
        }

        return _model.LaunchStatus.Length > 0 ? _model.LaunchStatus : _model.LaunchText;
    }

    private List<IReadOnlyList<ShelfMenuItem>> Menu()
    {
        if (_model.IsRemovingWindowsFiles)
        {
            return [];
        }

        List<ShelfMenuItem> downloads = [];
        if (_model.CanPause)
        {
            downloads.Add(new(CommonTexts.Pause, _model.PauseCommand));
        }

        if (_model.CanCancel)
        {
            downloads.Add(new(CancelText(_model.HeldDownload), _model.AskCancelCommand, IsDestructive: true));
        }

        if (_model.IsDownloadingDock)
        {
            downloads.Add(new(CommonTexts.CancelDownload, _model.CancelDockDownloadCommand, IsDestructive: true));
        }

        List<IReadOnlyList<ShelfMenuItem>> menu = downloads.Count > 0 ? [downloads] : [];
        if (_model.CanRemove)
        {
            menu.Add([RemovalEntry(_model.AskRemovalCommand)]);
        }

        return menu;
    }

    internal static string CancelText(SteamDownload? download) =>
        download?.IsUpdate == true ? TitlePageTexts.CancelUpdate : CommonTexts.CancelDownload;

    // What a title's page and the Downloads page ask before something written is deleted.
    internal static TitleQuestion CancelQuestion(
        string heading, SteamDownload download, ICommand yes, ICommand no) => new(
        heading,
        UiLanguage.Sentences(
            TitlePageTexts.WrittenIsDeleted(LibraryText.Size(download.WrittenBytes)),
            download.IsUpdate ? TitlePageTexts.InstalledGameStays : string.Empty),
        CancelText(download),
        yes,
        download.Status is InstallStatus.Paused or InstallStatus.Failed
            ? CommonTexts.KeepIt
            : TitlePageTexts.KeepDownloading,
        no,
        IsDestructive: true);

    private TitleQuestion? Question()
    {
        if (_asksToStart is { } start && !_model.ConfirmsRemoval && !_model.ConfirmsCancel)
        {
            return new(
                TitlePageTexts.TryWithoutSteamQuestion,
                UiLanguage.Sentences(
                    _model.WithoutSteam?.Protection switch
                    {
                        SteamProtection.Found => LaunchTexts.ProtectedQuestion,
                        SteamProtection.NotRuledOut => LaunchTexts.MaybeProtectedQuestion,
                        _ => string.Empty,
                    },
                    TitlePageTexts.TryWithoutSteamExplained),
                start ? TitlePageTexts.TryIt : DeveloperTexts.TurnOn,
                start ? _tryIt : _turnOn,
                CommonTexts.Cancel,
                _keepOff,
                IsDestructive: false);
        }

        if (_model.ConfirmsRemoval)
        {
            var hasOwnFiles = _steam.Games?.Importer.HasOwnWindowsFiles(TitleId.Steam(_model.AppId)) == true;

            // Its control presets stay, and apply again when it comes back (C-0008 section 7).
            return RemovalQuestion(
                Name,
                hasOwnFiles,
                losesPresets: false,
                _model.RemoveCommand,
                _model.RemoveWithWindowsFilesCommand,
                _model.KeepTitleCommand,
                ExportFirst);
        }

        if (!_model.ConfirmsCancel || _model.HeldDownload is not { } download)
        {
            return null;
        }

        return CancelQuestion(
            download.IsUpdate ? TitlePageTexts.CancelUpdateQuestion : TitlePageTexts.CancelDownloadQuestion,
            download,
            _model.CancelCommand,
            _model.KeepDownloadCommand);
    }
}
