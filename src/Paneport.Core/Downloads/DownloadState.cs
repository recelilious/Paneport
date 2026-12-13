// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// The state that the download's folder keeps. A running download is not a state on disk: after a
// restart it is queued again.
internal enum DownloadState
{
    Queued,
    Paused,
    Failed,
}
