// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The input group of version 1.16 against the host test library. The queue and the gamepad slots
// belong to the process, so each test installs the stand-in consumer, empties the queue it finds, and
// leaves the host as it was. The CTest suite (tests/native/test_input.c) checks the queue's rules.
public sealed class InputBindingTests(HostFixture host)
{
    private const int Capacity = 1024;

    // Runs a test body with the stand-in consumer installed, and removes it at the end.
    private static void WithConsumer(Action body)
    {
        HostTestExports.ConsumeInput(true);
        try
        {
            body();
        }
        finally
        {
            HostTestExports.ConsumeInput(false);
        }
    }

    [Fact]
    public void EveryKindOfEventPassesThroughIntact()
    {
        Assert.NotNull(host);
        HostInputEvent[] sent =
        [
            HostInputEvent.Key(0xE7, true, 123456789),
            HostInputEvent.MouseMove(-5, 7),
            HostInputEvent.MousePosition(65535, 0),
            HostInputEvent.MouseButton(5, true),
            HostInputEvent.MouseWheel(-120, 240),
            HostInputEvent.Touch(9, HostTouchPhase.Moved, 1234, 54321, 99),
            HostInputEvent.Key(4, false),
        ];

        WithConsumer(() =>
        {
            Assert.Equal(0, HostInput.Submit(sent));

            var received = new HostInputEvent[16];
            var (count, lost) = HostTestExports.ReadInput(received);

            Assert.Equal(sent.Length, count);
            Assert.Equal(0u, lost);
            Assert.Equal(sent, received[..count]);
        });
    }

    [Fact]
    public void ABatchWithOneInvalidEventTakesNone()
    {
        WithConsumer(() =>
        {
            var refused = Assert.Throws<HostException>(() => HostInput.Submit(
                [HostInputEvent.Key(4, true), HostInputEvent.MouseButton(6, true)]));

            Assert.Equal(HostStatus.InvalidArgument, refused.Status);
            Assert.Contains("event 1", refused.Message, StringComparison.Ordinal);
            Assert.Equal(0, HostTestExports.ReadInput(new HostInputEvent[4]).Count);
        });
    }

    [Fact]
    public void ABatchOfMoreThanThePermittedCountIsRefused()
    {
        var events = Enumerable.Repeat(HostInputEvent.Key(4, true), 257).ToArray();

        var refused = Assert.Throws<HostException>(() => HostInput.Submit(events));

        Assert.Equal(HostStatus.InvalidArgument, refused.Status);
    }

    [Fact]
    public void LargeBatchesAndAnEmptyOneWork()
    {
        var events = Enumerable.Range(0, 200).Select(index => HostInputEvent.MouseMove(index, -index)).ToArray();

        WithConsumer(() =>
        {
            Assert.Equal(0, HostInput.Submit([]));
            Assert.Equal(0, HostInput.Submit(events));

            var received = new HostInputEvent[256];
            var (count, _) = HostTestExports.ReadInput(received);
            Assert.Equal(events, received[..count]);
        });
    }

    [Fact]
    public void EventsAreDiscardedWithoutAConsumer()
    {
        Assert.Equal(0, HostInput.Submit([HostInputEvent.Key(4, true), HostInputEvent.MouseMove(1, 1)]));

        WithConsumer(() => Assert.Equal(0, HostTestExports.ReadInput(new HostInputEvent[4]).Count));
    }

    [Fact]
    public void AFullQueueDropsTheNewestEventsAndCountsThem()
    {
        // Not motion, which a filling queue sums.
        var batch = Enumerable.Range(1, 250).Select(index => HostInputEvent.Key((uint)index, true)).ToArray();

        WithConsumer(() =>
        {
            var dropped = 0;
            for (var round = 0; round < 5; round++)
            {
                dropped += HostInput.Submit(batch);
            }

            Assert.Equal((5 * 250) - Capacity, dropped);

            var received = new HostInputEvent[Capacity];
            var (count, lost) = HostTestExports.ReadInput(received);
            Assert.Equal(Capacity, count);
            Assert.Equal((uint)dropped, lost);
            Assert.Equal(1u, received[0].Code);
            Assert.Equal(0u, HostTestExports.ReadInput(received).Lost);
        });
    }

    [Fact]
    public void AGamepadIsStateWhoseCounterGrowsOnlyOnChange()
    {
        const uint Slot = 2;
        var (start, _) = HostTestExports.ReadGamepad(Slot);
        var pad = HostInputEvent.Gamepad(Slot, 0x1000 | 0x0004, -32768, 32767, -1, 1000, 255, 7);

        try
        {
            HostInput.Submit([pad]);
            var (packet, state) = HostTestExports.ReadGamepad(Slot);
            Assert.Equal(start + 1, packet);
            Assert.Equal(pad, state with { TimeNs = 0 });

            // The same state again changes nothing, and nothing reaches the queue.
            HostInput.Submit([pad, pad]);
            Assert.Equal(start + 1, HostTestExports.ReadGamepad(Slot).Packet);
            WithConsumer(() => Assert.Equal(0, HostTestExports.ReadInput(new HostInputEvent[4]).Count));
        }
        finally
        {
            HostInput.Submit([HostInputEvent.GamepadGone(Slot)]);
        }

        var (gonePacket, gone) = HostTestExports.ReadGamepad(Slot);
        Assert.Equal(start + 2, gonePacket);
        Assert.Equal(HostInputEvent.GamepadGone(Slot), gone);
    }

    [Fact]
    public void ASlotAboveTheLastIsRefused()
    {
        var refused = Assert.Throws<HostException>(() => HostTestExports.ReadGamepad(4));

        Assert.Equal(HostStatus.InvalidArgument, refused.Status);
        Assert.Throws<HostException>(() => HostInput.Submit([HostInputEvent.GamepadGone(4)]));
    }

    [Fact]
    public void ABatchOfSixteenEventsAllocatesNothing()
    {
        var events = Enumerable.Range(0, 16).Select(index => HostInputEvent.MouseMove(index, 1)).ToArray();

        // Without a consumer, so that the queue stays empty however often this runs.
        HostInput.Submit(events);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 100; round++)
        {
            HostInput.Submit(events);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
