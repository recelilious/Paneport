// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Logging;

namespace Paneport.Core.Library;

/// <summary>
/// The library of the titles that the user imported, and of the one that the app brings: one for each local entry of
/// the device layer, with the launch path that the compatibility database gives it. M7.1 adds the Steam titles.
/// </summary>
public sealed class ImportedLibrary : ILibraryService
{
    private readonly CompatDatabase _compat;
    private readonly GameImporter _importer;
    private readonly ILog _log;

    /// <summary>Creates the library.</summary>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="importer">The importer, which knows where each title's files lie.</param>
    /// <param name="log">The log.</param>
    public ImportedLibrary(CompatDatabase compat, GameImporter importer, ILog log)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _importer = importer;
        _log = log;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Title>> GetTitlesAsync(CancellationToken cancellationToken)
    {
        var titles = new List<Title>();
        var hasGameCheck = await _importer.GameCheckPlaced.ConfigureAwait(false);
        var files = await _compat.Device.LoadAllAsync(cancellationToken).ConfigureAwait(false);
        foreach (var file in files)
        {
            if (file.Id is not { Source: TitleSource.Local } id || (_importer.IsGameCheck(id) && !hasGameCheck))
            {
                continue;
            }

            if (file.Result.Entry is null)
            {
                _log.Write(LogLevel.Warning, nameof(ImportedLibrary), "A title's device entry is rejected.");
                continue;
            }

            // The first list of a run can come before the sweep, or beside it. The sweep deletes the
            // entry before the staging folder, so an entry whose folder is gone is looked up afterwards.
            if (_importer.IsUnfinishedCopy(id))
            {
                continue;
            }

            var title = await _compat.LoadAsync(id, cancellationToken).ConfigureAwait(false);
            if (title.Device.Status == TitleEntryStatus.Missing)
            {
                continue;
            }

            titles.Add(TitleOf(title, id.Slug!, _importer));
        }

        return titles;
    }

    // A title as the library lists it and as its own page shows it.
    internal static Title TitleOf(CompatTitle title, string nameWithoutOne, GameImporter importer)
    {
        var id = title.Effective.Id;
        var installed = Directory.Exists(importer.InstallFolderOf(id));
        var direct = title.Effective.Launch == LaunchDecision.Direct;
        var isGameCheck = importer.IsGameCheck(id);
        return new Title(
            id,
            isGameCheck ? GameCheckTexts.Name
                : string.IsNullOrWhiteSpace(title.Effective.Name) ? nameWithoutOne
                : title.Effective.Name,
            installed ? InstallState.Installed : InstallState.NotInstalled,
            direct ? LaunchPath.Direct : LaunchPath.Unclassified)
        {
            Refused = !direct,
            IsBuiltIn = isGameCheck,
        };
    }
}
