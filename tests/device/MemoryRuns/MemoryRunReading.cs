// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Memory;

namespace Paneport.DeviceTest;

// One reading of a run: its time since the run's start, what the governor's reading gave, how much the
// run had written, and what the reading itself took.
internal readonly record struct MemoryRunReading(
    double Milliseconds,
    double FootprintMebibytes,
    double AvailableMebibytes,
    long WrittenMebibytes,
    double CostMicroseconds,
    MemoryPressure Pressure,
    ThermalState Thermal)
{
    // The governor's limit is this sum too (docs/design/memory.md section 2).
    public double LimitMebibytes => FootprintMebibytes + AvailableMebibytes;
}
