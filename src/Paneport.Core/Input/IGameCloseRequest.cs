// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Asks the running game to close, as a player would. <see cref="GameInputRouter"/> implements it.</summary>
public interface IGameCloseRequest
{
    /// <summary>Sends the game the keys Alt and F4, which Windows turns into a request to close.</summary>
    /// <returns>False when nothing was sent, because no input passes to the game.</returns>
    bool TryAskToClose();
}
