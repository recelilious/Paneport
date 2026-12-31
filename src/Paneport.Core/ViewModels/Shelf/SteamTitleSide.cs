// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Windows.Input;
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

    public SteamTitleSide(
        SteamTitleDetailsViewModel model,
        SteamLibraryServices steam,
        Action showDownloads,
        Func<CancellationToken, Task> signIn)
    {
        _model = model;
        _steam = steam;
        _showDownloads = showDownloads;
        _signIn = signIn;
    }

    public override PageViewModel Model => _model;

    private string Name => _model.Header;

    public override TitleState Read()
    {
        var state = Button();
        // An update's total is only what it writes, not the size of the game.
        var size = _model.IsOnDevice
            ? _model.HeldTitle?.Size
            : _model.HeldDownload?.TotalBytes ?? _model.HeldTitle?.Size;
        return state with
        {
            // The answer to the latest request stands until the next one.
            Line = _model.AnswerText.Length > 0 ? _model.AnswerText : state.Line,
            SourceLine = size is { } bytes ? $"Steam · {LibraryText.Size(bytes)}" : "Steam",
            Cover = _model.HeldTitle is { } title ? _steam.Covers?.Of(title.AppId, title.Cover) : null,
            Rating = TitleRating.Of(_model.Entries),
            HasSettings = _model.IsOnDevice && _steam is { Games: not null, Compat: not null },
            Menu = Menu(),
            Question = Question(),
            Facts =
            [
                new("App ID", _model.AppId.ToString(CultureInfo.InvariantCulture)),
                new(TitleTexts.LaunchPath, _model.LaunchPathText),
                new(DeveloperTexts.Reasons, _model.LaunchReasons, IsSentence: true),
                new(DeveloperTexts.ReportNotes, _model.RatingNote, IsSentence: true),
            ],
        };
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
            case TitleAction.SignIn:
                return _signIn(cancellationToken);
            case TitleAction.Start:
                return _model.LaunchCommand.ExecuteAsync(null);
            default:
                return Task.CompletedTask;
        }
    }

    // A check that the model began by itself counts as the page's own.
    public override Task CheckOnOpenAsync() =>
        _model.CanCheckAgain ? _model.CheckAgainCommand.ExecuteAsync(null) : _model.LineCheck;

    // The first row that fits counts.
    private TitleState Button()
    {
        if (_model.IsRemovingWindowsFiles)
        {
            return Start(canAct: false, TitleTexts.Removing) with { IsBusy = true };
        }

        if (!_model.IsKnown)
        {
            return new(TitleAction.None, string.Empty, CanAct: false) { Line = _model.MissingText };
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

    private TitleState? DownloadButton(SteamDownload download)
    {
        var percent = LibraryText.Percent(download.Progress);
        var note = download.Note ?? string.Empty;
        if (download.IsFinishing)
        {
            return new(TitleAction.Finish, TitleTexts.CheckingFiles, CanAct: false) { IsBusy = true };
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
                _model.KeepTitleCommand);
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
