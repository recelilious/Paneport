// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Why a download is not running, for the text that the page shows.
internal enum DownloadStopReason
{
    None,
    PausedByUser,
    StoppedBySystem,
    SignedOut,
    NoSpace,
    NoAccess,
    DamagedData,
    DiskError,
    RefusedContent,
    Other,
    ContentGone,
}
