// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What the lines of the first try's program came to.
internal enum DockTryReportState
{
    // No line had a form of the report.
    None,

    // The report keeps the rules. Its last line can still be missing.
    Valid,

    // Lines had a form of the report, but together they are none.
    NotValid,
}
