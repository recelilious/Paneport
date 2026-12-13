// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// How much of the queue's state changed: progress alone, or the entries, their states or notes.
internal enum ChangeKind
{
    Progress,
    Structure,
}
