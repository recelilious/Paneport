// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Sessions;
using Paneport.Interop;

namespace Paneport.DeviceTest;

// The scanner of S5.0.1 over the host's test export, which only the test builds of the host have
// (docs/design/native-host.md).
internal sealed class RegionScanner : IRegionScanner
{
    public RegionScan Scan()
    {
        try
        {
            var scan = HostTestExports.ScanRegions();
            return new RegionScan(
                scan.Regions,
                scan.Findings,
                [.. scan.Ranges.Select(range => new RegionRange(range.Address, range.Size, range.Protection, range.MaximumProtection))],
                scan.MaximumAllowsBoth,
                scan.MaximumAllowsBothBytes);
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    }
}
