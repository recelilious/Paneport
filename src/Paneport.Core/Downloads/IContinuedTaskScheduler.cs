// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// The system's scheduler of continued tasks, which <see cref="ContinuedDownloadTask"/> uses: on
/// iOS 26 <c>BGTaskScheduler</c> with <c>BGContinuedProcessingTaskRequest</c>. No member may throw
/// out of an adapter (<c>docs/design/library-and-downloads.md</c> section 13).
/// </summary>
public interface IContinuedTaskScheduler
{
    /// <summary>Gets whether the system accepted the registration of the task's identifier.</summary>
    bool IsRegistered { get; }

    /// <summary>Asks the system for a task. It may start it at once, later or never.</summary>
    /// <param name="title">What is downloaded, for the Live Activity.</param>
    /// <param name="subtitle">How far it is, for the Live Activity.</param>
    /// <param name="started">
    /// Called on any thread when the system starts the task of this request, also from inside this
    /// call. The caller owns the task and completes it.
    /// </param>
    /// <returns>False when the system refuses the request.</returns>
    bool Submit(string title, string subtitle, Action<IContinuedTask> started);

    /// <summary>
    /// Takes a request back that the system has not started. It does nothing when a newer request
    /// took its place or the system started its task.
    /// </summary>
    /// <param name="started">The callback that <see cref="Submit"/> was given, which names the request.</param>
    void Cancel(Action<IContinuedTask> started);
}
