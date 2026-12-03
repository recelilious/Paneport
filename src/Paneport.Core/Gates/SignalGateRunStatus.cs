// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Gates;

/// <summary>How far the run of a signal gate record came.</summary>
public enum SignalGateRunStatus
{
    /// <summary>The run was going on when the record was written.</summary>
    Running,

    /// <summary>The run ended at its target.</summary>
    Ended,

    /// <summary>The run was stopped before its target.</summary>
    Stopped,
}
