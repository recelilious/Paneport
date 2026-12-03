// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests;

// What the JIT pool layout page reads from the host's address map (tests/device/AddressMapLines.cs).
public sealed class AddressMapLinesTests
{
    private const string Totals = "address map: max_address 7000000000 highest_end 6fffffffff regions 3";

    [Fact]
    public void TheReservedExeBaseIsShownWithTheTotals()
    {
        var map = new AddressMapLines();
        map.Add("address map: 000104000000-000105000000 r-x 16384 KiB");
        map.Add("address map: 000140000000-000160000000 --- 524288 KiB");
        Assert.False(map.Complete);
        map.Add(Totals);

        Assert.True(map.Complete);
        Assert.Equal(
            "0x140000000: reserved, as it should be before a session.\n"
            + "address map: 000140000000-000160000000 --- 524288 KiB\n" + Totals,
            map.Describe());
    }

    [Fact]
    public void AnotherProtectionAtTheExeBaseBelongsToSomethingElse()
    {
        var map = new AddressMapLines();
        map.Add("address map: 00013ff00000-000141000000 rw- 17408 KiB shared");

        Assert.StartsWith("0x140000000: taken by something else before pp_init.", map.Describe(), StringComparison.Ordinal);
        Assert.EndsWith("The map's last line did not arrive. Tap again.", map.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyExeBaseAndOtherLinesAreTold()
    {
        var map = new AddressMapLines();
        map.Add("JIT: ready");
        map.Add("address map: malformed");
        map.Add("address map: 000130000000-000140000000 --- 262144 KiB");
        map.Add("address map: 000140004000-000150000000 --- 262128 KiB");

        Assert.StartsWith("0x140000000: no line for it arrived.", map.Describe(), StringComparison.Ordinal);
    }
}
