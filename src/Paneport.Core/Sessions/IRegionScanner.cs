// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>Scans the process's memory regions. Only the device test flavor has one.</summary>
public interface IRegionScanner
{
    /// <summary>Walks every region of the process. Any thread; it blocks for the walk.</summary>
    /// <returns>What the walk found.</returns>
    /// <exception cref="Hosting.NativeHostException">The host refused, or the system refused the walk.</exception>
    RegionScan Scan();
}
