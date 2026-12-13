// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The scan for writable and executable mappings against the host test library. The native tests
// plant mappings; here the binding is checked on the process that runs the tests, whose findings
// are whatever the runtime itself maps, so the checks hold for any number of them.
public sealed class RegionScanBindingTests(HostFixture host)
{
    [Fact]
    public void AScanSeesTheRegionsOfTheProcess()
    {
        Assert.NotNull(host);

        var scan = HostTestExports.ScanRegions();

        Assert.True(scan.Regions > 10);
        Assert.Equal(Math.Min(scan.Findings, (ulong)HostTestExports.ScanRangeCapacity), (ulong)scan.Ranges.Count);
        Assert.True(scan.MaximumAllowsBoth >= scan.Findings);
        Assert.All(
            scan.Ranges,
            range =>
            {
                Assert.True(range.Size > 0);
                Assert.Contains('w', range.Protection);
                Assert.Contains('x', range.Protection);
                Assert.Contains('w', range.MaximumProtection);
                Assert.Contains('x', range.MaximumProtection);
                Assert.Equal(3, range.Protection.Length);
            });
    }

    [Fact]
    public void ARepeatedScanFindsTheSameShape()
    {
        Assert.NotNull(host);

        var first = HostTestExports.ScanRegions();
        var second = HostTestExports.ScanRegions();

        Assert.True(second.Regions > 0);
        Assert.True(Math.Abs((long)first.Regions - (long)second.Regions) < 1000);
    }
}
