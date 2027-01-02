// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// The system's permission to go on downloading after the user left the app: on iOS 26 a
/// <c>BGContinuedProcessingTask</c> with its Live Activity
/// (<c>docs/design/library-and-downloads.md</c> section 13).
/// </summary>
/// <remarks>Members may be called from any thread. At most one task exists at a time.</remarks>
public interface IBackgroundDownloadTask
{
    /// <summary>
    /// Gets whether the system has started the task and it has not ended. While it does, the system
    /// does not suspend the app.
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// Asks the system for the task. The system may start it at once, later or never; the
    /// implementation keeps the latest progress for that moment.
    /// </summary>
    /// <param name="request">What names this request in <see cref="Finish"/>; a new object for each call.</param>
    /// <param name="title">What is downloaded, for the Live Activity.</param>
    /// <param name="subtitle">How far it is, for the Live Activity.</param>
    /// <param name="expired">
    /// Called on any thread when the system ends the task, also when the user cancels it there. The
    /// caller stops all work within two seconds and then calls <see cref="Finish"/>.
    /// </param>
    /// <returns>False when the system refuses, so that downloads run only while the app is open.</returns>
    bool TryBegin(object request, string title, string subtitle, Action expired);

    /// <summary>Tells the system how far the downloads are. Without a task it does nothing.</summary>
    /// <param name="completed">The bytes that are written and those that were read back before the commit.</param>
    /// <param name="total">Twice the bytes to write in all, since each is read back once.</param>
    /// <param name="title">What is downloaded.</param>
    /// <param name="subtitle">How far it is.</param>
    void Report(long completed, long total, string title, string subtitle);

    /// <summary>
    /// Ends the task of a request, or takes the request back. It does nothing when that request has
    /// ended, so a late answer to an expiration never ends the task of a newer one.
    /// </summary>
    /// <param name="request">The request that <see cref="TryBegin"/> was given.</param>
    /// <param name="succeeded">Whether every download finished.</param>
    void Finish(object request, bool succeeded);
}
