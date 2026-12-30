// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.DeviceTest.NativePages;

// Where the input of the sample game ends: it knows which keys are down, and which went down one after the other.
internal sealed class SampleInput : IInputSink
{
    private readonly HashSet<uint> _held = [];
    private readonly List<uint> _pressed = [];

    public IReadOnlyCollection<uint> Held => _held;

    public IReadOnlyList<uint> Pressed => _pressed;

    public void Submit(ReadOnlySpan<InputEvent> events)
    {
        foreach (var one in events)
        {
            if (one.Kind != InputEventKind.Key)
            {
                continue;
            }

            if (one.State == 0)
            {
                _held.Remove(one.Code);
            }
            else if (_held.Add(one.Code))
            {
                _pressed.Add(one.Code);
            }
        }
    }
}
