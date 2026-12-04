// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Logging;

/// <summary>
/// A log that can be made to write what it holds, for the code that runs just before the app ends
/// and cannot count on a background writer (docs/design/managed-exception-record.md section 5).
/// </summary>
public interface IFlushableLog : ILog
{
    /// <summary>
    /// Waits until every line queued before the call is written and flushed to the file, at most
    /// for the bound. Returns false at once when the log has stopped. Never throws.
    /// </summary>
    /// <param name="bound">The longest time to wait.</param>
    /// <returns>True when the lines were written in time.</returns>
    bool Flush(TimeSpan bound);
}
