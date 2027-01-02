// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Saves;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Game saves section of Settings (S7.0.2): the notice that the games' save files are not backed
/// up, and the button that exports them to the Saves folder, which the Files app shows (C-0004
/// section 4; docs/design/save-export.md). The notice is always shown; the button, only where the
/// head has an exporter.
/// </summary>
public sealed partial class SavesSection : ObservableObject
{
    private readonly ISaveExporter? _exporter;
    private readonly ILog _log;

    // Whether the message says what an export took. That gets old when a game is played; a failure does not.
    private bool _isResult;

    // Whether a game started or ended while the export ran.
    private bool _wasPlayed;

    /// <summary>Creates the section.</summary>
    /// <param name="exporter">Makes the exports, or null where the head has no prefixes to export.</param>
    /// <param name="log">The log.</param>
    public SavesSection(ISaveExporter? exporter, ILog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        _exporter = exporter;
        _log = log;
    }

    /// <summary>Gets the section's heading.</summary>
    public string Heading { get; } = SaveTexts.Heading;

    /// <summary>Gets the notice that the save files are not backed up.</summary>
    public string NoticeText { get; } = SaveTexts.Notice;

    /// <summary>Gets what the export does and where its folders are.</summary>
    public string ExportText { get; } = SaveTexts.ExportExplained;

    /// <summary>Gets whether the section offers the export, which needs an exporter.</summary>
    public bool OffersExport => _exporter is not null;

    /// <summary>Gets whether an export runs now, of everything or of one title.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyPropertyChangedFor(nameof(SettingsMessage))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Gets the one title of the export that runs or ran last, or null for everything or before any export.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingsMessage))]
    public partial TitleId? Title { get; private set; }

    /// <summary>Gets how far the copy is, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>
    /// Gets what happened, for the user, or an empty text. It belongs to <see cref="Title"/>, so the page of another
    /// title does not show it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingsMessage))]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>Gets what Settings says: of every export while it runs, and how an export of everything ended.</summary>
    public string SettingsMessage => IsBusy || Title is null ? Message : string.Empty;

    private bool CanExport => !IsBusy;

    /// <summary>
    /// Forgets what the last export took. The app calls it when a game starts and ends, because a result from before
    /// the game was played would read as the state of its saves. An export that runs says it itself when it ends, and
    /// a failure stays, because the player may not have seen it.
    /// </summary>
    public void Forget()
    {
        if (IsBusy)
        {
            _wasPlayed = true;
        }
        else if (_isResult)
        {
            Message = string.Empty;
        }
    }

    // Its parameter is the one title to export, or null for everything. One cancel command stops either. Running it
    // again without asking CanExecute would cancel the export that runs.
    [RelayCommand(CanExecute = nameof(CanExport), IncludeCancelCommand = true)]
    private async Task ExportAsync(TitleId? title, CancellationToken cancellationToken)
    {
        if (_exporter is not { } exporter)
        {
            return;
        }

        IsBusy = true;
        _isResult = false;
        _wasPlayed = false;
        Title = title;
        Progress = 0;
        Message = SaveTexts.Copying;
        try
        {
            // The progress arrives on the thread that made it, the UI thread.
            var progress = new Progress<SaveExportProgress>(step =>
                Progress = step.TotalBytes > 0 ? (double)step.CopiedBytes / step.TotalBytes : 1);
            var result = await exporter.ExportAsync(title, progress, cancellationToken);
            Progress = 1;
            _isResult = true;
            Message = UiLanguage.Sentences(
                Describe(result, title), _wasPlayed ? SaveTexts.PlayedMeanwhile : string.Empty);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Progress = 0;
            Message = SaveTexts.Cancelled;
        }
        catch (SaveExportException exception)
        {
            Progress = 0;
            Message = exception.Message;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Only the exception type is shown and logged; its message can hold a local path.
            Progress = 0;
            _log.Write(LogLevel.Warning, nameof(SavesSection), $"The export failed with {exception.GetType().Name}.");
            Message = SaveTexts.NotExportedWithType(exception.GetType().Name);
        }
        catch (Exception exception)
        {
            // An exporter may throw what this section does not know, and the command runs on the UI
            // thread, where nothing handles it, so no exception leaves here. A cancellation that this
            // section did not ask for comes here too. Only the type is logged, and the message is generic.
            Progress = 0;
            _log.Write(LogLevel.Warning, nameof(SavesSection), $"The export failed with {exception.GetType().Name}.");
            Message = SaveTexts.NotExported;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // What was left out is said after what was made, and in place of "nothing to export" where nothing was.
    private static string Describe(SaveExportResult result, TitleId? title)
    {
        var left = UiLanguage.Sentences(
            result.UnknownTitles.Count > 0
                ? SaveTexts.GamesNotRead(
                    string.Join(UiLanguage.Pick(", ", "、"), result.UnknownTitles), result.UnknownCanBeShared)
                : string.Empty,
            result.LargeFilesLeft > 0 ? SaveTexts.LargeFilesStay(result.LargeFilesLeft) : string.Empty);

        // What of the registry could not be read is said after that. It says nothing of the game's own folder.
        var registry = result.RegistryEntriesLeft > 0 ? SaveTexts.RegistryNotRead : string.Empty;

        // Of one title whose own folder gave nothing, that is said too, unless what was left says why.
        var nothingNew = title is not null && left.Length == 0 && !result.Exports.Any(export => export.IsTitleFolder)
            ? SaveTexts.NothingNew
            : string.Empty;

        // The saves that came with an added game are never taken, so the export of that one says it each time.
        // Of a folder that could not be told apart, it is said already that not everything was taken.
        var oldSaves = title is { Source: TitleSource.Local } && result.UnknownTitles.Count == 0
            ? SaveTexts.OldSavesStay
            : string.Empty;
        if (result.Exports.Count == 0)
        {
            var said = UiLanguage.Sentences(left, registry);
            return title is null
                ? said.Length > 0 ? said : SaveTexts.NothingToExport
                : UiLanguage.Sentences(left.Length > 0 ? left : SaveTexts.NothingOfTitle, registry, nothingNew, oldSaves);
        }

        return UiLanguage.Sentences(
            SaveTexts.Exported(result.Exports.Count, result.Files, LibraryText.Size(result.Bytes)),
            SaveTexts.OpenFiles,
            result.SkippedLinks > 0 ? SaveTexts.LinksNotCopied(result.SkippedLinks) : string.Empty,
            left,
            registry,
            nothingNew,
            oldSaves);
    }
}
