// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>What the player is told of how a game ended.</summary>
public enum GameEndKind
{
    /// <summary>The game ended as games do, or the player quit it.</summary>
    Ended,

    /// <summary>The game stopped without being asked to.</summary>
    ClosedByItself,

    /// <summary>The player saw no game.</summary>
    NotStarted,
}

/// <summary>How a session ended, for the page after it.</summary>
/// <param name="Kind">Which of the three it was.</param>
/// <param name="Detail">What more to say of it, in the player's language, or null.</param>
public sealed record GameEnd(GameEndKind Kind, string? Detail);
