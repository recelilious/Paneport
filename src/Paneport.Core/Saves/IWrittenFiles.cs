// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Prefixes;

namespace Paneport.Core.Saves;

/// <summary>
/// Lists what the games wrote into their own folders, and what of that an install or an update put aside
/// (docs/design/save-export.md section 9.2). It only reads, and follows no symbolic link.
/// </summary>
public interface IWrittenFiles
{
    /// <summary>Lists the files that did not come with a title and those that changed since it came.</summary>
    /// <param name="title">The one title to look at, or null for every title on the device.</param>
    /// <param name="cancellationToken">Cancels the listing, also within one title.</param>
    /// <returns>
    /// The titles of which there is something to say, by name, and after them those whose app manifest cannot be read.
    /// The others are left out. What was put aside from a title follows what is in its folder, in entries of their own.
    /// </returns>
    /// <exception cref="IOException">The titles could not be listed. Its message names no path.</exception>
    Task<IReadOnlyList<WrittenFiles>> ListWrittenAsync(TitleId? title, CancellationToken cancellationToken);
}

/// <summary>What a game wrote into its own folder.</summary>
/// <param name="Title">The title. Of several Steam apps in one folder, it is the one that was asked for, or the first.</param>
/// <param name="Name">Its name in the library, which can hold what no file name may.</param>
/// <param name="Folder">The full path of its folder, or an empty text where nothing says which folder is its own.</param>
/// <param name="Entries">
/// The files to copy with the folders above them, each folder before what it holds, and the links, which are
/// only counted. The paths are relative to <paramref name="Folder"/>, with forward slashes.
/// </param>
public sealed record WrittenFiles(TitleId Title, string Name, string Folder, IReadOnlyList<PrefixEntry> Entries)
{
    /// <summary>
    /// Gets whether the files that came with the title cannot be told from the others. Then there are no entries,
    /// and nothing is counted. Of an added title whose time of arrival is uncertain, the entries are what is later
    /// than that time, and the title may have written more.
    /// </summary>
    public bool IsUnknown { get; init; }

    /// <summary>Gets how many files of Steam's look changed but are too large to be among the entries.</summary>
    public int LargeFilesChanged { get; init; }

    /// <summary>
    /// Gets whether <see cref="Folder"/> is not the title's folder but the one that holds what an install or an
    /// update of Steam put aside from it.
    /// </summary>
    public bool IsPutAside { get; init; }
}
