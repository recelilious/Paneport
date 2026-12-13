// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Why the queue stops the active run, which decides what the entry becomes when the run has ended.
internal enum StopKind
{
    None,

    // Back to the queue: a hold, or a title that moves to the front.
    Requeue,

    // Paused, with the reason that StopReason names.
    Pause,

    // Deleted with its folder.
    Cancel,

    // The library ends. The entry stays as it is on disk, so that the next start resumes it.
    Dispose,
}
