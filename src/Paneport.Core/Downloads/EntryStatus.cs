// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Where an entry of the queue stands. Active is not kept on disk: after a restart it is queued.
internal enum EntryStatus
{
    Queued,
    Active,
    Paused,
    Failed,
}
