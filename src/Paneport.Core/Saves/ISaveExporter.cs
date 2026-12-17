// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Saves;

/// <summary>
/// Copies the user folders of the Wine prefixes, where the games keep their save files, into the
/// Saves folder that the Files app shows (C-0004 section 4; docs/design/save-export.md).
/// </summary>
public interface ISaveExporter
{
    /// <summary>
    /// Copies the user folder of each prefix that has one into a new folder of the Saves folder. The
    /// work runs on a worker thread, one export at a time; the caller may be the UI thread.
    /// </summary>
    /// <param name="progress">Receives how far the copy is, or null.</param>
    /// <param name="cancellationToken">
    /// Stops the export between two files. A stopped export leaves nothing in the Saves folder.
    /// </param>
    /// <returns>What the export made. No user folder to copy is a result with no folders, not a failure.</returns>
    /// <exception cref="SaveExportException">The export was refused or failed; the message says why and names no path.</exception>
    Task<SaveExportResult> ExportAsync(IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken);
}
