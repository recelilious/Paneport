// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>Says whether the app is in front of the player, and when that changes.</summary>
public interface IAppPresence
{
    /// <summary>Gets where the app is now.</summary>
    AppPresence Current { get; }

    /// <summary>Raised on the UI thread when <see cref="Current"/> changed.</summary>
    event EventHandler? Changed;
}
