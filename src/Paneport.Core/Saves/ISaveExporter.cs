// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Saves;

/// <summary>
/// Copies what the games saved into the Saves folder that the Files app shows (C-0004 section 4;
/// docs/design/save-export.md).
/// </summary>
public interface ISaveExporter
{
    /// <summary>
    /// Copies what the games saved into new folders of the Saves folder: of each prefix its user folder and what
    /// else it holds that did not come with it, and what each title wrote into its own folder. The work runs on a
    /// worker thread, one export at a time; the caller may be the UI thread.
    /// </summary>
    /// <param name="title">
    /// The one title to export, or null for everything. Of the prefixes, a title has only its own, and only where
    /// something there did not come with it.
    /// </param>
    /// <param name="progress">Receives how far the copy is, or null.</param>
    /// <param name="cancellationToken">
    /// Stops the export between two files. A stopped export leaves nothing in the Saves folder.
    /// </param>
    /// <returns>What the export made. Nothing to copy is a result with no folders, not a failure.</returns>
    /// <exception cref="SaveExportException">The export was refused or failed; the message says why and names no path.</exception>
    Task<SaveExportResult> ExportAsync(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken);
}
