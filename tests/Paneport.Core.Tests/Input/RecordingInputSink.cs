// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Tests.Input;

// Keeps what the router submitted, in order, and how many events each batch held.
internal sealed class RecordingInputSink : IInputSink
{
    public List<InputEvent> Events { get; } = [];

    public List<int> BatchSizes { get; } = [];

    public void Submit(ReadOnlySpan<InputEvent> events)
    {
        BatchSizes.Add(events.Length);
        Events.AddRange(events.ToArray());
    }

    // What was submitted since the last call.
    public InputEvent[] Take()
    {
        var taken = Events.ToArray();
        Events.Clear();
        return taken;
    }
}
