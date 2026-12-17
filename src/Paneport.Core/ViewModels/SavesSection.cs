// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
    public string Heading { get; } = "Game saves";

    /// <summary>Gets the notice that the save files are not backed up.</summary>
    public string NoticeText { get; } =
        "The save files of your games are kept inside Paneport and are not backed up. "
        + "If you delete Paneport or lose this device, they are lost.";

    /// <summary>Gets what the export does and where its folders are.</summary>
    public string ExportText { get; } =
        "Export copies them to the Saves folder of Paneport in the Files app. "
        + "A copy there can go into your device backup, or you can move it elsewhere.";

    /// <summary>Gets whether the section offers the export, which needs an exporter.</summary>
    public bool OffersExport => _exporter is not null;

    /// <summary>Gets whether an export runs now.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Gets how far the copy is, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets what happened, for the user, or an empty text.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    private bool CanExport => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanExport), IncludeCancelCommand = true)]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        if (_exporter is not { } exporter)
        {
            return;
        }

        IsBusy = true;
        Progress = 0;
        Message = "Copying the saves.";
        try
        {
            // The progress arrives on the thread that made it, the UI thread.
            var progress = new Progress<SaveExportProgress>(step =>
                Progress = step.TotalBytes > 0 ? (double)step.CopiedBytes / step.TotalBytes : 1);
            var result = await exporter.ExportAsync(progress, cancellationToken);
            Progress = 1;
            Message = Describe(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Progress = 0;
            Message = "The export was cancelled. Nothing was added to the Saves folder.";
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
            Message = $"The saves could not be exported ({exception.GetType().Name}).";
        }
        catch (Exception exception)
        {
            // An exporter may throw what this section does not know, and the command runs on the UI
            // thread, where nothing handles it, so no exception leaves here. A cancellation that this
            // section did not ask for comes here too. Only the type is logged, and the message is generic.
            Progress = 0;
            _log.Write(LogLevel.Warning, nameof(SavesSection), $"The export failed with {exception.GetType().Name}.");
            Message = "The saves could not be exported.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Describe(SaveExportResult result)
    {
        if (result.Exports.Count == 0)
        {
            return "There are no game saves to export yet.";
        }

        var text = $"Exported {Count(result.Exports.Count, "folder")}: {Count(result.Files, "file")}, {LibraryText.Size(result.Bytes)}. "
            + "Open the Files app and look in Paneport, in the Saves folder.";
        if (result.SkippedLinks > 0)
        {
            text += $" {Count(result.SkippedLinks, "link")} {(result.SkippedLinks == 1 ? "was" : "were")} not copied.";
        }

        return text;
    }

    private static string Count(int number, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{number} {noun}{(number == 1 ? string.Empty : "s")}");
}
