// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// The exit codes of <c>dockhost.exe</c>, its only report (<c>docs/design/dock-host.md</c>
/// section 6). They equal the <c>DOCK_EXIT_</c> values of the C program, and a number never changes
/// its meaning. A crash leaves a Windows status code, which none of them equals.
/// </summary>
public enum DockExitCode
{
    /// <summary>No code of the table: the program should not end with it before a title ran.</summary>
    None = 0,

    /// <summary>An argument is missing or malformed.</summary>
    Arguments = 64,

    /// <summary>The host had no token.</summary>
    NoToken = 65,

    /// <summary>The client's library is not there or cannot be read.</summary>
    ClientMissing = 66,

    /// <summary>The library matches no record.</summary>
    ClientUnknown = 67,

    /// <summary>Windows' loader refused the library.</summary>
    ClientLoad = 68,

    /// <summary>
    /// The library lacks something that its record names. In the first try also: it gave no client object, or
    /// one that is not what the record takes it for.
    /// </summary>
    ClientInterface = 69,

    /// <summary>Valve refused the sign-in.</summary>
    SignIn = 70,

    /// <summary>The sign-in got no answer in time.</summary>
    SignInTimeout = 71,

    /// <summary>Valve says that the account may not run the title.</summary>
    NoLicense = 72,

    /// <summary>Valve says that the account plays elsewhere.</summary>
    InUse = 73,

    /// <summary>The CEG preparation failed.</summary>
    Prepare = 74,

    /// <summary>Valve's library refused the launch.</summary>
    Launch = 75,

    /// <summary>No process of the title appeared in time.</summary>
    LaunchTimeout = 76,

    /// <summary>Anything else that the program noticed itself.</summary>
    Internal = 77,

    /// <summary>Loading the library did not end in time.</summary>
    ClientLoadTimeout = 78,

    /// <summary>The library did not learn the account's licenses in time.</summary>
    LicenseTimeout = 79,

    /// <summary>The CEG preparation did not end in time.</summary>
    PrepareTimeout = 80,
}
