// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The architecture of the Windows programs that a session runs (<c>PP_ARCHITECTURE_</c> values of <c>paneport/session.h</c>).</summary>
public enum HostArchitecture
{
    /// <summary>64-bit x86 programs (<c>PP_ARCHITECTURE_X86_64</c>).</summary>
    X8664 = 1,

    /// <summary>
    /// 32-bit x86 programs (<c>PP_ARCHITECTURE_I686</c>). Each gets 4 GiB of addresses, and does
    /// not start when none are free.
    /// </summary>
    I686 = 2,
}
