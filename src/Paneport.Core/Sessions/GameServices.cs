// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Receiving;
using Paneport.Core.Security;

namespace Paneport.Core.Sessions;

/// <summary>Hands a file to the user, as the iOS share sheet does.</summary>
public interface IFileShare
{
    /// <summary>Offers the file to share or save.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>A task that completes once the sheet closed.</returns>
    Task ShareAsync(string path);
}

/// <summary>
/// What the shell needs to import and run games: the services of stage M6.5, which each app head
/// puts into <see cref="AppServices.Games"/>.
/// </summary>
public sealed class GameServices
{
    /// <summary>Gets the compatibility database.</summary>
    public required CompatDatabase Compat { get; init; }

    /// <summary>Gets the importer.</summary>
    public required GameImporter Importer { get; init; }

    /// <summary>Gets the launch flow, the one of this run.</summary>
    public required GameSessionController Controller { get; init; }

    /// <summary>Gets the watcher of the session's frame rates and record.</summary>
    public required SessionMonitor Monitor { get; init; }

    /// <summary>Gets the session records.</summary>
    public required SessionRecordStore Records { get; init; }

    /// <summary>Gets the input that goes to the game.</summary>
    public required IGameInput Input { get; init; }

    /// <summary>Gets what ends the app (decision D9).</summary>
    public required IAppExit Exit { get; init; }

    /// <summary>Gets what receives files from a computer, or null where nothing does.</summary>
    public FileReceiver? FileReceiver { get; init; }

    /// <summary>Gets the folder picker, or null where there is none.</summary>
    public IFolderPicker? Picker { get; init; }

    /// <summary>Gets the share sheet, or null where there is none.</summary>
    public IFileShare? Share { get; init; }

    /// <summary>Gets what makes the redactor of an export, with the values only the head knows.</summary>
    public required Func<PersonalDataRedactor> CreateRedactor { get; init; }

    /// <summary>
    /// Gets what reads the name of the saved Steam account, which an export leaves out; null where no sign-in is
    /// kept.
    /// </summary>
    public Func<CancellationToken, Task<SavedAccountName>>? ReadAccountName { get; init; }

    /// <summary>Gets what an export holds besides a session's record; nothing but the earlier records when the head gives none.</summary>
    public ExportContext Export { get; init; } = new();

    /// <summary>Ends the app, so that the user can open it again and start a game.</summary>
    public void CloseApp()
    {
        // The record may still wait for last lines that a session whose stop failed never brings.
        Monitor.Dispose();
        Exit.EndApp();
    }

    /// <summary>
    /// Exports the latest session's record, with what the app knows besides it, and offers the file to the
    /// user. Without a record the file holds what the app knows.
    /// </summary>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>A sentence for the user about what happened.</returns>
    public async Task<string> ShareLatestRecordAsync(CancellationToken cancellationToken)
    {
        var latest = Records.List() is [var first, ..] ? first : null;
        try
        {
            // The redactor is made before the first wait: the head asks UIKit for the device's name.
            var redactor = CreateRedactor();
            if (ReadAccountName is { } read)
            {
                // A report that may hold the account name is neither written nor shared.
                var account = await read(cancellationToken);
                if (account.State == SavedAccountNameState.Unreadable)
                {
                    return LaunchTexts.ExportNameUnreadable;
                }

                if (account.Name is { } name)
                {
                    redactor = redactor.With(name);
                }
            }

            var now = Export.Time.GetUtcNow();
            var added = await Export.LinesAsync(Records, latest, now, redactor, cancellationToken);
            var export = await Records.ExportAsync(latest, now, redactor, added, cancellationToken);
            if (Share is null)
            {
                return LaunchTexts.ExportNotShared;
            }

            await Share.ShareAsync(export);
            return latest is null
                ? LaunchTexts.NoSessionRecorded
                : LaunchTexts.ExportReady;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return LaunchTexts.ExportFailed(exception.GetType().Name);
        }
    }
}
