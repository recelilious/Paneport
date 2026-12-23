// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// How many lines of the program were none of the report's, how many of these hold the report's mark, so that a
// line of it was damaged there, and how many lines the host dropped.
internal readonly record struct DockReportCounts(ulong Others, ulong Damaged, ulong Lost);
