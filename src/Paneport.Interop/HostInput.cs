// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;

namespace Paneport.Interop;

/// <summary>
/// The input group of version 1.16 (<c>paneport/input.h</c>, C-0005 section 2): the app submits
/// batches of gamepad, key, mouse and touch events, and the Wine fork takes them. Gamepads are state,
/// which the host keeps for the program's XInput; the rest wait in a queue, and the host discards
/// them while the fork's driver has not registered (docs/design/input.md section 3).
/// </summary>
public static unsafe class HostInput
{
    // A batch of this many events or fewer goes through the stack.
    private const int StackBatch = 16;

    /// <summary>
    /// Submits a batch of events in the order in which they happened (<c>pp_input_submit</c>). The host
    /// checks the whole batch first, and when one event is invalid it takes none. Any thread. A batch of
    /// 16 events or fewer allocates nothing.
    /// </summary>
    /// <param name="events">The events; at most 256 (<c>PP_INPUT_MAX_BATCH</c>), and none is fine.</param>
    /// <returns>
    /// How many events were dropped because the queue was full. Events that the host discards because no
    /// driver listens do not count.
    /// </returns>
    /// <exception cref="HostException">
    /// An event breaks the rules of its kind, there are more than 256 events
    /// (<see cref="HostStatus.InvalidArgument"/>), or the host is not running.
    /// </exception>
    public static int Submit(ReadOnlySpan<HostInputEvent> events)
    {
        if (events.IsEmpty)
        {
            return Call(ReadOnlySpan<NativeInputEvent>.Empty);
        }

        if (events.Length <= StackBatch)
        {
            Span<NativeInputEvent> native = stackalloc NativeInputEvent[StackBatch];
            for (var index = 0; index < events.Length; index++)
            {
                native[index] = ToNative(events[index]);
            }

            return Call(native[..events.Length]);
        }

        var rented = ArrayPool<NativeInputEvent>.Shared.Rent(events.Length);
        try
        {
            for (var index = 0; index < events.Length; index++)
            {
                rented[index] = ToNative(events[index]);
            }

            return Call(rented.AsSpan(0, events.Length));
        }
        finally
        {
            ArrayPool<NativeInputEvent>.Shared.Return(rented);
        }
    }

    internal static NativeInputEvent ToNative(in HostInputEvent value) =>
        new()
        {
            StructSize = (uint)sizeof(NativeInputEvent),
            Kind = (uint)value.Kind,
            TimeNs = value.TimeNs,
            Id = value.Id,
            Code = value.Code,
            State = value.State,
            X = value.X,
            Y = value.Y,
            RightX = value.RightX,
            RightY = value.RightY,
            LeftTrigger = value.LeftTrigger,
            RightTrigger = value.RightTrigger,
            Reserved = 0,
        };

    internal static HostInputEvent FromNative(in NativeInputEvent value) =>
        new(
            (HostInputKind)value.Kind,
            value.TimeNs,
            value.Id,
            value.Code,
            value.State,
            value.X,
            value.Y,
            value.RightX,
            value.RightY,
            value.LeftTrigger,
            value.RightTrigger);

    private static int Call(ReadOnlySpan<NativeInputEvent> native)
    {
        uint dropped;
        fixed (NativeInputEvent* first = native)
        {
            HostCalls.Check(NativeMethods.InputSubmit(first, (uint)native.Length, &dropped));
        }

        return (int)dropped;
    }
}
