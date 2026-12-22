// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

// How the lister sees the disk, so that tests can show it names that this system does not allow and
// entries that are locked. All members throw IOException or UnauthorizedAccessException when the disk
// does.
internal interface IPrefixFolderReader
{
    IEnumerable<string> NamesIn(string folder);

    // Null when the entry is not there any more.
    PrefixEntryFacts? Read(string path);

    // What a file holds. The lister asks for one file only, Paneport's own list of the template's files.
    byte[] ContentOf(string path);
}
