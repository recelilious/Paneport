// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Jit;

/// <summary>
/// The constants of the JIT group that the app uses: the kind of the host's state-change event and
/// the pool sizes of C-0006 section 4. The values are those of <c>HostJit</c> in Paneport.Interop.
/// </summary>
public static class JitPool
{
    /// <summary>The kind of the host's event that reports a change of the JIT state; its code is the new state.</summary>
    public const uint StateChangedEvent = 1;

    /// <summary>The pool size that the app asks for, in MiB, unless a title says otherwise.</summary>
    public const uint DefaultMiB = 512;

    /// <summary>The smallest pool, in MiB.</summary>
    public const uint MinimumMiB = 256;

    /// <summary>The largest pool, in MiB.</summary>
    public const uint MaximumMiB = 896;
}
