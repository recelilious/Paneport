// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// Where a run is.
internal enum MemoryRunPhase
{
    Reading,
    Filling,
    Holding,
    Freed,
}
