// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// What the in-game menu asks of the input that goes to the game (docs/design/session-flow.md
/// section 5). <see cref="GameInputRouter"/> implements it, and
/// <see cref="NoGameInput"/> stands in where no input goes to a game.
/// </summary>
public interface IGameInput
{
    /// <summary>Raised on the UI thread when a controller asks for the menu.</summary>
    event EventHandler? MenuRequested;

    /// <summary>Gets or sets whether the input is held back from the game.</summary>
    bool IsBlocked { get; set; }

    /// <summary>Gets whether there is an on-screen gamepad to show.</summary>
    bool HasOnScreenGamepad { get; }

    /// <summary>Gets or sets whether the on-screen gamepad is shown.</summary>
    bool ShowsOnScreenGamepad { get; set; }

    /// <summary>
    /// Gets whether the on-screen gamepad is shown now: a game shows, the user wants it and no
    /// controller is connected.
    /// </summary>
    bool IsOnScreenGamepadVisible { get; }

    /// <summary>Raised when <see cref="HasOnScreenGamepad"/> or <see cref="IsOnScreenGamepadVisible"/> changed.</summary>
    event EventHandler? OnScreenGamepadChanged;

    /// <summary>Gets or sets how touches on the game's picture become mouse input (docs/design/input.md section 9).</summary>
    TouchMouseMode TouchMode { get; set; }

    /// <summary>
    /// Raised on the UI thread when a finger begins on the game's picture and does nothing there, because
    /// <see cref="TouchMode"/> is <see cref="TouchMouseMode.Off"/>.
    /// </summary>
    event EventHandler? TouchIgnored;

    /// <summary>Takes the state of the on-screen gamepad. It counts only while that gamepad is visible.</summary>
    /// <param name="state">The state that the touches make.</param>
    void UpdateOnScreen(PadState state);
}

/// <summary>The input of a head or a test that sends none to a game.</summary>
public sealed class NoGameInput : IGameInput
{
    /// <inheritdoc/>
    public event EventHandler? MenuRequested
    {
        add
        {
        }

        remove
        {
        }
    }

    /// <inheritdoc/>
    public bool IsBlocked { get; set; }

    /// <inheritdoc/>
    public bool HasOnScreenGamepad => false;

    /// <inheritdoc/>
    public bool ShowsOnScreenGamepad { get; set; }

    /// <inheritdoc/>
    public bool IsOnScreenGamepadVisible => false;

    /// <inheritdoc/>
    public TouchMouseMode TouchMode { get; set; }

    /// <inheritdoc/>
    public event EventHandler? TouchIgnored
    {
        add
        {
        }

        remove
        {
        }
    }

    /// <inheritdoc/>
    public event EventHandler? OnScreenGamepadChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    /// <inheritdoc/>
    public void UpdateOnScreen(PadState state)
    {
    }
}
