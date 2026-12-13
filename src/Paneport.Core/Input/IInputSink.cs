// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Takes the events that the input layer decides to send to the game. The binding to
/// <c>pp_input_submit</c> implements it, and Paneport.Core never references that binding.
/// </summary>
public interface IInputSink
{
    /// <summary>
    /// Submits a batch, in the order in which the events happened. It must not throw: the router has
    /// already noted the events as sent, so a lost release would leave a key or a gamepad held.
    /// </summary>
    /// <param name="events">The events, at most 256 of them.</param>
    void Submit(ReadOnlySpan<InputEvent> events);
}
