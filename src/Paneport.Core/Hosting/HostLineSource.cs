// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Hosting;

/// <summary>
/// Where a line of the host's log came from. The values are those of <c>HostLogSource</c> in
/// Paneport.Interop.
/// </summary>
public enum HostLineSource
{
    /// <summary>The host itself.</summary>
    Host = 0,

    /// <summary>The Windows runtime inside the host.</summary>
    Runtime = 1,

    /// <summary>What a Windows program wrote to its standard output.</summary>
    GuestOutput = 2,

    /// <summary>What a Windows program wrote to its standard error.</summary>
    GuestErrors = 3,
}
