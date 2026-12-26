// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Files;

/// <summary>iOS's own pages that the file manager's pages open.</summary>
public interface IFilePages
{
    /// <summary>Asks for files and folders outside the app, several at once.</summary>
    /// <returns>What the user chose, or null when nothing was chosen.</returns>
    Task<IPickedFiles?> PickAsync();

    /// <summary>Offers paths to other apps.</summary>
    /// <param name="paths">The full paths, as the file manager gave them.</param>
    /// <returns>A task that completes when iOS's page has gone.</returns>
    Task ShareAsync(IReadOnlyList<string> paths);

    /// <summary>
    /// Shows a file. The page offers no way to hand the file on, because not every file that can be shown
    /// may be shared (C-0004 section 4, "File manager").
    /// </summary>
    /// <param name="path">The full path, as the file manager gave it.</param>
    /// <returns>A task that completes when the page has gone.</returns>
    Task PreviewAsync(string path);
}

/// <summary>Files and folders that the user chose. The app may read them until this is disposed.</summary>
public interface IPickedFiles : IDisposable
{
    /// <summary>Gets their full paths.</summary>
    IReadOnlyList<string> Paths { get; }
}
