// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam;

// Tasks that callers wait for with tokens of their own (Task.WaitAsync), so that a cancel ends a
// caller's wait and never the task (steam-service.md section 3).
internal static class SharedWaits
{
    // Fails the task for every caller that still waits. When all of them have given up, nobody reads
    // the failure, and the finalizer reports a task whose exception nothing observed. Reading it here
    // prevents that report and takes the failure from no caller.
    public static void Fail(TaskCompletionSource source, Exception failure)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.TrySetException(failure);
        _ = source.Task.Exception;
    }
}
