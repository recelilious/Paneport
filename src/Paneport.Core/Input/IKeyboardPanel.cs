// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Shows the system's keyboard over a game; the iOS head implements it.</summary>
public interface IKeyboardPanel
{
    /// <summary>
    /// Shows the keyboard. What is typed goes to the given keyboard, and a dismissal by the system to
    /// its <see cref="GameKeyboard.Close"/>. Nothing that is typed is kept or logged.
    /// </summary>
    /// <param name="keyboard">Takes the text.</param>
    /// <returns>Whether the keyboard opened.</returns>
    bool Show(GameKeyboard keyboard);

    /// <summary>Hides the keyboard. It may be hidden already.</summary>
    void Hide();
}
