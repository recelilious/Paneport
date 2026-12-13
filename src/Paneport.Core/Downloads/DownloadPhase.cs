// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// How far a download has come: the commit moves files into the library and can be finished again
// after a stop (section 10).
internal enum DownloadPhase
{
    Downloading,
    Committing,
}
