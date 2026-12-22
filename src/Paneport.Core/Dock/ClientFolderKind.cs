// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What lies at a path. Any reparse point counts as a link (dock-host.md section 1.5).
internal enum ClientFolderKind
{
    Missing,
    File,
    Folder,
    Link,
}
