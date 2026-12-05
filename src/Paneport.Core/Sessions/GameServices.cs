// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Library;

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

    /// <summary>Gets the folder picker, or null where there is none.</summary>
    public IFolderPicker? Picker { get; init; }

    /// <summary>Gets the share sheet, or null where there is none.</summary>
    public IFileShare? Share { get; init; }

    /// <summary>Gets what makes the redactor of an export, with the values only the head knows.</summary>
    public required Func<PersonalDataRedactor> CreateRedactor { get; init; }

    /// <summary>Exports the latest session's record and offers it to the user.</summary>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>A sentence for the user about what happened.</returns>
    public async Task<string> ShareLatestRecordAsync(CancellationToken cancellationToken)
    {
        if (Records.List() is not [var latest, ..])
        {
            return "No session has been recorded yet.";
        }

        try
        {
            var export = await Records.ExportAsync(latest, CreateRedactor(), cancellationToken);
            if (Share is null)
            {
                return "The export was written, but this build cannot share it.";
            }

            await Share.ShareAsync(export);
            return "The export of the last session is ready. Read it before you send it anywhere.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"The export failed ({exception.GetType().Name}).";
        }
    }
}
