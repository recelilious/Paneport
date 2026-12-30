// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The rounds of docs/design/dock-host.md section 10 that the page starts.
internal enum DockTryRound
{
    // The harmless calls (section 7.5 there).
    First,

    // A session without an account (section 7.6 there).
    Second,

    // The third round with the person's own account, which signs in and off (section 7.7 there).
    SignIn,

    // The third round that also asks about licenses.
    Licenses,
}

/// <summary>
/// The step of the third round that a test package was built for (<c>docs/design/dock-host.md</c>
/// section 10). Only the device test flavor names one, and the repository names <see cref="None"/>.
/// </summary>
public enum DockThirdRoundStep
{
    /// <summary>The page does not offer the third round.</summary>
    None,

    /// <summary>The package offers to sign in and off.</summary>
    SignIn,

    /// <summary>The package offers to sign in and to ask about licenses.</summary>
    Licenses,
}
