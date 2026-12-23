// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// An event as its handler gets it: from this host's struct, and from the shorter ones of older
// hosts, whose memory after struct_size the bindings must not take for members.
public sealed class HostEventTests
{
    private static NativeEvent Native(uint size) => new()
    {
        StructSize = size,
        Kind = HostSession.ProcessStartedEvent,
        Code = -5,
        Handle = 7,
        Address = 11,
        Parent = 13,
        LeftBehind = 17,
        Role = 2,
    };

    [Fact]
    public void AnEventCarriesItsParentTheNumberLeftBehindAndTheRole()
    {
        Assert.Equal(
            new HostEvent(3, -5, 7, 11, 13, 17, HostProgramKind.Helper), NativeHost.ReadEvent(Native(48)));
    }

    [Theory]
    [InlineData(32U, 0UL, 0U, HostProgramKind.Title)]
    [InlineData(39U, 0UL, 0U, HostProgramKind.Title)]
    [InlineData(40U, 13UL, 0U, HostProgramKind.Title)]
    [InlineData(43U, 13UL, 0U, HostProgramKind.Title)]
    [InlineData(44U, 13UL, 17U, HostProgramKind.Title)]
    [InlineData(47U, 13UL, 17U, HostProgramKind.Title)]
    [InlineData(48U, 13UL, 17U, HostProgramKind.Helper)]
    public void AShorterEventLeavesOutWhatItDoesNotHold(
        uint size, ulong parent, uint leftBehind, HostProgramKind role)
    {
        Assert.Equal(new HostEvent(3, -5, 7, 11, parent, leftBehind, role), NativeHost.ReadEvent(Native(size)));
    }
}
