// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.About;

/// <summary>
/// Reads the license notices that the build puts into the bundle's <c>licenses</c> folder
/// (release-engineering.md section 1) for the open-source licenses screen.
/// </summary>
public interface INoticeSource
{
    /// <summary>Reads a file of the notices as text.</summary>
    /// <param name="path">The file's path relative to the <c>licenses</c> folder, with forward slashes, such as <c>index.json</c> or <c>texts/08-skiasharp.txt</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file's text, or null when there is no such file or the path leads outside the folder.</returns>
    Task<string?> ReadAsync(string path, CancellationToken cancellationToken);
}
