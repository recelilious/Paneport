// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The rounds of docs/design/dock-host.md section 10 that the page starts.
internal enum DockTryRound
{
    // The harmless calls (section 7.5 there).
    First,

    // A session without an account (section 7.6 there).
    Second,
}
