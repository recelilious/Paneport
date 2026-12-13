// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Whether a download installs a title or updates an installed one.
internal enum DownloadKind
{
    Install,
    Update,
}
