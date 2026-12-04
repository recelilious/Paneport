// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>
/// Decides whether the host's crash record and the managed exception record belong to the same
/// end of a run (docs/design/managed-exception-record.md section 8).
/// </summary>
public static class CrashRecordPairing
{
    private const int Sigabrt = 6;

    /// <summary>
    /// Gets how long after the managed record the host's record may be written: the writers' waits
    /// and the log's flush add up to about 5 seconds.
    /// </summary>
    public static TimeSpan Window { get; } = TimeSpan.FromSeconds(10);

    /// <summary>Checks whether the two records pair.</summary>
    /// <param name="managed">The managed exception record.</param>
    /// <param name="host">The host's crash record.</param>
    /// <returns>
    /// True when the host's record is of SIGABRT, is not a test record, and was written at the
    /// managed record's time or up to <see cref="Window"/> after it.
    /// </returns>
    public static bool Pairs(ManagedExceptionRecord managed, CrashRecord host)
    {
        ArgumentNullException.ThrowIfNull(managed);
        ArgumentNullException.ThrowIfNull(host);
        if (host.Signal != Sigabrt || host.IsTest)
        {
            return false;
        }

        var gap = host.Time - managed.Time;
        return gap >= TimeSpan.Zero && gap <= Window;
    }
}
