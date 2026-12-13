// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// Why an app cannot be installed (docs/design/library-and-downloads.md section 4).
internal enum DepotChoiceProblem
{
    /// <summary>Nothing is in the way.</summary>
    None,

    /// <summary>Steam gives no install folder name.</summary>
    NoFolderName,

    /// <summary>The install folder name is not one plain folder name.</summary>
    FolderNameNotPlain,

    /// <summary>No depot of the app is left to install.</summary>
    NoDepot,
}
