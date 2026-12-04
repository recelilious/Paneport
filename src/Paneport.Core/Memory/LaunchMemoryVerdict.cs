// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Memory;

/// <summary>What the launch check of <see cref="LaunchMemoryCheck"/> found.</summary>
public enum LaunchMemoryVerdict
{
    /// <summary>The title's memory estimate fits under the limit: it starts.</summary>
    Fits,

    /// <summary>The title has no memory estimate: it starts, and the governor watches it.</summary>
    NoEstimate,

    /// <summary>The host knows no memory limit, as in the simulator: the title starts.</summary>
    LimitUnknown,

    /// <summary>The title does not fit under the limit: it is refused.</summary>
    DoesNotFit,
}
