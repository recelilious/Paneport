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
    };

    [Fact]
    public void AnEventCarriesItsParentAndTheNumberLeftBehind()
    {
        Assert.Equal(new HostEvent(3, -5, 7, 11, 13, 17), NativeHost.ReadEvent(Native(48)));
    }

    [Theory]
    [InlineData(32U, 0UL, 0U)]
    [InlineData(39U, 0UL, 0U)]
    [InlineData(40U, 13UL, 0U)]
    [InlineData(43U, 13UL, 0U)]
    [InlineData(44U, 13UL, 17U)]
    public void AShorterEventLeavesOutWhatItDoesNotHold(uint size, ulong parent, uint leftBehind)
    {
        Assert.Equal(new HostEvent(3, -5, 7, 11, parent, leftBehind), NativeHost.ReadEvent(Native(size)));
    }
}
