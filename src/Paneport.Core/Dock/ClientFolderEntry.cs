// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// One entry of a folder: its name, what it is, and the size of a file.
internal sealed record ClientFolderEntry(string Name, ClientFolderKind Kind, long Length);
