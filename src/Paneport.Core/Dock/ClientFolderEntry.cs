// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// One entry of a folder: its name, what it is, and the size of a file.
internal sealed record ClientFolderEntry(string Name, ClientFolderKind Kind, long Length)
{
    // Wine keeps a link that a Windows program made as a file or an empty folder whose name is that of
    // the link and a question mark. No other name in a prefix ends in one, because Windows allows none.
    internal const char WineLinkSuffix = '?';

    internal ClientFolderKind Kind { get; } = Name.EndsWith(WineLinkSuffix) ? ClientFolderKind.Link : Kind;

    // The name that a Windows program sees.
    internal string WindowsName => Name.EndsWith(WineLinkSuffix) ? Name[..^1] : Name;
}
