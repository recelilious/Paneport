// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Reads what has reached the game, for a session's record (docs/design/session-flow.md section 8).</summary>
public interface IInputUse
{
    /// <summary>Reads the totals since the app started. On the UI thread.</summary>
    /// <returns>The totals, which later input does not change.</returns>
    InputUse ReadUse();
}
