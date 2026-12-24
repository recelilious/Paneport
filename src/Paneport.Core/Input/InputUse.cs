// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// What has reached the game since the app started, as far as a session's record tells it. It holds
/// counts and a kind of controller only: no name of a controller, no key and no key code.
/// </summary>
/// <param name="Events">How many events of each kind the sink took.</param>
/// <param name="OnScreen">How long the on-screen gamepad was on the screen.</param>
/// <param name="ControllerStates">How many states of a controller with something pressed or moved reached the game.</param>
/// <param name="Controller">The category of the controller that gave the latest of them, or null before one.</param>
public sealed record InputUse(
    IReadOnlyDictionary<InputEventKind, long> Events,
    TimeSpan OnScreen,
    long ControllerStates,
    string? Controller);
