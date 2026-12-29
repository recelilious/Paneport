// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// What Paneport's own Steam service says of the one app that the third round of the Dock host's
/// first try asks Valve's client about: an app that every account is expected to hold
/// (<c>docs/design/dock-host.md</c> section 7.7). It is asked before Paneport signs off, and
/// nothing but the two verdicts comes back.
/// </summary>
public interface IDockKnownApp
{
    /// <summary>Asks the service about the app.</summary>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>What the service says.</returns>
    Task<DockKnownApp> LookAsync(CancellationToken cancellationToken);
}

/// <summary>What the service says of the known app. A null is what it does not know.</summary>
/// <param name="IsOwned">True when the account's licenses hold the app.</param> <param
/// name="HasExpectedName">Whether Steam's information gives the app the name that the record
/// expects.</param>
public readonly record struct DockKnownApp(bool? IsOwned, bool? HasExpectedName);
